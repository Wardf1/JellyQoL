using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Users;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MediaHider;

public sealed class GuestShare
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ItemId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid? GuestId { get; set; }
    public DateTime Expires { get; set; }
    public bool Revoked { get; set; }
    public bool Preparing { get; set; }
    public bool Cleaned { get; set; }
    public string Alias { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public string ProtectedKey { get; set; } = "";
    public string Tag => "jqol-share-" + Id.ToString("N");
}
public sealed record ShareCreate(Guid ItemId, DateTimeOffset ExpiresAt, string? Alias = null);
public sealed record ShareView(Guid Id, Guid ItemId, string Name, DateTime Expires, bool Active, string Path, string ShortPath);
public sealed class ShareGuestAuthentication : IAuthenticationProvider
{
    public static string ProviderId => typeof(ShareGuestAuthentication).FullName!;
    public static bool IsManaged(User? user) => user?.AuthenticationProviderId == ProviderId;
    public string Name => "Jelly QoL temporary guest";
    public bool IsEnabled => true;
    public Task<ProviderAuthenticationResult> Authenticate(string username, string password) => Task.FromException<ProviderAuthenticationResult>(new AuthenticationException("Use the share link."));
    public Task ChangePassword(User user, string newPassword) => Task.CompletedTask;
    public bool HasPassword(User user) => true;
}

