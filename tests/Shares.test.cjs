const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { JSDOM } = require('jsdom');
const code = fs.readFileSync(path.join(__dirname, '../src/ShareClient.js'), 'utf8');
const item = '11111111111111111111111111111111';
const pause = () => new Promise(resolve => setTimeout(resolve, 30));
function fixture(t, options = {}) {
    const dom = new JSDOM('<!doctype html><html lang="'+(options.lang || 'en')+'"><head></head><body></body></html>', { url: 'https://jellyfin.test/base/web/index.html#/details?id='+item, runScripts: 'outside-only' });
    t.after(() => dom.window.close());
    const w=dom.window, calls=[], identity={ id:'admin', admin:options.admin!==false };
    const link={Id:item,Name:'<script>unsafe</script>',Expires:new Date(Date.now()+3600000).toISOString(),Active:true,Path:'/MediaHider/Shares/Open/random-key',ShortPath:'/q/custom/random-key'};
    w.ApiClient={getCurrentUserId:()=>identity.id,serverAddress:()=> 'https://jellyfin.test/base',getCurrentUser:options.getUser || (async()=>({Policy:{IsAdministrator:identity.admin}})),getUrl:p=>'/base/'+p,ajax:async req=>{calls.push(req);if(req.url.endsWith('/Guest'))return {IsGuest:false};if(req.type==='GET')return [link];return link;}};
    w.eval(code);
    return {w,calls,identity,root:()=>w.document.querySelector('#jqol-share-popup')?.shadowRoot};
}
for(const lang of ['en','pl']) test(lang+': popup creates full and short links, renders names as text and revokes',async t=>{
    const f=fixture(t,{lang});await f.w.JellyQoLShares.open(item);await pause();const r=f.root();
    assert.equal(r.querySelector('h2').textContent,lang==='pl'?'Udostępnij czasowo':'Share temporarily');
    assert.equal(r.querySelector('strong').textContent,'<script>unsafe</script>');assert.equal(r.querySelector('script'),null);
    r.querySelector('input[type=text]').value='my-series';r.querySelector('form').dispatchEvent(new f.w.Event('submit',{cancelable:true}));await pause();
    const create=f.calls.find(c=>c.type==='POST');assert.equal(JSON.parse(create.data).Alias,'my-series');
    assert.ok([...r.querySelectorAll('input[readonly]')].some(n=>n.value==='https://jellyfin.test/base/q/custom/random-key'));
    [...r.querySelectorAll('.entry button')].find(n=>n.textContent===(lang==='pl'?'Unieważnij':'Revoke')).click();await pause();assert.ok(f.calls.some(c=>c.url.endsWith('/Revoke')));
    r.querySelector('dialog').dispatchEvent(new f.w.Event('cancel',{cancelable:true}));assert.equal(f.root(),undefined);
});
test('ordinary accounts cannot open admin controls',async t=>{const f=fixture(t,{admin:false});await f.w.JellyQoLShares.open(item);assert.equal(f.root(),undefined);assert.equal(f.calls.some(c=>c.url.includes('?itemId')),false);});
test('account switch while administrator lookup is pending cannot show controls',async t=>{let resolve;const f=fixture(t,{getUser:()=>new Promise(r=>resolve=r)});const opening=f.w.JellyQoLShares.open(item);f.identity.id='viewer';resolve({Policy:{IsAdministrator:true}});await opening;assert.equal(f.root(),undefined);});
test('navigation while administrator lookup is pending cannot reopen a stale popup',async t=>{let resolve;const f=fixture(t,{getUser:()=>new Promise(r=>resolve=r)});const opening=f.w.JellyQoLShares.open(item);f.w.location.hash='/home';resolve({Policy:{IsAdministrator:true}});await opening;assert.equal(f.root(),undefined);});
test('invalid recipient addresses never create links and navigation closes popup',async t=>{const f=fixture(t);await f.w.JellyQoLShares.open(item);const r=f.root();r.querySelector('input[type=url]').value='https://user:secret@example.test';r.querySelector('form').dispatchEvent(new f.w.Event('submit',{cancelable:true}));await pause();assert.equal(f.calls.some(c=>c.type==='POST'),false);f.w.dispatchEvent(new f.w.Event('hashchange'));assert.equal(f.root(),undefined);});
