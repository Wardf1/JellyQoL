(function () {
    'use strict';
    if (window.JellyQoLShares) return;
    const api = () => window.ApiClient;
    const identity = () => api()?.getCurrentUserId?.() ? api().serverAddress() + ':' + api().getCurrentUserId() : '';
    const polish = () => /^pl/i.test(document.documentElement.lang || navigator.language);
    const words = () => polish() ? {
        share:'Udostępnij czasowo',expires:'Dostęp do',alias:'Własna nazwa w adresie (opcjonalna)',aliasHelp:'Małe litery, cyfry i myślnik. Link zachowuje losowy klucz dostępu.',base:'Adres Jellyfin dla odbiorcy',create:'Utwórz link',close:'Zamknij',copy:'Kopiuj',copied:'Skopiowano',normal:'Pełny link',short:'Krótki link',active:'Aktywne linki',revoke:'Unieważnij',ended:'Zakończony',error:'Nie udało się wykonać operacji. Sprawdź datę i dane formularza.',access:'Odbiorca otworzy wybrany materiał bez rejestracji. Dostęp wygasa w wybranym terminie.',back:'Udostępniony materiał',leave:'Zakończ dostęp gościa',expired:'Link wygasł lub został unieważniony.'
    } : {
        share:'Share temporarily',expires:'Access until',alias:'Custom link name (optional)',aliasHelp:'Lowercase letters, digits and hyphens. The link keeps a random access key.',base:'Jellyfin address for the recipient',create:'Create link',close:'Close',copy:'Copy',copied:'Copied',normal:'Full link',short:'Short link',active:'Active links',revoke:'Revoke',ended:'Ended',error:'Could not complete the operation. Check the date and form values.',access:'The recipient can open the selected media without registration. Access expires at the chosen time.',back:'Shared media',leave:'Leave guest access',expired:'The link has expired or was revoked.'
    };
    const element = (tag, text) => { const node = document.createElement(tag); if (text != null) node.textContent = text; return node; };
    let popup = null, guest = null, checkedIdentity = '', checking = false, opening = 0, guestExit = null, leaving = false;
    async function request(method, path, data) {
        const key = identity(); if (!key) throw Error();
        const value = await api().ajax({type:method,url:api().getUrl('MediaHider/Shares'+path),dataType:path.endsWith('/Revoke')?undefined:'json',...(data===undefined?{}:{contentType:'application/json',data:JSON.stringify(data)})});
        if (key !== identity()) throw Error(); return value;
    }
    const safeBase = value => { try { const u = new URL(value); return ['https:','http:'].includes(u.protocol) && !u.username && !u.password && !u.search && !u.hash ? u.href.replace(/\/$/,'') : ''; } catch (_) { return ''; } };
    function close() { opening++; popup?.host.remove(); popup = null; }
    async function open(itemId) {
        if (!/^[a-f0-9-]{32,36}$/i.test(itemId)) return;
        const attempt = ++opening, route = location.hash, key = identity(), user = await api()?.getCurrentUser?.();
        if (attempt !== opening || route !== location.hash || !key || key !== identity() || !user?.Policy?.IsAdministrator) return;
        close(); const text = words(), host = element('div'); host.id = 'jqol-share-popup'; const root = host.attachShadow({mode:'open'});
        const style = element('style'); style.textContent = `:host{font-family:system-ui;color:#eef3fa}*{box-sizing:border-box}dialog{color:inherit;background:#18202c;border:1px solid #ffffff26;border-radius:18px;padding:24px;width:min(42rem,calc(100vw - 2rem));max-height:85dvh;overflow:auto;box-shadow:0 20px 70px #0008}dialog::backdrop{background:#0009}h2{font-size:23px;margin:0}header{display:flex;align-items:center;justify-content:space-between;gap:12px}p{line-height:1.55;color:#bbc8da}label{display:grid;gap:7px;margin:16px 0;font-size:14px}input{width:100%;padding:11px 12px;border:1px solid #ffffff36;border-radius:8px;background:#0e1520;color:inherit;font:inherit;min-width:0}small{color:#a7b6c8;line-height:1.45}button{border:1px solid #ffffff30;background:#ffffff0b;color:inherit;padding:9px 13px;border-radius:8px;font:inherit;cursor:pointer}button:disabled{opacity:.5}.primary{background:#157bbb;border-color:transparent}.link{display:flex;gap:8px;align-items:center}.link input{font-size:12px}.entry{border-top:1px solid #ffffff20;padding:14px 0}.entry small{display:block;margin:8px 0}.status{min-height:1.5em;color:#d4e5fc}button:focus-visible,input:focus-visible{outline:2px solid #7cc9ff;outline-offset:2px}[hidden]{display:none!important}@media(max-width:480px){dialog{padding:18px}.link{flex-wrap:wrap}.link input{flex:1 0 100%}}`;
        const dialog = element('dialog'); dialog.setAttribute('aria-modal','true'); dialog.setAttribute('aria-labelledby','jqol-share-title');
        const header = element('header'), title = element('h2',text.share); title.id='jqol-share-title'; const dismiss = element('button','×'); dismiss.type='button';dismiss.setAttribute('aria-label',text.close);dismiss.onclick=close;header.append(title,dismiss);
        const form=element('form'),intro=element('p',text.access),status=element('p');status.className='status';status.setAttribute('role','status');
        const field=(label,type,value)=>{const row=element('label',label),input=element('input');input.type=type;input.value=value;row.append(input);form.append(row);return input;};
        const date=new Date(Date.now()+86400000);date.setMinutes(date.getMinutes()-date.getTimezoneOffset());
        const expiry=field(text.expires,'datetime-local',date.toISOString().slice(0,16));expiry.required=true;
        const alias=field(text.alias,'text','');alias.maxLength=48;alias.pattern='[a-z0-9][a-z0-9-]*';alias.autocomplete='off';form.append(element('small',text.aliasHelp));
        const base=field(text.base,'url',api().serverAddress());base.required=true;
        const submit=element('button',text.create);submit.className='primary';submit.type='submit';form.append(submit);
        const results=element('section'),existing=element('section');existing.dataset.shareLinks='';existing.append(element('h3',text.active));
        function urlRow(label,path,parent){const row=element('div'),caption=element('label',label),line=element('div'),input=element('input'),copy=element('button',text.copy);line.className='link';input.readOnly=true;input.value=(safeBase(base.value)||api().serverAddress().replace(/\/$/,''))+path;copy.type='button';copy.onclick=async()=>{try{if(navigator.clipboard?.writeText)await navigator.clipboard.writeText(input.value);else{input.select();document.execCommand('copy');}status.textContent=text.copied;}catch(_){input.select();}};line.append(input,copy);caption.append(line);row.append(caption);parent.append(row);}
        async function reload(){const links=await request('GET','?itemId='+encodeURIComponent(itemId));if(popup?.host!==host)return;existing.replaceChildren(element('h3',text.active));for(const link of (Array.isArray(links)?links:[]).filter(link=>link.Active&&new Date(link.Expires).getTime()>Date.now())){const row=element('div');row.className='entry';row.dataset.expires=link.Expires;row.append(element('strong',link.Name),element('small',new Date(link.Expires).toLocaleString()));if(link.Active){urlRow(text.short,link.ShortPath,row);const revoke=element('button',text.revoke);revoke.type='button';revoke.onclick=async()=>{revoke.disabled=true;try{await request('POST','/'+encodeURIComponent(link.Id)+'/Revoke');await reload();}catch(_){status.textContent=text.error;revoke.disabled=false;}};row.append(revoke);}existing.append(row);}prunePopupLinks();}
        form.onsubmit=async event=>{event.preventDefault();if(!safeBase(base.value)||!expiry.value)return;submit.disabled=true;status.textContent='';try{const result=await request('POST','',{ItemId:itemId,ExpiresAt:new Date(expiry.value).toISOString(),Alias:alias.value});if(popup?.host!==host||key!==identity())return;results.replaceChildren();urlRow(text.normal,result.Path,results);urlRow(text.short,result.ShortPath,results);await reload();}catch(_){status.textContent=text.error;}finally{submit.disabled=false;}};
        dialog.append(header,intro,form,status,results,existing);root.append(style,dialog);document.body.append(host);popup={host,key};
        dialog.addEventListener('cancel',event=>{event.preventDefault();close();});dialog.addEventListener('click',event=>{const r=dialog.getBoundingClientRect();if(event.target===dialog&&(event.clientX<r.left||event.clientX>r.right||event.clientY<r.top||event.clientY>r.bottom))close();});
        if(dialog.showModal)dialog.showModal();else dialog.setAttribute('open','');expiry.focus();reload().catch(()=>{status.textContent=text.error;});
    }
    function prunePopupLinks(){
        const list=popup?.host.shadowRoot?.querySelector('[data-share-links]');if(!list)return;
        for(const row of list.querySelectorAll('.entry'))if(new Date(row.dataset.expires).getTime()<=Date.now())row.remove();
        list.hidden=!list.querySelector('.entry');
    }
    async function renderActive(container, isCurrent = () => true) {
        const key=identity(), user=await api()?.getCurrentUser?.();
        if(!key||key!==identity()||!user?.Policy?.IsAdministrator||!isCurrent())return;
        const text=words(), root=element('section'), controls=element('div'), state=element('p'), list=element('div');
        root.dataset.jqolActiveShares='';controls.className='jqn-actions';state.className='jqn-status';state.setAttribute('role','status');
        const refresh=element('button',polish()?'Odśwież':'Refresh');refresh.type='button';refresh.className='jqn-button';controls.append(refresh);root.append(controls,state,list);container.append(root);
        const current=()=>key===identity()&&root.isConnected&&isCurrent();
        function urlRow(label,path,parent){
            const field=element('label',label),line=element('div'),input=element('input'),copy=element('button',text.copy);
            field.className='jqn-field';line.style.cssText='display:flex;gap:8px';input.readOnly=true;input.style.minWidth='0';input.value=api().serverAddress().replace(/\/$/,'')+path;
            copy.type='button';copy.className='jqn-button';copy.style.flexShrink='0';
            copy.onclick=async()=>{try{if(navigator.clipboard?.writeText)await navigator.clipboard.writeText(input.value);else{input.select();document.execCommand('copy');}if(current())state.textContent=text.copied;}catch(_){input.select();}};
            line.append(input,copy);field.append(line);parent.append(field);
        }
        async function reload(){
            refresh.disabled=true;state.textContent='';
            try{const links=await request('GET','/Active');if(!current())return;list.replaceChildren();
                const active=(Array.isArray(links)?links:[]).filter(link=>link.Active&&new Date(link.Expires).getTime()>Date.now());
                if(!active.length)list.append(element('p',polish()?'Brak aktywnych linków.':'No active links.'));
                for(const link of active){const row=element('article'),body=element('div'),date=element('time');row.className='jqn-card';body.className='jqn-card-body';date.dateTime=link.Expires;date.textContent=text.expires+': '+new Date(link.Expires).toLocaleString();body.append(element('h3',link.Name),date);
                    urlRow(text.normal,link.Path,body);urlRow(text.short,link.ShortPath,body);
                    const revoke=element('button',text.revoke);revoke.type='button';revoke.className='jqn-button';
                    revoke.onclick=async()=>{revoke.disabled=true;try{await request('POST','/'+encodeURIComponent(link.Id)+'/Revoke');if(current())await reload();}catch(_){if(current()){state.textContent=text.error;revoke.disabled=false;}}};
                    body.append(revoke);row.append(body);list.append(row);
                }
            }catch(_){if(current())state.textContent=text.error;}finally{refresh.disabled=false;}
        }
        refresh.onclick=reload;await reload();
    }
    async function leaveGuest(){
        if(!guest||leaving)return;leaving=true;
        const key=identity(),client=api(),base=client.serverAddress(),userId=client.getCurrentUserId();let timeout;
        if(guestExit)guestExit.disabled=true;
        try{await Promise.race([client.ajax({type:'POST',url:client.getUrl('Sessions/Logout')}),new Promise(resolve=>{timeout=setTimeout(resolve,3000);})]);}catch(_){/* Expired sessions must still allow leaving. */}finally{clearTimeout(timeout);}
        if(identity()&&key!==identity()){leaving=false;return;}
        try{
            let backup;try{backup=JSON.parse(sessionStorage.getItem('jqol-share-backup')||'null');}catch(_){}
            const backupIsGuest=typeof backup?.device==='string'&&backup.device.startsWith('jqol-share-');
            if(backup&&!backupIsGuest&&typeof backup.credentials==='string')localStorage.setItem('jellyfin_credentials',backup.credentials);
            else if(backup&&!backupIsGuest&&backup.credentials===null)localStorage.removeItem('jellyfin_credentials');
            else{
                let credentials;try{credentials=JSON.parse(localStorage.getItem('jellyfin_credentials')||'{}');}catch(_){credentials={};}
                credentials.Servers=(Array.isArray(credentials.Servers)?credentials.Servers:[]).filter(server=>String(server.UserId).replace(/-/g,'').toLowerCase()!==String(userId).replace(/-/g,'').toLowerCase());
                localStorage.setItem('jellyfin_credentials',JSON.stringify(credentials));
            }
            if(!backupIsGuest&&typeof backup?.device==='string')localStorage.setItem('_deviceId2',backup.device);
            else if(localStorage.getItem('_deviceId2')?.startsWith('jqol-share-'))localStorage.removeItem('_deviceId2');
            sessionStorage.removeItem('jqol-share-backup');sessionStorage.removeItem('jqol-share-origin');
        }finally{clearGuest();location.replace(base.replace(/\/$/,'')+'/web/index.html');}
    }
    function mountGuestExit(){
        const visible=node=>node.isConnected&&node.getClientRects().length>0&&getComputedStyle(node).visibility!=='hidden'&&getComputedStyle(node).display!=='none';
        const find=selector=>Array.from(document.querySelectorAll(selector)).find(visible);
        const host=find('.je-header-actions-host')||find('.MuiToolbar-root [aria-controls="app-remote-play-menu"]')?.parentElement||find('.MuiToolbar-root [aria-controls="app-sync-play-menu"]')?.parentElement||find('.headerRight')||find('.MuiToolbar-root');
        if(!host){guestExit?.remove();return;}
        if(!guestExit){guestExit=element('button');guestExit.id='jqol-share-exit';guestExit.type='button';guestExit.className='headerButton headerButtonRight';const icon=element('span','logout');icon.className='material-icons';icon.setAttribute('aria-hidden','true');icon.style.cssText='font-size:24px;width:24px;height:24px;line-height:24px';guestExit.append(icon);guestExit.onclick=leaveGuest;}
        const label=words().leave;guestExit.title=label;guestExit.setAttribute('aria-label',label);
        if(guestExit.parentElement!==host)host.append(guestExit);
    }
    function clearGuest(){guest=null;guestExit?.remove();guestExit=null;document.documentElement.classList.remove('jqol-share-guest');}
    function updateGuest(){
        if(!guest||leaving)return;document.documentElement.classList.add('jqol-share-guest');mountGuestExit();
        const expired=new Date(guest.Expires).getTime()<=Date.now();
        if(expired){document.querySelectorAll('video,audio').forEach(player=>player.pause());return;}
        const route=location.hash.replace(/^#!?\/?/,'').split('?')[0];if(!['details','video','audio','videoplayer','nowplaying'].includes(route))location.hash='/details?id='+encodeURIComponent(guest.ItemId);
    }
    async function check(){
        if(leaving)return;
        const key=identity();if(popup&&popup.key!==key)close();if(key!==checkedIdentity){clearGuest();checkedIdentity='';}
        if(!key||checking)return;checking=true;
        try{const user=await api().getCurrentUser();if(key!==identity())return;if(user.Policy?.IsAdministrator){checkedIdentity=key;return;}const value=await request('GET','/Guest');if(key!==identity())return;checkedIdentity=key;if(value.IsGuest){guest=value;updateGuest();}else clearGuest();}catch(_){if(guest){guest.Expires=new Date(0).toISOString();updateGuest();}}finally{checking=false;}
    }
    const style=element('style');style.textContent='.jqol-share-guest #jqn-bell,.jqol-share-guest [data-jqn-user-menu],.jqol-share-guest .jqol-service-link,.jqol-share-guest .MuiToolbar-root [aria-controls="app-user-menu"],.jqol-share-guest .MuiToolbar-root [aria-controls="app-sync-play-menu"]{display:none!important}#jqol-share-exit{box-sizing:border-box;display:inline-flex;align-items:center;justify-content:center;align-self:center;flex:0 0 44px;width:44px;height:44px;min-width:44px;max-height:44px;margin:0;padding:10px;border:0;border-radius:50%;background:transparent;color:inherit;cursor:pointer;line-height:1}#jqol-share-exit:hover{background:#ffffff18}#jqol-share-exit:focus-visible{outline:2px solid #75cffa;outline-offset:2px}';document.head.append(style);
    window.addEventListener('hashchange',()=>{close();updateGuest();check();});window.addEventListener('pageshow',check);
    setInterval(()=>{if(popup&&popup.key!==identity())close();if(checkedIdentity!==identity())check();updateGuest();prunePopupLinks();},1000);
    setInterval(()=>{if(guest&&!document.hidden)check();},15000);
    window.JellyQoLShares={open,renderActive};check();
})();
