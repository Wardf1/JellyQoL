const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { JSDOM, VirtualConsole } = require('jsdom');
const code = fs.readFileSync(path.join(__dirname, '../src/ShareClient.js'), 'utf8');
const item = '11111111111111111111111111111111';
const pause = () => new Promise(resolve => setTimeout(resolve, 30));
function fixture(t, options = {}) {
    const console = new VirtualConsole();console.on('jsdomError',error=>{if(!/navigation/i.test(error.message))throw error;});
    const dom = new JSDOM('<!doctype html><html lang="'+(options.lang || 'en')+'"><head></head><body>'+(options.header || '')+'</body></html>', { url: 'https://jellyfin.test/base/web/index.html#/details?id='+item, runScripts: 'outside-only',virtualConsole:console });
    t.after(() => dom.window.close());
    const w=dom.window, calls=[], timers=[], identity={ id:'admin', admin:options.admin!==false };
    w.HTMLElement.prototype.getClientRects=function(){return this.isConnected?[{width:44,height:44}]:[];};
    w.setInterval=(callback,ms)=>{timers.push({callback,ms});return timers.length;};
    const link={Id:item,Name:'<script>unsafe</script>',Expires:new Date(Date.now()+3600000).toISOString(),Active:true,Path:'/MediaHider/Shares/Open/random-key',ShortPath:'/q/custom/random-key'};
    w.ApiClient={getCurrentUserId:()=>identity.id,serverAddress:()=> 'https://jellyfin.test/base',getCurrentUser:options.getUser || (async()=>({Policy:{IsAdministrator:identity.admin}})),getUrl:p=>'/base/'+p,ajax:async req=>{calls.push(req);if(req.url.endsWith('/Guest'))return options.guest || {IsGuest:false};if(req.url.endsWith('/Revoke')){link.Active=false;return;}if(req.type==='GET')return options.links || [link];return link;}};
    w.eval(code);
    return {w,calls,identity,timers,root:()=>w.document.querySelector('#jqol-share-popup')?.shadowRoot};
}
for(const lang of ['en','pl']) test(lang+': popup creates full and short links, renders names as text and revokes',async t=>{
    const f=fixture(t,{lang});await f.w.JellyQoLShares.open(item);await pause();const r=f.root();
    assert.equal(r.querySelector('h2').textContent,lang==='pl'?'Udostępnij czasowo':'Share temporarily');
    assert.equal(r.querySelector('strong').textContent,'<script>unsafe</script>');assert.equal(r.querySelector('script'),null);
    r.querySelector('input[type=text]').value='my-series';r.querySelector('form').dispatchEvent(new f.w.Event('submit',{cancelable:true}));await pause();
    const create=f.calls.find(c=>c.type==='POST');assert.equal(JSON.parse(create.data).Alias,'my-series');
    assert.ok([...r.querySelectorAll('input[readonly]')].some(n=>n.value==='https://jellyfin.test/base/q/custom/random-key'));
    [...r.querySelectorAll('.entry button')].find(n=>n.textContent===(lang==='pl'?'Unieważnij':'Revoke')).click();await pause();assert.ok(f.calls.some(c=>c.url.endsWith('/Revoke')));
    assert.equal(r.querySelectorAll('.entry').length,0);
    r.querySelector('dialog').dispatchEvent(new f.w.Event('cancel',{cancelable:true}));assert.equal(f.root(),undefined);
});
test('share popup never shows revoked or expired links and removes entries that expire while open',async t=>{
    const expires=new Date(Date.now()+3600000).toISOString();
    const links=[{Id:item,Name:'Active',Active:true,Expires:expires,ShortPath:'/q/test'},
        {Name:'Revoked',Active:false,Expires:expires},{Name:'Ended',Active:false,Expires:new Date(0).toISOString()},
        {Name:'Expired since response',Active:true,Expires:new Date(0).toISOString()}];
    const f=fixture(t,{links});await f.w.JellyQoLShares.open(item);await pause();const r=f.root();
    assert.deepEqual([...r.querySelectorAll('.entry strong')].map(n=>n.textContent),['Active']);
    r.querySelector('.entry').dataset.expires=new Date(0).toISOString();f.timers.find(timer=>timer.ms===1000).callback();
    assert.equal(r.querySelectorAll('.entry').length,0);assert.equal(r.querySelector('[data-share-links]').hidden,true);
});
test('ordinary accounts cannot open admin controls',async t=>{const f=fixture(t,{admin:false});await f.w.JellyQoLShares.open(item);assert.equal(f.root(),undefined);assert.equal(f.calls.some(c=>c.url.includes('?itemId')),false);});
test('active links list safely renders titles and supports copying and revocation',async t=>{
    const f=fixture(t);const main=f.w.document.createElement('main');f.w.document.body.append(main);
    await f.w.JellyQoLShares.renderActive(main);
    assert.equal(main.querySelector('h3').textContent,'<script>unsafe</script>');assert.equal(main.querySelector('script'),null);
    assert.equal(main.querySelectorAll('input[readonly]').length,2);
    let copied;Object.defineProperty(f.w.navigator,'clipboard',{value:{writeText:async text=>{copied=text;}}});
    main.querySelector('.jqn-field button').click();await pause();assert.match(copied,/\/MediaHider\/Shares\/Open\//);
    main.querySelector('.jqn-card-body>button').click();await pause();assert.ok(f.calls.some(c=>c.url.endsWith('/Revoke')));
});
test('ordinary accounts cannot render or fetch the active links list',async t=>{
    const f=fixture(t,{admin:false});await f.w.JellyQoLShares.renderActive(f.w.document.body);
    assert.equal(f.w.document.querySelector('[data-jqol-active-shares]'),null);assert.equal(f.calls.some(c=>c.url.endsWith('/Active')),false);
});
test('account switch while administrator lookup is pending cannot show controls',async t=>{let resolve;const f=fixture(t,{getUser:()=>new Promise(r=>resolve=r)});const opening=f.w.JellyQoLShares.open(item);f.identity.id='viewer';resolve({Policy:{IsAdministrator:true}});await opening;assert.equal(f.root(),undefined);});
test('navigation while administrator lookup is pending cannot reopen a stale popup',async t=>{let resolve;const f=fixture(t,{getUser:()=>new Promise(r=>resolve=r)});const opening=f.w.JellyQoLShares.open(item);f.w.location.hash='/home';resolve({Policy:{IsAdministrator:true}});await opening;assert.equal(f.root(),undefined);});
test('invalid recipient addresses never create links and navigation closes popup',async t=>{const f=fixture(t);await f.w.JellyQoLShares.open(item);const r=f.root();r.querySelector('input[type=url]').value='https://user:secret@example.test';r.querySelector('form').dispatchEvent(new f.w.Event('submit',{cancelable:true}));await pause();assert.equal(f.calls.some(c=>c.type==='POST'),false);f.w.dispatchEvent(new f.w.Event('hashchange'));assert.equal(f.root(),undefined);});

test('guest access has no bottom banner and still pauses playback when access expires',async t=>{
    const guest={IsGuest:true,ItemId:item,Expires:new Date(Date.now()+3600000).toISOString()};
    const f=fixture(t,{admin:false,guest});let pauses=0;
    const video=f.w.document.createElement('video');video.pause=()=>pauses++;f.w.document.body.append(video);
    await pause();assert.ok(f.w.document.documentElement.classList.contains('jqol-share-guest'));
    assert.equal(f.w.document.querySelector('#jqol-share-guest-bar'),null);assert.equal(pauses,0);
    guest.Expires=new Date(0).toISOString();f.timers.find(timer=>timer.ms===1000).callback();
    assert.equal(pauses,1);assert.equal(f.w.document.querySelector('#jqol-share-guest-bar'),null);
});

const guestHeader='<div class="MuiToolbar-root"><div class="je-header-actions-host"><button aria-controls="app-remote-play-menu">Cast</button></div><div style="width:48px"><button aria-controls="app-user-menu">Avatar</button></div></div>';
for(const lang of ['en','pl'])test(lang+': guest exit uses Material Icons in the actions host and restores the previous session',async t=>{
    const f=fixture(t,{lang,admin:false,header:guestHeader,guest:{IsGuest:true,ItemId:item,Expires:new Date(Date.now()+3600000).toISOString()}});
    const previous=JSON.stringify({Servers:[{Id:'prior',UserId:'prior-user',AccessToken:'fixture-token'}]});
    f.w.localStorage.setItem('jellyfin_credentials',JSON.stringify({Servers:[{UserId:'admin'}]}));f.w.localStorage.setItem('_deviceId2','jqol-share-fixture');
    f.w.sessionStorage.setItem('jqol-share-backup',JSON.stringify({credentials:previous,device:'prior-device'}));
    await pause();const exit=f.w.document.getElementById('jqol-share-exit');assert.equal(exit.parentElement.className,'je-header-actions-host');
    assert.equal(exit.querySelector('.material-icons').textContent,'logout');assert.equal(exit.title,lang==='pl'?'Zakończ dostęp gościa':'Leave guest access');
    const replacement=f.w.document.createElement('div');replacement.className='je-header-actions-host';exit.parentElement.replaceWith(replacement);
    f.timers.find(timer=>timer.ms===1000).callback();assert.equal(f.w.document.querySelectorAll('#jqol-share-exit').length,1);assert.equal(exit.parentElement,replacement);
    exit.click();await pause();assert.ok(f.calls.some(c=>c.type==='POST'&&c.url==='/base/Sessions/Logout'));
    assert.equal(f.w.localStorage.getItem('jellyfin_credentials'),previous);assert.equal(f.w.localStorage.getItem('_deviceId2'),'prior-device');
    assert.equal(f.w.sessionStorage.getItem('jqol-share-backup'),null);assert.equal(f.w.document.getElementById('jqol-share-exit'),null);
});
test('an expired guest can exit after logout fails without clearing unrelated saved servers',async t=>{
    const f=fixture(t,{admin:false,header:guestHeader,guest:{IsGuest:true,ItemId:item,Expires:new Date(0).toISOString()}});
    await pause();f.w.localStorage.setItem('jellyfin_credentials',JSON.stringify({Servers:[{UserId:'admin'},{UserId:'other-user',Id:'other-server'}]}));f.w.localStorage.setItem('_deviceId2','jqol-share-fixture');
    f.w.ApiClient.ajax=async()=>{throw Error('expired');};f.w.document.getElementById('jqol-share-exit').click();await pause();
    assert.deepEqual(JSON.parse(f.w.localStorage.getItem('jellyfin_credentials')).Servers,[{UserId:'other-user',Id:'other-server'}]);assert.equal(f.w.localStorage.getItem('_deviceId2'),null);
});
test('normal accounts never receive the guest exit control',async t=>{
    for(const admin of [true,false]){const f=fixture(t,{admin,header:guestHeader});await pause();assert.equal(f.w.document.getElementById('jqol-share-exit'),null);}
});
test('a saved guest backup is never restored as the previous account',async t=>{
    const f=fixture(t,{admin:false,header:guestHeader,guest:{IsGuest:true,ItemId:item,Expires:new Date(Date.now()+3600000).toISOString()}});
    f.w.localStorage.setItem('jellyfin_credentials',JSON.stringify({Servers:[{UserId:'admin'},{UserId:'other-user',Id:'other-server'}]}));
    f.w.localStorage.setItem('_deviceId2','jqol-share-current');f.w.sessionStorage.setItem('jqol-share-backup',JSON.stringify({credentials:JSON.stringify({Servers:[{UserId:'old-guest'}]}),device:'jqol-share-old'}));
    await pause();f.w.document.getElementById('jqol-share-exit').click();await pause();
    assert.deepEqual(JSON.parse(f.w.localStorage.getItem('jellyfin_credentials')).Servers,[{UserId:'other-user',Id:'other-server'}]);assert.equal(f.w.localStorage.getItem('_deviceId2'),null);
});
