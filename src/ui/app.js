
"use strict";
const $=s=>document.querySelector(s),$$=s=>[...document.querySelectorAll(s)],esc=v=>String(v??'').replace(/[<>"'&]/g,c=>({'<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;','&':'&amp;'}[c])),clone=x=>JSON.parse(JSON.stringify(x));
const icons={
 receiver:'M3 9h11a2 2 0 0 1 2 2v3a2 2 0 0 1-2 2H3zm0 0V7h11v2M6 12.5h2m10-6a6 6 0 0 1 2 8M16 9a3 3 0 0 1 1 2',motion:'M3 5h12l6 7-6 7H3l6-7zM10 5l6 7-6 7',
 pulse:'M7 3h7m-3.5 0v3M5.2 7.7l-1.6-2M3 16a8.3 8.3 0 1 1 4.1 4.5M2 14h5l2-4 3 8 2-4h3',sound:'M3 9h4l5-4v14l-5-4H3z M16 9a4 4 0 0 1 0 6M19 5a9.5 9.5 0 0 1 0 14',
 macros:'M3 4h6v6H3z M15 14h6v6h-6z M9 7h6a3 3 0 0 1 0 6H9a2 2 0 0 0 0 4h6', record:'M12 2a10 10 0 1 1-.01 0M12 7a5 5 0 1 1-.01 0', undo:'M9 5 3 11l6 6M3 11h11a6 6 0 0 1 6 6v2', redo:'m15 5 6 6-6 6M21 11H10a6 6 0 0 0-6 6v2', trash:'M3 6h18M6 6l1 15h10l1-15M9 6V3h6v3m-5 5v6m4-6v6', arrowUp:'m6 11 6-6 6 6m-6-6v14', arrowDown:'m6 13 6 6 6-6m-6 6V5',copy:'M4 4h11v4H8v8H4z M8 8h12v13H8z',kbd:'M2 5h20v14H2zM5 9h1m3 0h1m3 0h1m3 0h1M5 12h1m3 0h1m3 0h1m3 0h1M8 15h8',
 home:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
 sensor:'M12 2v5m0 10v5M2 12h5m10 0h5 M12 4a8 8 0 1 1-0.01 0M12 11a1 1 0 1 1-.01 0',
 buttons:'M5 10V9a7 7 0 1 1 14 0v6a7 7 0 1 1-14 0ZM12 2v9m-7 0h14',
 profiles:'m12 2 10 5-10 5L2 7z M2 12l10 5 10-5 M2 17l10 5 10-5',
 diag:'M2 12h5l3-9 4 18 3-9h5', battery:'M3 6h15q1 0 1 1v10q0 1-1 1H3q-1 0-1-1V7q0-1 1-1ZM22 10v4M6 10v4m4-4v4m4-4v4',
 settings:'m9 3 .6-1h4.8l.6 2 2 1.15 2.2-.35 2.4 4.1-1.6 1.6v3l1.6 1.6-2.4 4.1-2.2-.35-2 1.15-.6 2H9.6L9 20l-2-1.15-2.3.15-2.4-4.1L4 13.5v-3L2.4 8.9l2.4-4.1 2.3.15L9 4z M12 8.4a3.6 3.6 0 1 1-.01 0',
 up:'M6 18 18 6M6 6h12v12',next:'M4 12h16m-6-6 6 6-6 6',chev:'m9 6 6 6-6 6',
 wifi:'M2 8q10-9 20 0M5 12q7-6 14 0m-11 4q4-3 8 0m-4 3v.5',
 usb:'M12 22V2L9 5m3-3 3 3M5 9v5l7 4m7-11v4l-7 4M4 8h2v2H4zm14-2h2v2h-2Z',
 refresh:'M20 5v6h-6 M4 19v-6h6M20 11a8 8 0 0 0-14-4M4 13a8 8 0 0 0 14 4',
 close:'m6 6 12 12M6 18 18 6',max:'M5 5h14v14H5Z',min:'M5 12h14',check:'m4 12 5 5L20 6',
 alert:'M12 3 2 20h20ZM12 9v4m0 3v.1',info:'M12 3a9 9 0 1 1-.01 0 M12 11v5m0-9v.5',
 overlay:'M3 4h18v13H3zM8 21h8m-4-4v4M13 8h5v5h-5z',bolt:'M14 2 4 14h7l-1 8 10-12h-7z',
 plus:'M5 12h14M12 5v14',play:'M6 4v16l13-8Z',stop:'M5 5h14v14H5Z',
 lock:'M5 10h14v11H5z M8 10V7a4 4 0 1 1 8 0v3M12 14v3',
 export:'M12 3v12m-5-5 5 5 5-5M4 15v5h16v-5',import:'M12 15V3m-5 5 5-5 5 5M4 15v5h16v-5',
 clock:'M12 3a9 9 0 1 1-.01 0M12 7v5l3 2',chip:'M5 5h14v14H5zM9 9h6v6H9zM8 2v3m8-3v3m-8 14v3m8-3v3M2 8h3m-3 8h3m14-8h3m-3 8h3',
 edit:'M4 16 17 3l4 4L8 20l-5 1ZM14 6l4 4',leaf:'M21 3C10 3 2 6 4 15c2 6 11 6 14 0 2-4 3-12 3-12ZM3 22 15 10'
};
const I=(k,n=19,cls='')=>`<svg class="${cls}" width="${n}" height="${n}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${icons[k]||icons.info}"/></svg>`;
const off=b=>b?' disabled':'',on=b=>b?' on':'',check=b=>b?' active':'', fmt=v=>v==null?'—':String(v).replace('.',',');
const native=window.chrome?.webview, post=(op,data=null)=>native?native.postMessage({op,data}):toast("Откройте приложение R5 Ultra Pro.exe",true);
const pages={home:"Обзор",sensor:"Сенсор",buttons:"Кнопки",receiver:"Приёмник",macros:"Макросы",profiles:"Профили",storage:"Память",calibrate:"Калибровка",lab:"Лаборатория",pulse:"Тест повторов",diag:"Диагностика",battery:"Аккумулятор",settings:"Параметры"};
let page="home",busy=false,driver=false,dev={},prefs={names:['Основной','Игры','Работа'],apps:[[],[],[]],auto:false,eco:false,alerts:true,lowBlink:true,lowBlinkAt:5,fadeHs:false,closeTray:false,overlay:false,corner:'tr',fallback:1};
let historyData={points:[]},drawer={},slot=null,editButton='back',stagePos=0,pickedProfile=0,afterEco=null,test={},graph=[],lastSeen=0,confirmFn=null,timer;
const connected=()=>!!dev.connected&&[1,2,3].includes(dev.profile),num=()=>dev.profile||1,activeName=()=>connected()?esc(prefs.names[num()-1]):'Нет связи',rateList=()=>dev.wired?[125,250,500,1000]:[125,250,500,1000,2000,4000,8000],disabled=()=>busy||!connected()||driver,rawDpi=()=>dev.dpi?.[dev.stage-1],charge=()=>dev.charging?'Зарядка':dev.wired?'USB':dev.battery!=null?'От батареи':'Нет данных';
const goBtn=(k,text,icon='next',c='link')=>`<button class="${c}" data-page="${k}">${text} ${I(icon,16)}</button>`;
const btn=(a,t,ic='',cl='',dis=false)=>`<button data-a="${a}" class="${cl}"${off(dis)}>${ic?I(ic,17):''}${t}</button>`;
const tool=(a,t,ic=a)=>`<button class="tool" data-a="${a}" title="${t}" aria-label="${t}">${I(ic,17)}</button>`;
const sw=(a,v,title,dis=false)=>`<button class="switch${on(v)}" role="switch" aria-checked="${!!v}" aria-label="${esc(title)}" data-a="${a}"${off(dis)}></button>`;
const setting=(t,d,x)=>`<div class="rowSetting"><div class="grow"><h3>${t}</h3>${d?`<p>${d}</p>`:''}</div>${x}</div>`;
const select=(key,opts,value,dis=false)=>`<select aria-label="${esc(key)}" data-select="${key}"${off(dis)}>${value==null?'<option selected disabled>—</option>':''}${Object.entries(opts).map(([v,s])=>`<option value="${esc(v)}"${String(value)==v?" selected":""}>${esc(s)}</option>`).join('')}</select>`;
const nav=k=>`<button class="nav${on(page===k)}" data-page="${k}" ${page===k?'aria-current="page"':''} aria-label="${pages[k]}" title="${pages[k]}">${I(k,20)}<span>${pages[k]}</span></button>`;
const heading=(ic,s)=>`<h2>${I(ic,20)}${s}</h2>`;
const banner=(text,warn=false,more='')=>`<div class="row bar${warn?' amber':''}">${I(warn?'alert':'info',18)}<div class="grow">${text}</div>${more}</div>`;
function toast(s,bad=false){
 clearTimeout(timer);$('#toast').innerHTML=I(bad?'alert':'check',19,bad?'amber':'lime')+`<span>${esc(s)}</span>`;$('#toast').className="shown";timer=setTimeout(()=>$('#toast').className='',bad?7200:3200);
}
function ask(t,body,label,fn){
 confirmFn=fn;$('#modal').innerHTML=`<div class="dialogShade"><div role="dialog" aria-modal="true" aria-label="${esc(t)}" class="dialog panel stack"><h2>${esc(t)}</h2>${body}<div class="row buttons">${btn('cancel','Отмена','','quiet')}${btn('confirm',label,'','primary')}</div></div></div>`;
 $('#modal [data-a=cancel]').focus({preventScroll:true});window.proMotion?.dialog();
}
function cancel(){storeCancel();confirmFn=null;$('#modal').innerHTML='';if(page==='receiver')render()}
function save(){post('prefs',prefs)}
function chromeUI(){
 updateCharge51();
 if($('#pageTitle').textContent!==pages[page])$('#pageTitle').textContent=pages[page];
 document.documentElement.dataset.working=busy||'';
 $('#status').innerHTML=`<i class="dot ${connected()?'live':''}"></i>${connected()?'Подключено':busy?'Проверка…':'Нет связи'}`;
 if(!$('#navigation .nav')||$('#navigation .nav.on')?.dataset.page!==(page==='settings'?undefined:page))$('#navigation').innerHTML=`<div class="group">УСТРОЙСТВО</div>${['home','sensor','buttons','receiver','macros','profiles','storage'].map(nav).join('')}<div class="group second">ИНСТРУМЕНТЫ</div>${nav('calibrate')}${nav('lab')}${nav('pulse')}${nav('diag')}${nav('battery')}`;
 $('#asideFoot').innerHTML=`<div class="foot-info"><img src="mouse.png" draggable="false"><i class="chargeDot51" aria-hidden="true"></i><div><b>R5 ULTRA</b><small>${connected()?(dev.wired?'USB':'2,4 ГГц')+'　·　'+`<span id="footCharge54">${fmt(liveCharge51())}${liveCharge51()!=null?'%':''}</span>`:'Не подключена'}</small></div></div>${nav('settings')}<div class="foot-version">ULTRA PRO　 /　 5.7.3</div>`;
 $('#windowTools').innerHTML=`<button class="tool" data-a="refresh" title="Считать настройки мыши" aria-label="Обновить"${off(busy||test.active||lamp55.running||hs573)}>${I('refresh',17,busy?'spin':'')}</button><span class="sep"></span>${tool('min','Свернуть')}${tool('max','Развернуть')}${tool('close','Закрыть')}`;
}
function render(reset=false){
 const preserveSlider=page==='battery'&&!reset&&document.activeElement?.matches('#chargeDemo51,.paletteEditor53 :focus[id]')?document.activeElement.id:'';
 notifyEdit();
 const sc=reset?0:$('#main').scrollTop;chromeUI();
 $('#main').innerHTML=`<div class="stack ${page}">${ledNotice571()}${({home,sensor,buttons,receiver:()=>receiverPage(),macros,profiles,storage,battery,calibrate:calibratePage,lab:labPage,pulse:()=>pulsePage(),diag,settings})[page]()}</div>`;
 $('#main').scrollTop=sc;
 if(preserveSlider)document.getElementById(preserveSlider)?.focus({preventScroll:true});
 if(edits()&&prefs.auto&&$('#saveBar p'))$('#saveBar p').textContent+=' · Автопереключение на паузе';
 if(page==='diag')paintTest();
 if(page==='macros')afterMacroRender();
 if(page==='buttons')sideStatus();
 window.proMotion?.render(page);
 renderGlow51();
}
function navigate(k){
 if(hs573)return;
 if(!['home','battery','settings','profiles'].includes(k)&&lamp55.pending){navigate('battery');return toast('Верните исходные цвета DPI перед настройкой мыши.',true)}
 if(page==='receiver'&&k!==page&&rxWaiting)return toast('Дождитесь сверки индикатора.',true);
 if(page==='receiver'&&k!==page&&rxLights)return ask('Выйти без сохранения индикатора?','<p>Настройки индикатора останутся прежними.</p>','Выйти без сохранения',()=>{rxLights=null;navigate(k)});
 if(!pages[k]||recSession||storeProgress)return;
 if(sideTask==='sideSave')return toast('Дождитесь проверки скорости.');
 if(sideDirty()&&k!==page)return ask('Выйти без сохранения скорости?','<p>На мыши останутся прежние значения.</p>','Выйти без сохранения',()=>{clearSides();navigate(k)});
 if(k==='buttons'&&page!==k&&!sideTask)clearSides();
 if(macroTask&&k!==page)return toast('Дождитесь ответа мыши.');
 const enteringReceiver=page!=='receiver'&&k==='receiver';
 if(page==='receiver'&&k!=='receiver')receiverLeave();
 if(page==='diag'&&k!=='diag'&&test.active)post('stop');
 if(page==='calibrate'&&k!==page)calibrateLeave();
 if(page==='pulse'&&k!=='pulse')pulseLeave();
 if(page==='lab'&&k!==page&&test.active)post('stop');
 if(page==='battery'&&k!==page)stopPreview51(true);
 if(page==='macros'&&k!==page)mcSpeedView=false;
 if(k!==page){trackingDue=k==='sensor';if(trackingDue)trackingValue=null}
 page=k;render(true);if(k==='sensor')checkTracking();if(enteringReceiver)receiverEnter();if(k==='battery')post('history');
 if(k==='macros')requestBank();if(k==='storage'&&connected()&&!busy&&!storageData&&!ledOwnsDevice571())post('storeList');
}
function metric(target,label,icon,v,unit,foot,scale){
 const progress=Math.min(100,Math.max(0,Number(scale)||0));
 return `<button class="metric" data-page="${target}"${target==='battery'?' style="--dial:var(--beam57,var(--charge51))"':''}><div class="metricRing" aria-hidden="true">
 <svg viewBox="0 0 64 64" class="gauge"><circle cx="32" cy="32" r="28"/><circle class="gaugeFill" pathLength="100" cx="32" cy="32" r="28" stroke-dasharray="${progress*.8} 100" style="--sweep:${progress*.8}"/></svg>
 ${I(icon,24)}</div><div class="metricInfo"><span class="label">${label}</span><div class="value">${fmt(v)}<span class="unit">${unit}</span></div><small>${foot}</small></div>${I('up',17,'arrow')}</button>`;
}
function profilesQuick(){
 return prefs.names.map((n,i)=>`<button data-a="profile:${i+1}" class="profile${on(num()===i+1&&connected())}"><span class="idx">0${i+1}</span><div class="grow"><div class="truncate">${esc(n)}</div><small class="truncate">${connected()&&num()===i+1?'Активный профиль':prefs.apps[i].length?'Привязано EXE · '+prefs.apps[i].length:'Профиль '+(i+1)}</small></div>${num()===i+1&&connected()?I('check',18,'check'):I('chev',16,'arrow')}</button>`).join('');
}
function home(){
 const d=dev,h=rateList(),levels=d.dpi||[],can=connected();
 const tail=!can?`<div class="statusline row">${I('info',16)}${esc(dev.error||(busy?'Ищем R5 Ultra…':'Подключите мышь по USB или через приёмник.'))}${btn('refresh','Проверить','','link',busy)}</div>`:driver?`<div class="statusline row">${I('info',16)}Запущен DriverCore. Для записи настроек закройте его в трее.${btn('refresh','Проверить','','link',busy)}</div>`:`<div class="statusline row">${I('clock',15,'muted')}Данные мыши · ${new Date(lastSeen).toLocaleTimeString('ru-RU')}${goBtn('storage','Память устройства')}</div>`;
 const dataLink=can?(d.wired?'USB-C':'2,4 ГГц'):'USB / 2,4 ГГц';
 return `<section class="hero">
 <div class="art"><div class="strike50" aria-hidden="true">
 <svg viewBox="0 0 520 340" preserveAspectRatio="xMidYMid slice">
  <defs><linearGradient id="tint50" x1="0%" y1="95%" x2="95%" y2="0%"><stop stop-color="var(--charge51)"/><stop offset=".5" stop-color="var(--beam57)"/><stop offset="1" stop-color="var(--bright57)"/></linearGradient></defs>
  <g fill="url(#tint50)"><path d="M66 340 297 0h152L218 340z"/><path d="M32 340 263 0h12L44 340z"/></g>
  <path d="M268 340 499 0" stroke="var(--ink54)" stroke-opacity=".46" stroke-width="1"/><path d="M237 340 468 0" stroke="var(--beam57)" stroke-opacity=".8" stroke-width="2"/>
 </svg></div>
 <div class="productHalo" aria-hidden="true"></div>
 <div class="set51" aria-hidden="true"><div class="floatMouse51">${mouse51('mouseart',liveCharge51()!=null)}</div>
 <div class="dockStation51 ${can&&!d.wired?'':'passive'}">${dongle51('home',can&&!d.wired,d.receiverLed===true)}<small>8K &nbsp;/&nbsp; RX</small></div></div></div>
 <div class="heroText"><div class="eyebrow">ATTACK SHARK<span class="heroBattery54">${I('battery',16)}${liveCharge51()==null?'—':liveCharge51()+'%'}</span></div><h2>R5 ULTRA <span class="pro">PRO 5.7.3</span></h2>
 <div class="row heroSpecs"><span class="row">${I('chip',17)}PAW3950MAX</span><span class="row">${I(can&&!d.wired?'wifi':'usb',17)}${dataLink}</span>${can&&fnReady()?'<span class="row">'+I('profiles',17)+'2 слоя</span>':''}</div>
 <div class="row heroButtons">${goBtn('sensor','Настроить сенсор','up','primary')}${btn('openButtons','Кнопки','buttons','outline')}${goBtn('receiver','Приёмник','receiver','link')}</div></div></section>
 <div class="thirds">${metric('sensor','Чувствительность','sensor',rawDpi(),'DPI',d.stage?`Уровень ${d.stage} из ${levels.length}`:'Нет данных',100*d.stage/levels.length)}
 ${metric('diag','Частота опроса','diag',d.hz,'Гц',d.hz?fmt(1000/d.hz)+' мс':'Нет данных',100*d.hz/h.at(-1))}
 ${metric('battery','Аккумулятор','battery',liveCharge51(),liveCharge51()==null?'':'%',powerLabel54(),liveCharge51())}</div>
 <div class="quick"><div class="between"><h2>Профили мыши</h2>${goBtn('profiles','Управление')}</div><div class="thirds">${profilesQuick()}</div></div>${tail}`;
}
function settings(){
 return `<div class="cols"><section class="panel">${heading('overlay','Игровой оверлей')}
 ${setting('Поверх окон','Показывать DPI, частоту, профиль и заряд.',sw('pref:overlay',prefs.overlay,'Оверлей'))}
 ${setting('Положение','',select('corner',{tl:'Слева вверху',tr:'Справа вверху',bl:'Слева внизу',br:'Справа внизу'},prefs.corner))}
 <div class="line"></div><p>Работает в оконном режиме и в окне без рамки. Оверлей пропускает нажатия и не вмешивается в работу игры.</p>
 </section><section class="panel">${heading('settings','Приложение')}
 ${window.proMotion?.setting()||''}
 ${setting('Сворачивать в трей','Кнопка закрытия скроет окно. Для выхода используйте меню в трее.',sw('pref:closeTray',prefs.closeTray,'Сворачивать в трей'))}
 ${setting('Низкий заряд','Уведомления при 20% и 10%.',sw('pref:alerts',prefs.alerts,'Уведомления'))}
 ${setting('Завершить работу','Автопрофили и оверлей остановятся.',btn('quit','Выход','','outline'))}</section></div>
 <section class="panel">${heading('info','Об устройстве')}
 ${setting('ATTACK SHARK R5 ULTRA PRO','Версия 5.7.3 для Windows x64. Независимое приложение без обновления прошивки.','')}
 ${setting('Подключение',connected()?(dev.wired?'USB-C · 373E:0046':'Приёмник 2,4 ГГц · 373E:0047'):esc(dev.error||'Подключите мышь.'),btn('refresh','Обновить','refresh','outline',busy))}
 ${setting('Прошивка мыши',esc(dev.mouseFw||'Нет данных'),goBtn('lab','Лаборатория'))}
 ${setting('Прошивка приёмника',esc(dev.receiverFw||(dev.wired?'Подключитесь через приёмник.':'Нет данных')),goBtn('receiver','Приёмник'))}
 ${setting('Хранение данных','Имена профилей, правила EXE и история остаются на ПК. Назначенные макросы и настройки сенсора хранятся на устройстве.',goBtn('profiles','Профили'))}</section>`;
}
