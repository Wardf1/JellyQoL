using System.Reflection;
using System.Security.Claims;
using Jellyfin.Data.Queries;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.MediaHider;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace MediaHider.Tests;
public sealed class ShareTests
{
    private sealed class Fixture : IDisposable
    {
        public readonly string Folder = Path.Combine(Path.GetTempPath(), "jqol-share-test-" + Guid.NewGuid().ToString("N"));
        public readonly Mock<ILibraryManager> Library = new();
        public readonly Mock<IUserManager> Users = new();
        public readonly Mock<ISessionManager> Sessions = new();
        public readonly Mock<IDeviceManager> Devices = new();
        public readonly Mock<IApplicationPaths> Paths = new();
        public readonly Dictionary<Guid, User> Accounts = [];
        public readonly Dictionary<Guid, UserPolicy> Policies = [];
        public readonly List<BaseItem> Items = [];
        public readonly User Admin;
        public ShareService Service;
        public Fixture()
        {
            Paths.SetupGet(x => x.PluginConfigurationsPath).Returns(Folder);
            Users.Setup(x => x.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => Accounts.GetValueOrDefault(id));
            Users.Setup(x => x.GetUserDto(It.IsAny<User>(), It.IsAny<string?>())).Returns((User user, string? _) => new UserDto { Id = user.Id, Name = user.Username, Policy = Policies[user.Id] });
            Users.Setup(x => x.CreateUserAsync(It.IsAny<string>())).ReturnsAsync((string name) => AddUser(name));
            Users.Setup(x => x.UpdatePolicyAsync(It.IsAny<Guid>(), It.IsAny<UserPolicy>())).Returns((Guid id, UserPolicy policy) => { Policies[id] = policy; Accounts[id].AuthenticationProviderId = policy.AuthenticationProviderId; return Task.CompletedTask; });
            Users.Setup(x => x.DeleteUserAsync(It.IsAny<Guid>())).Returns((Guid id) => { Accounts.Remove(id); return Task.CompletedTask; });
            Library.Setup(x => x.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => Items.FirstOrDefault(x => x.Id == id));
            Library.Setup(x => x.GetItemList(It.IsAny<InternalItemsQuery>())).Returns((InternalItemsQuery query) => (IReadOnlyList<BaseItem>)Items.Where(i =>
                (query.Tags.Length == 0 || query.Tags.Any(i.Tags.Contains)) && (query.AncestorIds.Length == 0 || i.GetParents().Any(p => query.AncestorIds.Contains(p.Id)))).ToArray());
            Library.Setup(x => x.UpdateItemAsync(It.IsAny<BaseItem>(), It.IsAny<BaseItem>(), It.IsAny<ItemUpdateType>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            BaseItem.LibraryManager = Library.Object;
            Devices.Setup(x => x.GetDevices(It.IsAny<DeviceQuery>())).Returns(new QueryResult<Jellyfin.Database.Implementations.Entities.Security.Device> { Items = [] });
            Sessions.Setup(x => x.AuthenticateDirect(It.IsAny<AuthenticationRequest>())).ReturnsAsync((AuthenticationRequest request) => new AuthenticationResult { AccessToken = "test-access-token", User = new UserDto { Id = request.UserId } });
            Admin = AddUser("administrator", true); Service = NewService();
        }
        public User AddUser(string name, bool admin = false) { var user = new User(name, "native", "native"); Accounts[user.Id] = user; Policies[user.Id] = new() { IsAdministrator = admin }; return user; }
        public ShareService NewService() => new(Library.Object, Users.Object, Sessions.Object, Devices.Object, Paths.Object, NullLogger<ShareService>.Instance);
        public T Item<T>(BaseItem? parent = null) where T : BaseItem, new() { var item = new T { Id = Guid.NewGuid(), Name = "Title", ParentId = parent?.Id ?? Guid.Empty, Path = "/media/test.mkv", Tags = ["original"] }; Items.Add(item); return item; }
        public Task<ShareView> Create(BaseItem item) => Service.Create(Admin.Id, new(item.Id, DateTimeOffset.UtcNow.AddHours(1), "my-series"), CancellationToken.None);
        public static string Token(ShareView link) => link.Path.Split('/').Last();
        public void Dispose() { Service.Dispose(); if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
    }
    [Fact] public async Task AdminCreatesEncryptedPersistentLinksAndOtherUsersCannotCreateOrList()
    {
        using var f = new Fixture(); var item = f.Item<Movie>(); var viewer = f.AddUser("viewer");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.Create(viewer.Id, new(item.Id, DateTimeOffset.UtcNow.AddHours(1)), default));
        Assert.Throws<UnauthorizedAccessException>(() => f.Service.List(viewer.Id, item.Id));
        var link = await f.Create(item); var token = Fixture.Token(link); Assert.Equal(32, token.Length); Assert.Contains("/q/my-series/", link.ShortPath);
        Assert.DoesNotContain(token, File.ReadAllText(Path.Combine(f.Folder, "JellyQoL.shares.json")));
        using var restarted = f.NewService(); Assert.NotNull(restarted.Lookup(token)); Assert.Equal(link.ShortPath, Assert.Single(restarted.List(f.Admin.Id, item.Id)).ShortPath);
        Assert.Null(restarted.Lookup("wrong")); Assert.Null(restarted.Lookup(new string('a',32)));
    }
    [Fact] public async Task SeriesScopeIncludesDescendantsAndPreservesUnrelatedTags()
    {
        using var f = new Fixture(); var series = f.Item<Series>(); var season = f.Item<Season>(series); var episode = f.Item<Episode>(season); var other = f.Item<Movie>();
        var view = await f.Create(series); var link = f.Service.Lookup(Fixture.Token(view))!;
        Assert.True(f.Service.Allowed(link, episode.Id)); Assert.False(f.Service.Allowed(link, other.Id)); Assert.DoesNotContain(link.Tag, other.Tags);
        Assert.All(new BaseItem[] {series,season,episode}, item => { Assert.Contains(link.Tag,item.Tags); Assert.Contains("original",item.Tags); });
        await f.Service.Revoke(f.Admin.Id,link.Id,default); Assert.All(new BaseItem[] {series,season,episode},item=>Assert.Equal(["original"],item.Tags));
    }
    [Fact] public async Task EpisodeShareNeverTagsOrGrantsItsParentOrSibling()
    {
        using var f = new Fixture(); var series = f.Item<Series>(); var a = f.Item<Episode>(series); var b = f.Item<Episode>(series);
        var view = await f.Create(a); var link = f.Service.Lookup(Fixture.Token(view))!;
        Assert.True(f.Service.Allowed(link,a.Id)); Assert.False(f.Service.Allowed(link,series.Id)); Assert.False(f.Service.Allowed(link,b.Id)); Assert.DoesNotContain(link.Tag,series.Tags); Assert.DoesNotContain(link.Tag,b.Tags);
    }
    [Fact] public async Task GuestPolicyIsRestrictedAndRevocationCancelsLiveRequestsAndDeletesOnlyGuest()
    {
        using var f = new Fixture(); var item=f.Item<Movie>(); var view=await f.Create(item); var auth=await f.Service.Redeem(Fixture.Token(view),"test-device-1234567890","127.0.0.1",default); var grant=f.Service.ForGuest(auth.User.Id)!;
        var policy=f.Policies[auth.User.Id];Assert.True(policy.IsHidden);Assert.False(policy.IsAdministrator);Assert.False(policy.EnableContentDeletion);Assert.False(policy.EnableContentDownloading);Assert.False(policy.EnableRemoteControlOfOtherUsers);Assert.False(policy.EnableLiveTvAccess);Assert.Equal([grant.Tag],policy.AllowedTags);Assert.Equal(ShareGuestAuthentication.ProviderId,policy.AuthenticationProviderId);
        var lifetime=f.Service.Lifetime(grant);Assert.False(lifetime.IsCancellationRequested);await f.Service.Revoke(f.Admin.Id,grant.Id,default);Assert.True(lifetime.IsCancellationRequested);Assert.Null(f.Service.Lookup(Fixture.Token(view)));Assert.False(f.Accounts.ContainsKey(auth.User.Id));Assert.True(f.Accounts.ContainsKey(f.Admin.Id));Assert.True(f.Policies[auth.User.Id].IsDisabled);
    }
    [Fact] public async Task ExpirationIsDeniedBeforeCleanupAndIsCleanedOnRestartSweep()
    {
        using var f=new Fixture();var item=f.Item<Movie>();var view=await f.Create(item);var auth=await f.Service.Redeem(Fixture.Token(view),"test-device-1234567890","127.0.0.1",default);var grant=f.Service.ForGuest(auth.User.Id)!;grant.Expires=DateTime.UtcNow.AddSeconds(-1);
        Assert.Null(f.Service.Lookup(Fixture.Token(view)));await Assert.ThrowsAsync<KeyNotFoundException>(()=>f.Service.Redeem(Fixture.Token(view),"test-device-1234567890","127.0.0.1",default));await f.Service.Sweep(default);Assert.True(grant.Cleaned);Assert.False(f.Accounts.ContainsKey(auth.User.Id));Assert.DoesNotContain(grant.Tag,item.Tags);
    }
    [Theory]
    [InlineData("/Items/abc","DELETE",false)] [InlineData("/Users","GET",false)] [InlineData("/Sessions","GET",false)] [InlineData("/Sessions/abc/Playing","POST",false)] [InlineData("/SyncPlay/List","GET",false)] [InlineData("/LiveTv/Channels","GET",false)] [InlineData("/MediaHider/Extras","GET",false)] [InlineData("/Videos/abc/stream.mp4","GET",true)] [InlineData("/Items/abc/PlaybackInfo","POST",true)] [InlineData("/Shows/abc/Episodes","GET",true)]
    public void CoreRoutesAreExplicitlyRestricted(string path,string method,bool expected) => Assert.Equal(expected,ShareGuestFilter.RouteAllowed(path,method));
    private static ActionContext Context(Guid guest, string path, string method = "GET", string controller = "Items")
    {
        var http = new DefaultHttpContext(); http.Request.Path = path; http.Request.Method = method;
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("Jellyfin-UserId", guest.ToString())], "test"));
        return new ActionContext(http, new RouteData(), new ControllerActionDescriptor { ControllerName = controller, ControllerTypeInfo = typeof(SharesController).GetTypeInfo(), MethodInfo = typeof(SharesController).GetMethod(nameof(SharesController.Guest))! });
    }
    [Fact] public async Task ActiveListIncludesEveryTitleButNeverEndedLinksAndRequiresAnAdministrator()
    {
        using var f = new Fixture(); var first = await f.Create(f.Item<Movie>()); var second = await f.Create(f.Item<Series>());
        Assert.Equal(2, f.Service.ListActive(f.Admin.Id).Length);
        Assert.Throws<UnauthorizedAccessException>(() => f.Service.ListActive(f.AddUser("viewer").Id));
        await f.Service.Revoke(f.Admin.Id, first.Id, default);
        Assert.Equal(second.Id, Assert.Single(f.Service.ListActive(f.Admin.Id)).Id);
        f.Service.Lookup(Fixture.Token(second))!.Expires = DateTime.UtcNow.AddSeconds(-1);
        Assert.Empty(f.Service.ListActive(f.Admin.Id));
    }
    [Theory]
    [InlineData("itemId")] [InlineData("parentId")] [InlineData("mediaSourceId")] [InlineData("userId")]
    public async Task FilterRejectsOtherItemsSourcesParentsAndUsers(string field)
    {
        using var f = new Fixture(); var item = f.Item<Movie>(); var other = f.Item<Movie>(); var view = await f.Create(item);
        var auth = await f.Service.Redeem(Fixture.Token(view), "test-device-1234567890", "", default);
        var action = Context(auth.User.Id, "/Items/" + item.Id);
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?> { [field] = other.Id }, new object());
        var called = false; await new ShareGuestFilter(f.Service, f.Users.Object).OnActionExecutionAsync(context, () => { called = true; return Task.FromResult(new ActionExecutedContext(action, [], new object())); });
        Assert.False(called); Assert.Equal(403, Assert.IsType<StatusCodeResult>(context.Result).StatusCode);
    }
    [Fact] public async Task FilterConstrainsOptionalUserAndRejectsPlaybackBodyOutsideShare()
    {
        using var f = new Fixture(); var item = f.Item<Movie>(); var other = f.Item<Movie>(); var view = await f.Create(item);
        var auth = await f.Service.Redeem(Fixture.Token(view), "test-device-1234567890", "", default);
        var action = Context(auth.User.Id, "/Sessions/Playing", "POST", "Session");
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?> { ["body"] = new MediaBrowser.Model.Session.PlaybackStartInfo { ItemId = other.Id } }, new object());
        await new ShareGuestFilter(f.Service, f.Users.Object).OnActionExecutionAsync(context, () => throw new Exception("must not execute"));
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(context.Result).StatusCode);
        action = Context(auth.User.Id, "/Items");
        context = new ActionExecutingContext(action, [], new Dictionary<string, object?> { ["userId"] = null }, new object());
        var result = new ActionExecutedContext(action, [], new object()) { Result = new OkObjectResult(new QueryResult<BaseItemDto> { Items = [new() { Id = item.Id }, new() { Id = other.Id }], TotalRecordCount = 2 }) };
        await new ShareGuestFilter(f.Service, f.Users.Object).OnActionExecutionAsync(context, () => Task.FromResult(result));
        Assert.Equal(auth.User.Id, context.ActionArguments["userId"]);
        Assert.Equal(item.Id, Assert.Single(Assert.IsType<QueryResult<BaseItemDto>>(Assert.IsType<OkObjectResult>(result.Result).Value).Items).Id);
    }
    [Fact] public async Task ResultFilterHidesOnlyInternalShareTags()
    {
        using var f = new Fixture(); var action = Context(f.Admin.Id, "/Items");
        var dto = new BaseItemDto { Tags = ["visible", "jqol-share-internal"] };
        var context = new ResultExecutingContext(action, [], new OkObjectResult(dto), new object());
        await new ShareGuestFilter(f.Service, f.Users.Object).OnResultExecutionAsync(context, () => Task.FromResult(new ResultExecutedContext(action, [], context.Result, new object())));
        Assert.Equal(["visible"], dto.Tags);
    }
    [Fact] public async Task NormalMetadataEditsPreserveShareAccessAndAllowChangingOrdinaryTags()
    {
        using var f = new Fixture(); var item = f.Item<Movie>(); var view = await f.Create(item); var grant = f.Service.Lookup(Fixture.Token(view))!;
        var dto = new BaseItemDto { Id = item.Id, Tags = ["new-visible-tag"] };
        var action = Context(f.Admin.Id, "/Items/" + item.Id, "POST");
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?> { ["request"] = dto }, new object());
        await new ShareGuestFilter(f.Service, f.Users.Object).OnActionExecutionAsync(context, () => Task.FromResult(new ActionExecutedContext(action, [], new object())));
        Assert.Equal(["new-visible-tag", grant.Tag], dto.Tags); Assert.DoesNotContain("original", dto.Tags);
    }
    [Fact] public async Task InvalidDatesAliasesAndUnsupportedItemsAreRejected()
    {
        using var f=new Fixture();var movie=f.Item<Movie>();var folder=f.Item<Folder>();
        await Assert.ThrowsAsync<ArgumentException>(()=>f.Service.Create(f.Admin.Id,new(movie.Id,DateTimeOffset.UtcNow.AddSeconds(-1)),default));
        await Assert.ThrowsAsync<ArgumentException>(()=>f.Service.Create(f.Admin.Id,new(movie.Id,DateTimeOffset.UtcNow.AddHours(1),"../outside"),default));
        await Assert.ThrowsAsync<ArgumentException>(()=>f.Service.Create(f.Admin.Id,new(folder.Id,DateTimeOffset.UtcNow.AddHours(1)),default));
        await Assert.ThrowsAsync<AuthenticationException>(()=>new ShareGuestAuthentication().Authenticate("guest","password"));
    }
}
