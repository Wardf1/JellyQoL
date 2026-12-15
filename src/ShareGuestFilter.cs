using System.Security.Claims;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.MediaHider;

// Every native request is checked server-side; hiding the browser's navigation is only cosmetic.
public sealed class ShareGuestFilter(ShareService shares, IUserManager users) : IAsyncResourceFilter, IAsyncActionFilter, IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        // The native allow-list uses tags internally; they are not title metadata for viewers.
        if (context.Result is ObjectResult output) {
            IEnumerable<BaseItemDto> items = output.Value switch {
                BaseItemDto item => [item], QueryResult<BaseItemDto> list => list.Items,
                IEnumerable<BaseItemDto> list => list, _ => []
            };
            foreach (var item in items)
                if (item.Tags is not null) item.Tags = item.Tags.Where(tag => !tag.StartsWith("jqol-share-", StringComparison.Ordinal)).ToArray();
        }
        await next().ConfigureAwait(false);
    }
    private static Guid UserId(FilterContext context) => Guid.TryParse(context.HttpContext.User.FindFirstValue("Jellyfin-UserId"), out var id) ? id : Guid.Empty;
    private bool Guest(FilterContext context) { var id = UserId(context); return id != Guid.Empty && ShareGuestAuthentication.IsManaged(users.GetUserById(id)); }
    private static bool Active(GuestShare? share) => share is not null && !share.Revoked && !share.Preparing && share.Expires > DateTime.UtcNow;
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (!Guest(context)) { await next().ConfigureAwait(false); return; }
        var share = shares.ForGuest(UserId(context));
        if (!Active(share)) { context.Result = new StatusCodeResult(403); return; }
        var descriptor = context.ActionDescriptor as ControllerActionDescriptor;
        if (descriptor?.ControllerTypeInfo.Assembly.GetName().Name != "Jellyfin.Api" && !(descriptor?.ControllerTypeInfo.AsType() == typeof(SharesController) && descriptor.MethodInfo.Name == nameof(SharesController.Guest))) {
            context.Result = new StatusCodeResult(403); return;
        }
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
        using var cancel = shares.Lifetime(share!).Register(context.HttpContext.Abort);
        await next().ConfigureAwait(false);
    }
    public static bool RouteAllowed(string path, string method)
    {
        path = path.Trim('/').ToLowerInvariant();
        if (path == "mediahider/shares/guest") return method == "GET";
        if (method == "GET" && (path is "system/info" or "system/info/public" || path.StartsWith("branding/", StringComparison.Ordinal) || path.StartsWith("localization/", StringComparison.Ordinal))) return true;
        if (path.StartsWith("syncplay", StringComparison.Ordinal) || path.StartsWith("livetv", StringComparison.Ordinal)) return false;
        if (path.StartsWith("sessions", StringComparison.Ordinal)) return method == "POST" && path is "sessions/playing" or "sessions/playing/progress" or "sessions/playing/stopped" or "sessions/capabilities" or "sessions/capabilities/full" or "sessions/logout";
        if (method == "POST" && path.Split('/') is ["items", _, "playbackinfo"]) return true;
        if (path == "videos/activeencodings") return method == "DELETE";
        if (method == "GET" && (path.StartsWith("videos/", StringComparison.Ordinal) || path.StartsWith("audio/", StringComparison.Ordinal))) return !path.Contains("download", StringComparison.Ordinal);
        if (method == "GET" && (path == "items" || path.StartsWith("items/", StringComparison.Ordinal) || path.StartsWith("shows/", StringComparison.Ordinal) || path == "userviews"))
            return !path.Contains("download", StringComparison.Ordinal) && !path.Contains("file", StringComparison.Ordinal);
        if (path.StartsWith("users/", StringComparison.Ordinal)) {
            var parts = path.Split('/');
            if (method == "GET") return parts.Length == 2 || parts.Length > 2 && parts[2] is "items" or "views" or "images";
            return method == "POST" && parts.Length > 3 && parts[2] is "playeditems" or "favoriteitems";
        }
        if (path.StartsWith("useritems/", StringComparison.Ordinal)) return method == "GET" || method == "POST" && (path.Contains("/played", StringComparison.Ordinal) || path.EndsWith("/userdata", StringComparison.Ordinal));
        return path.StartsWith("displaypreferences/", StringComparison.Ordinal) && method is "GET" or "POST";
    }
    private static readonly HashSet<string> ItemFields = new(StringComparer.OrdinalIgnoreCase) { "id", "itemId", "itemIds", "ids", "parentId", "seriesId", "seasonId", "mediaSourceId" };
    private bool ItemValue(GuestShare share, object? value)
    {
        if (value is null) return true;
        if (value is Guid id) return id == Guid.Empty || shares.Allowed(share, id);
        if (value is IEnumerable<Guid> ids) return ids.All(id => shares.Allowed(share, id));
        if (value is string text) return text.Length == 0 || text.Split(',', StringSplitOptions.RemoveEmptyEntries).All(t => Guid.TryParse(t, out var itemId) && shares.Allowed(share, itemId));
        return false;
    }
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!Guest(context)) {
            // Metadata editors receive the same clean DTO as detail pages. Preserve the
            // reserved allow-list tags when saving an otherwise normal metadata edit.
            if (context.HttpContext.Request.Method == "POST" && context.HttpContext.Request.Path.Value?.Trim('/').Split('/') is [var prefix, var idText]
                && prefix.Equals("Items", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(idText, out var itemId))
                foreach (var item in context.ActionArguments.Values.OfType<BaseItemDto>()) item.Tags = shares.PreserveInternalTags(itemId, item.Tags ?? []);
            await next().ConfigureAwait(false); return;
        }
        var user = UserId(context); var share = shares.ForGuest(user);
        if (!Active(share) || !RouteAllowed(context.HttpContext.Request.Path.Value ?? "", context.HttpContext.Request.Method)) { context.Result = new StatusCodeResult(403); return; }
        var descriptor = (ControllerActionDescriptor)context.ActionDescriptor;
        var controller = descriptor.ControllerName;
        foreach (var key in context.ActionArguments.Keys.ToArray()) {
            var value = context.ActionArguments[key];
            if (key.Equals("userId", StringComparison.OrdinalIgnoreCase)) {
                if (value is Guid supplied && supplied != user && supplied != Guid.Empty) { context.Result = new StatusCodeResult(403); return; }
                context.ActionArguments[key] = user;
            } else if (key.Equals("id", StringComparison.OrdinalIgnoreCase) && controller is "User" or "Users") {
                if (value is Guid supplied && supplied != user) { context.Result = new StatusCodeResult(403); return; }
            } else if (ItemFields.Contains(key) && !controller.Equals("DisplayPreferences", StringComparison.OrdinalIgnoreCase) && !ItemValue(share!, value)) {
                context.Result = new StatusCodeResult(403); return;
            }
            if (key is "liveStreamId" or "openToken" && value is string external && external.Length > 0) { context.Result = new StatusCodeResult(403); return; }
            if (value is not null && (value.GetType().Namespace?.StartsWith("MediaBrowser.Model", StringComparison.Ordinal) == true || value.GetType().Namespace?.StartsWith("Jellyfin.Api", StringComparison.Ordinal) == true)) {
                foreach (var field in value.GetType().GetProperties().Where(p => p.Name == "UserId")) {
                    if (field.GetValue(value) is Guid supplied && supplied != Guid.Empty && supplied != user) { context.Result = new StatusCodeResult(403); return; }
                    if (field.CanWrite) field.SetValue(value, user);
                }
                foreach (var field in value.GetType().GetProperties().Where(p => p.Name is "LiveStreamId" or "OpenToken"))
                    if (field.GetValue(value) is string externalId && externalId.Length > 0) { context.Result = new StatusCodeResult(403); return; }
                foreach (var field in value.GetType().GetProperties().Where(p => p.Name is "ItemId" or "MediaSourceId"))
                    if (!ItemValue(share!, field.GetValue(value))) { context.Result = new StatusCodeResult(403); return; }
            }
        }
        if (context.HttpContext.Request.Method == "DELETE") {
            var device = context.HttpContext.User.FindFirstValue("Jellyfin-DeviceId");
            if (string.IsNullOrEmpty(device) || context.HttpContext.Request.Query["deviceId"] != device) { context.Result = new StatusCodeResult(403); return; }
        }
        var result = await next().ConfigureAwait(false);
        if (result.Result is ObjectResult output) {
            if (context.HttpContext.Request.Path.Value?.Trim('/').Equals("System/Info", StringComparison.OrdinalIgnoreCase) == true && output.Value is not null) {
                var source = output.Value; output.Value = new[] { "Id", "ServerName", "Version", "ProductName", "StartupWizardCompleted" }.ToDictionary(name => name, name => source.GetType().GetProperty(name)?.GetValue(source));
            }
            bool Allowed(BaseItemDto dto) => shares.Allowed(share!, dto.Id);
            if (output.Value is QueryResult<BaseItemDto> list) { list.Items = list.Items.Where(Allowed).ToArray(); list.TotalRecordCount = list.Items.Count; }
            else if (output.Value is BaseItemDto[] array) output.Value = array.Where(Allowed).ToArray();
            else if (output.Value is BaseItemDto item && !Allowed(item)) result.Result = new NotFoundResult();
        }
    }
}
