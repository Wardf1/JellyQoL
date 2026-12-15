using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.MediaHider;

public sealed record ShareRedeem(string Token, string DeviceId);
[ApiController]
[Route("MediaHider/Shares")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SharesController(ShareService shares, ILibraryManager library) : ControllerBase
{
    private Guid AccountId => Guid.TryParse(User.FindFirstValue("Jellyfin-UserId"), out var id) ? id : throw new UnauthorizedAccessException();
    [HttpGet]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult<ShareView[]> List([FromQuery] Guid itemId) => Ok(shares.List(AccountId, itemId));
    [HttpGet("Active")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult<ShareView[]> Active() => Ok(shares.ListActive(AccountId));
    [HttpPost]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<ActionResult<ShareView>> Create([FromBody] ShareCreate request, CancellationToken ct)
    {
        try { return Ok(await shares.Create(AccountId, request, ct).ConfigureAwait(false)); }
        catch (ArgumentException ex) { return BadRequest(ex.Message); }
    }
    [HttpPost("{id:guid}/Revoke")]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<ActionResult> Revoke(Guid id, CancellationToken ct)
    {
        try { await shares.Revoke(AccountId, id, ct).ConfigureAwait(false); return NoContent(); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
    [HttpGet("Guest")]
    public ActionResult Guest()
    {
        var link = shares.ForGuest(AccountId);
        return link is null ? Ok(new { IsGuest = false }) : Ok(new { IsGuest = true, ItemId = link.ItemId, Name = library.GetItemById(link.ItemId)?.Name, link.Expires });
    }
    [HttpPost("Redeem")]
    [AllowAnonymous]
    [RequestSizeLimit(2048)]
    public async Task<ActionResult> Redeem([FromBody] ShareRedeem request, CancellationToken ct)
    {
        NoStore();
        try {
            var auth = await shares.Redeem(request.Token, request.DeviceId, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "", ct).ConfigureAwait(false);
            var link = shares.Lookup(request.Token); if (link is null) return NotFound();
            return Ok(new { Authentication = auth, DeviceId = "jqol-share-" + request.DeviceId, link.ItemId, link.Expires });
        } catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException) { return BadRequest(); }
    }
    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store"; Response.Headers["Referrer-Policy"] = "no-referrer"; Response.Headers["X-Content-Type-Options"] = "nosniff";
    }
    [HttpGet("Open/{token}")]
    [HttpGet("/q/{token}")]
    [HttpGet("/q/{alias}/{token}")]
    [AllowAnonymous]
    public ActionResult Open(string token)
    {
        NoStore(); var link = shares.Lookup(token);
        if (link is null) return new ContentResult { StatusCode = 410, ContentType = "text/html; charset=utf-8", Content = "<!doctype html><meta charset=utf-8><title>Link unavailable</title><p>Link wygasł lub został unieważniony. / This link has expired or was revoked.</p>" };
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        Response.Headers["Content-Security-Policy"] = $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'";
        var config = JsonSerializer.Serialize(new { Base = Request.PathBase.Value ?? "", Token = token });
        var html = $$$"""
<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Jellyfin — shared media</title>
<style nonce="{{{nonce}}}">body{margin:0;min-height:100vh;display:grid;place-items:center;background:#11151d;color:#eef2f8;font:16px/1.6 system-ui}main{box-sizing:border-box;width:min(34rem,calc(100% - 2rem));padding:2rem;border:1px solid #ffffff24;border-radius:20px;background:#1a202b}button{border:0;border-radius:9px;padding:.9em 1.4em;background:#167bc4;color:white;font:inherit;cursor:pointer}button:disabled{opacity:.5}#notice{color:#ffd799}p{overflow-wrap:anywhere}</style></head>
<body><main><h1 id="title"></h1><p id="intro"></p><p id="notice"></p><button id="open" type="button"></button><p id="status" role="status"></p></main>
<script nonce="{{{nonce}}}">
const config={{{config}}},pl=/^pl/i.test(navigator.language),words=pl?{title:'Udostępniony materiał',intro:'Link zapewnia czasowy dostęp do wybranego materiału bez rejestracji.',notice:'Ta przeglądarka ma zapisaną sesję Jellyfin. Otwarcie linku przełączy ją na konto gościa. Możesz też użyć okna prywatnego.',open:'Otwórz materiał',busy:'Otwieranie…',error:'Nie udało się otworzyć linku. Mógł wygasnąć lub zostać unieważniony.'}:{title:'Shared media',intro:'This link provides temporary access without registration.',notice:'This browser has a saved Jellyfin session. Continuing switches it to the guest account. You can also use a private window.',open:'Open media',busy:'Opening…',error:'Could not open this link. It may have expired or been revoked.'};
document.documentElement.lang=pl?'pl':'en';for(const key of ['title','intro','open'])document.getElementById(key).textContent=words[key];
let previous;try{previous=localStorage.getItem('jellyfin_credentials');if(previous&&JSON.parse(previous).Servers?.some(s=>s.AccessToken))document.getElementById('notice').textContent=words.notice;}catch(_){}
document.getElementById('open').onclick=async()=>{const button=document.getElementById('open');button.disabled=true;document.getElementById('status').textContent=words.busy;
try{const device=crypto.randomUUID?.()||Array.from(crypto.getRandomValues(new Uint8Array(20)),b=>b.toString(16).padStart(2,'0')).join('');
const response=await fetch(config.Base+'/MediaHider/Shares/Redeem',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({Token:config.Token,DeviceId:device})});if(!response.ok)throw Error();const result=await response.json();
const info=await fetch(config.Base+'/System/Info/Public').then(r=>r.json());const address=location.origin+config.Base;let credentials;try{credentials=JSON.parse(previous||'{"Servers":[]}');}catch(_){credentials={Servers:[]};}
if(!Array.isArray(credentials.Servers))credentials.Servers=[];credentials.Servers=credentials.Servers.filter(s=>s.Id!==info.Id);credentials.Servers.push({ManualAddress:address,manualAddressOnly:true,Name:info.ServerName||'Jellyfin',Id:info.Id,LastConnectionMode:2,AccessToken:result.Authentication.AccessToken,UserId:result.Authentication.User.Id,DateLastAccessed:Date.now()});
if(!localStorage.getItem('_deviceId2')?.startsWith('jqol-share-')||!sessionStorage.getItem('jqol-share-backup'))sessionStorage.setItem('jqol-share-backup',JSON.stringify({credentials:previous,device:localStorage.getItem('_deviceId2')}));sessionStorage.setItem('jqol-share-origin',location.href);localStorage.setItem('jellyfin_credentials',JSON.stringify(credentials));localStorage.setItem('_deviceId2',result.DeviceId);
location.replace(config.Base+'/web/index.html#/details?id='+encodeURIComponent(result.ItemId)+'&serverId='+encodeURIComponent(info.Id));
}catch(_){document.getElementById('status').textContent=words.error;button.disabled=false;}};
</script></body></html>
""";
        return Content(html, "text/html; charset=utf-8");
    }
}
