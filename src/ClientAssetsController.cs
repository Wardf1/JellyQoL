using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Jellyfin.Plugin.MediaHider;
[ApiController]
[Route("MediaHider")]
public sealed class ClientAssetsController : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("ShareClient.js")]
    public ActionResult Shares() { var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.MediaHider.src.ShareClient.js"); return stream is null ? NotFound() : File(stream,"application/javascript; charset=utf-8"); }
    // Only the static UI script is public. All visibility data and mutations require an administrator.
    [AllowAnonymous]
    [HttpGet("Client.js")]
    public ActionResult Script()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.MediaHider.src.Client.js");
        return stream is null ? NotFound() : File(stream, "application/javascript; charset=utf-8");
    }
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [HttpGet("Features")]
    public ActionResult<FilterFeatures> Features() => Ok(new FilterFeatures(Plugin.Instance.Configuration.QoL.EnableFilterWarnings, Plugin.Instance.Configuration.QoL.AnimateFilterWarnings));
    [AllowAnonymous]
    [HttpGet("FilterWarnings.js")]
    public ActionResult FilterWarnings()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.MediaHider.src.FilterWarnings.js");
        return stream is null ? NotFound() : File(stream, "application/javascript; charset=utf-8");
    }
    [Authorize]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [HttpGet("Extras")]
    public ActionResult<QoLSettings> Extras() => Ok(Plugin.Instance.Configuration.QoL);
    [AllowAnonymous]
    [HttpGet("WebExtras.js")]
    public ActionResult WebExtras()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.MediaHider.src.WebExtras.js");
        return stream is null ? NotFound() : File(stream, "application/javascript; charset=utf-8");
    }
    [AllowAnonymous]
    [HttpGet("NotificationClient.js")]
    public ActionResult Notifications()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.MediaHider.src.NotificationClient.js");
        return stream is null ? NotFound() : File(stream, "application/javascript; charset=utf-8");
    }    [AllowAnonymous]
    [HttpGet("MediaBar.js")]
    public ActionResult MediaBar()
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.MediaHider.src.MediaBar.js");
        return stream is null ? NotFound() : File(stream, "application/javascript; charset=utf-8");
    }}