public sealed class ShareService : BackgroundService
{
    private readonly ILibraryManager _library;
    private readonly IUserManager _users;
    private readonly ISessionManager _sessions;
    private readonly IDeviceManager _devices;
    private readonly ILogger<ShareService> _log;
    private readonly string _file;
    private readonly byte[] _key;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _mutations = new(1, 1);
    private readonly Dictionary<Guid, CancellationTokenSource> _leases = [];
    private readonly List<GuestShare> _links;
    public ShareService(ILibraryManager library, IUserManager users, ISessionManager sessions, IDeviceManager devices, IApplicationPaths paths, ILogger<ShareService> log)
    {
        _library = library; _users = users; _sessions = sessions; _devices = devices; _log = log;
        Directory.CreateDirectory(paths.PluginConfigurationsPath);
        _file = Path.Combine(paths.PluginConfigurationsPath, "JellyQoL.shares.json");
        var keyFile = Path.Combine(paths.PluginConfigurationsPath, "JellyQoL.shares.key");
        if (!File.Exists(keyFile)) {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var stream = new FileStream(keyFile, options); stream.Write(RandomNumberGenerator.GetBytes(32));
        }
        _key = File.ReadAllBytes(keyFile); if (_key.Length != 32) throw new InvalidDataException("Invalid share key.");
        _links = File.Exists(_file) ? JsonSerializer.Deserialize<List<GuestShare>>(File.ReadAllText(_file)) ?? throw new InvalidDataException("Invalid share store.") : [];
    }
    private static bool Supported(BaseItem? item) => item is Movie or Series or Season or Episode;
    private static bool Live(GuestShare s) => !s.Revoked && !s.Preparing && s.Expires > DateTime.UtcNow;
    private void Save()
    {
        var temp = _file + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(_links));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temp, _file, true);
    }
    private string Protect(string value)
    {
        var data = Encoding.UTF8.GetBytes(value); var nonce = RandomNumberGenerator.GetBytes(12); var cipher = new byte[data.Length]; var tag = new byte[16];
        using var aes = new AesGcm(_key, 16); aes.Encrypt(nonce, data, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }
    private string Unprotect(string value)
    {
        var data = Convert.FromBase64String(value); var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(_key, 16); aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain); return Encoding.UTF8.GetString(plain);
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public void RequireAdmin(Guid userId)
    {
        var user = _users.GetUserById(userId);
        if (user is null || !_users.GetUserDto(user).Policy.IsAdministrator) throw new UnauthorizedAccessException();
    }
    private ShareView View(GuestShare s)
    {
        var key = Live(s) ? Unprotect(s.ProtectedKey) : "";
        return new(s.Id, s.ItemId, _library.GetItemById(s.ItemId)?.Name ?? "Unavailable", s.Expires, Live(s),
            key.Length > 0 ? "/MediaHider/Shares/Open/" + key : "", key.Length > 0 ? "/q/" + (s.Alias.Length > 0 ? s.Alias + "/" : "") + key : "");
    }
    public ShareView[] List(Guid owner, Guid itemId)
    {
        RequireAdmin(owner); lock (_sync) return _links.Where(s => s.ItemId == itemId).OrderByDescending(s => s.Expires).Select(View).ToArray();
    }
    public ShareView[] ListActive(Guid owner)
    {
        RequireAdmin(owner); lock (_sync) return _links.Where(Live).OrderBy(s => s.Expires).Select(View).ToArray();
    }
    public async Task<ShareView> Create(Guid owner, ShareCreate request, CancellationToken ct)
    {
        RequireAdmin(owner);
        var expires = request.ExpiresAt.UtcDateTime; var alias = (request.Alias ?? "").Trim().ToLowerInvariant();
        if (expires < DateTime.UtcNow.AddMinutes(1) || expires > DateTime.UtcNow.AddDays(365) || alias.Length > 48 || alias.Length > 0 && !Regex.IsMatch(alias, "^[a-z0-9][a-z0-9-]*$")) throw new ArgumentException("Check the expiration date and link name.");
        var item = _library.GetItemById(request.ItemId); if (!Supported(item)) throw new ArgumentException("Share a movie, series, season or episode.");
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var share = new GuestShare { ItemId = item!.Id, OwnerId = owner, Expires = expires, Alias = alias, KeyHash = Hash(token), ProtectedKey = Protect(token), Preparing = true };
        await _mutations.WaitAsync(ct).ConfigureAwait(false);
        try {
            lock (_sync) { if (_links.Count(Live) >= 100) throw new ArgumentException("Too many active links."); _links.Add(share); Save(); }
            try { await TagTree(share, true, ct).ConfigureAwait(false); lock (_sync) { share.Preparing = false; Save(); return View(share); } }
            catch { lock (_sync) { share.Revoked = true; Save(); } await Cleanup(share, CancellationToken.None).ConfigureAwait(false); throw; }
        } finally { _mutations.Release(); }
    }
    public GuestShare? Lookup(string token)
    {
        if (token.Length != 32 || !Regex.IsMatch(token, "^[a-zA-Z0-9_-]+$")) return null;
        var hash = Convert.FromHexString(Hash(token));
        lock (_sync) return _links.FirstOrDefault(s => Live(s) && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(s.KeyHash), hash));
    }
    public GuestShare? ForGuest(Guid id) { lock (_sync) return _links.FirstOrDefault(s => s.GuestId == id); }
    public bool Allowed(GuestShare share, Guid id)
    {
        if (id == share.ItemId) return true;
        var item = _library.GetItemById(id);
        return item is not null && item.GetParents().Any(p => p.Id == share.ItemId);
    }
    public string[] PreserveInternalTags(Guid itemId, IEnumerable<string> visibleTags) => visibleTags
        .Concat((_library.GetItemById(itemId)?.Tags ?? []).Where(tag => tag.StartsWith("jqol-share-", StringComparison.Ordinal)))
        .Distinct(StringComparer.Ordinal).ToArray();
    public CancellationToken Lifetime(GuestShare share)
    {
        lock (_sync) {
            if (!_leases.TryGetValue(share.Id, out var lease)) { lease = new(); lease.CancelAfter(TimeSpan.FromMilliseconds(Math.Clamp((share.Expires - DateTime.UtcNow).TotalMilliseconds, 1, int.MaxValue))); _leases[share.Id] = lease; }
            if (!Live(share)) lease.Cancel(); return lease.Token;
        }
    }
    private async Task TagTree(GuestShare share, bool add, CancellationToken ct)
    {
        var items = add ? _library.GetItemList(new() { Recursive = true, AncestorIds = [share.ItemId] }).Prepend(_library.GetItemById(share.ItemId)).OfType<BaseItem>()
            : _library.GetItemList(new() { Recursive = true, Tags = [share.Tag] });
        foreach (var item in items.DistinctBy(i => i.Id)) {
            var tags = add ? item.Tags.Append(share.Tag).Distinct().ToArray() : item.Tags.Where(t => t != share.Tag).ToArray();
            if (item.Tags.SequenceEqual(tags)) continue;
            item.Tags = tags; await _library.UpdateItemAsync(item, item.GetParent() ?? item, ItemUpdateType.MetadataEdit, ct).ConfigureAwait(false);
        }
    }
    public static UserPolicy Policy(string tag, bool disabled = false) => new() {
        AuthenticationProviderId = ShareGuestAuthentication.ProviderId, PasswordResetProviderId = "Jellyfin.Server.Implementations.Users.DefaultPasswordResetProvider", AllowedTags = [tag], BlockedTags = [], IsAdministrator = false, IsHidden = true, IsDisabled = disabled,
        EnableMediaPlayback = true, EnableRemoteAccess = true, EnableAllFolders = true, EnableAllDevices = true,
        EnableAudioPlaybackTranscoding = true, EnableVideoPlaybackTranscoding = true, EnablePlaybackRemuxing = true,
        EnableCollectionManagement = false, EnableSubtitleManagement = false, EnableLyricManagement = false, EnableContentDeletion = false,
        EnableContentDownloading = false, EnableMediaConversion = false, EnablePublicSharing = false, EnableSyncTranscoding = false,
        EnableUserPreferenceAccess = false, EnableRemoteControlOfOtherUsers = false, EnableSharedDeviceControl = false,
        EnableLiveTvAccess = false, EnableLiveTvManagement = false, EnableAllChannels = false, EnabledChannels = [], BlockUnratedItems = [],
        SyncPlayAccess = SyncPlayUserAccessType.None, LoginAttemptsBeforeLockout = 1, MaxActiveSessions = 5
    };
    public async Task<AuthenticationResult> Redeem(string token, string device, string remote, CancellationToken ct)
    {
        if (!Regex.IsMatch(device, "^[a-zA-Z0-9-]{16,64}$")) throw new ArgumentException("Invalid device.");
        await _mutations.WaitAsync(ct).ConfigureAwait(false);
        try {
            var share = Lookup(token) ?? throw new KeyNotFoundException();
            if (!Supported(_library.GetItemById(share.ItemId))) throw new KeyNotFoundException();
            await TagTree(share, true, ct).ConfigureAwait(false);
            var user = share.GuestId.HasValue ? _users.GetUserById(share.GuestId.Value) : null;
            if (user is null) {
                user = await _users.CreateUserAsync("jellyqol-share-" + share.Id.ToString("N")).ConfigureAwait(false);
                lock (_sync) { share.GuestId = user.Id; Save(); }
                await _users.ChangePassword(user.Id, Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))).ConfigureAwait(false);
            }
            await _users.UpdatePolicyAsync(user.Id, Policy(share.Tag)).ConfigureAwait(false);
            if (!Live(share)) throw new KeyNotFoundException();
            return await _sessions.AuthenticateDirect(new() { UserId = user.Id, Username = user.Username, App = "Jellyfin Web", AppVersion = "12.1.0", DeviceId = "jqol-share-" + device, DeviceName = "Shared link", RemoteEndPoint = remote }).ConfigureAwait(false);
        } finally { _mutations.Release(); }
    }
    public async Task Revoke(Guid owner, Guid id, CancellationToken ct)
    {
        RequireAdmin(owner); await _mutations.WaitAsync(ct).ConfigureAwait(false);
        try {
            GuestShare share; lock (_sync) { share = _links.FirstOrDefault(s => s.Id == id) ?? throw new KeyNotFoundException(); share.Revoked = true; Save(); if (_leases.TryGetValue(id, out var lease)) lease.Cancel(); }
            await Cleanup(share, ct).ConfigureAwait(false);
        } finally { _mutations.Release(); }
    }
    private async Task Disable(GuestShare share)
    {
        if (share.GuestId is not { } id || _users.GetUserById(id) is null) return;
        await _users.UpdatePolicyAsync(id, Policy(share.Tag, true)).ConfigureAwait(false);
        await _sessions.RevokeUserTokens(id, null).ConfigureAwait(false);
    }
    private async Task Cleanup(GuestShare share, CancellationToken ct)
    {
        await Disable(share).ConfigureAwait(false);
        if (share.GuestId is { } id) {
            foreach (var device in _devices.GetDevices(new() { UserId = id }).Items) await _devices.DeleteDevice(device).ConfigureAwait(false);
            if (_users.GetUserById(id) is not null) await _users.DeleteUserAsync(id).ConfigureAwait(false);
        }
        await TagTree(share, false, ct).ConfigureAwait(false);
        lock (_sync) { share.Cleaned = true; share.ProtectedKey = ""; if (_leases.TryGetValue(share.Id, out var lease)) lease.Cancel(); Save(); }
    }
    public async Task Sweep(CancellationToken ct)
    {
        await _mutations.WaitAsync(ct).ConfigureAwait(false);
        try {
            GuestShare[] ended; lock (_sync) {
                ended = _links.Where(s => !s.Cleaned && (!Live(s) || s.Preparing)).ToArray();
                // Refresh long-lived timers before the platform's maximum timer interval elapses.
                foreach (var link in _links.Where(Live))
                    if (_leases.TryGetValue(link.Id, out var lease) && !lease.IsCancellationRequested)
                        lease.CancelAfter(TimeSpan.FromMilliseconds(Math.Clamp((link.Expires - DateTime.UtcNow).TotalMilliseconds, 1, int.MaxValue)));
            }
            foreach (var share in ended) await Cleanup(share, ct).ConfigureAwait(false);
        } finally { _mutations.Release(); }
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { while (!stoppingToken.IsCancellationRequested) { try { await Sweep(stoppingToken).ConfigureAwait(false); } catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "Temporary share cleanup failed"); } await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken).ConfigureAwait(false); } }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await _mutations.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try { GuestShare[] active; lock (_sync) active = _links.Where(s => !s.Cleaned && s.GuestId.HasValue).ToArray(); foreach (var share in active) await Disable(share).ConfigureAwait(false); }
        finally { _mutations.Release(); }
    }
}
