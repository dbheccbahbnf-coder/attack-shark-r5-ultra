"use strict";
// The receiver has two version targets; neither one is the mouse.
let rx=null,rxAt=0,rxWaiting=false,rxPending=false,rxScanQueued=false,rxNet=false,rxOnline=null,rxFile=null,rxAlert='',rxTab='status';
let rxLights=null;
const rxRef='00.00.12.00';
const rxAvailable=()=>!!rx?.ok&&!rx.wired&&connected()&&!dev.wired&&rx?.leds?.length===3&&rx.leds.every(i=>typeof i==='boolean')&&(typeof dev.receiverLed!=='boolean'||rx.leds[num()-1]===dev.receiverLed);
const rxBlocked=()=>busy||driver||rxScanQueued||rxPending||edits()||macroDirty()||macroTask||sideTask||sideDirty()||recSession||confirmFn||test.active||storeProgress;
function receiverEnter(){
  rxScanQueued=!ledOwnsDevice571();rxLights=null;receiverBusy();
}
function receiverLeave(){rxScanQueued=false;rxLights=null}
function receiverBusy(){
 if(page!=='receiver')return;
 if(!ledOwnsDevice571()&&!busy&&!rxWaiting&&rxScanQueued&&!rxPending&&!driver&&!confirmFn&&!test.active&&!macroTask&&!sideTask&&!storeProgress){
    rxScanQueued=false;rxPending=true;
    post('receiverRead');
 }
 if(!confirmFn)render();
}
function receiverData(data){
 rxPending=false;rx=data||{};rxAt=Date.now();rxLights=null;
 if(page==='receiver'&&!confirmFn)render();
}
function receiverDevice(old,write){
 if(page!=='receiver')return;
 if(write||old.wired!==dev.wired||old.profile!==dev.profile||old.connected!==dev.connected||
    (rx?.ok&&rx.leds?.[num()-1]!==dev.receiverLed&&typeof dev.receiverLed==='boolean')){
   if(rxLights&&!rxWaiting)toast('Данные устройства изменились. Правки индикатора сброшены.',true);
   rxLights=null;rxScanQueued=true;
 }
}
function receiverFiles(d){
 if(d.kind==='online'||d.kind==='networkError'){
   rxNet=false;rxOnline=d.kind==='online'?d:null;rxAlert=d.error||'';
 }else rxFile=d;
 if(page==='receiver'&&!confirmFn)render();
}
function receiverPlan(d){
 rxWaiting=false;
 if(page==='receiver')render();
 if(d.kind==='preview'){
   if(page!=='receiver'||!rxAvailable()||!d.id){post('storeCancel');return}
   storePreview=d.id;
   const legal=d.changes?.length===3&&d.changes.every(r=>r.every(k=>k==='receiverLed'));
   if(!legal||!Array.isArray(d.added)||d.added.length){storeCancel();return toast('План затрагивает другие параметры. Запись отменена.',true)}
   ask('Изменить индикатор приёмника?',`<p>PRO временно переключит профили и вернёт активный №${d.active}. Кнопки и макросы сохранятся.</p>${storeChanges(d)}<p>Перед записью будет создана контрольная копия. Не выключайте мышь до завершения сверки.</p>`,'Подтвердить',()=>{
     if(!rxAvailable()||rxBlocked()||num()!==d.active){post('storeCancel');return toast('Состояние изменилось. Обновите показания.',true)}
     rxWaiting=true;post('storeApply',d.id);render();
   });
 }else{
   rxLights=null;storageData=null;rxScanQueued=true;
   toast(d.kind==='equal'?'Индикатор уже настроен.':'Настройки индикатора подтверждены.');
   receiverBusy();
 }
}
function receiverAction(a){
 if(['rx-scan','rx-report','rx-catalog','rx-hex','rx-apply'].includes(a)&&!deviceAccess571())return;
 if(a==='rx-stability'){if(!busy&&!rxPending&&!confirmFn&&!rxWaiting)calOpenStability();return}
 if(a==='rx-scan'){
   if(rxPending||busy||driver||confirmFn||rxWaiting||rxLights||rxScanQueued)return;
   rxScanQueued=true;post('refresh');render();return
 }
 if(a==='rx-report'){if(rxAt&&rx?.leds&&!busy&&!rxPending&&!rxScanQueued)post('receiverReport');return}
 if(a==='rx-catalog'){
   if(rxNet||busy||rxPending)return;
   rxNet=true;rxAlert='';post('receiverCatalog');render();return
 }
 if(a==='rx-hex'){if(!busy&&!rxNet&&!rxPending)post('checkFirmwareFiles');return}
 if(a==='rx-more'||a==='rx-status'){rxTab=a==='rx-more'?'more':'status';render();return}
 if(!rxAvailable()||rxBlocked()||rxWaiting)return;
 if(a==='rx-apply'){
    if(!rxLights||same(rxLights,rx.leds))return;
    rxWaiting=true;post('storeLights',{guard:num(),was:rx.leds.slice(),next:rxLights.slice()});render();return
 }
 if(a==='rx-reset')rxLights=null;
 if(a==='rx-night'||a==='rx-day')rxLights=Array(3).fill(a==='rx-day');
 if(/^rx-led:[0-2]$/.test(a)){
   const i=+a.split(':')[1];rxLights=(rxLights||rx.leds).slice();rxLights[i]=!rxLights[i];
 }
 if(rxLights&&same(rxLights,rx.leds))rxLights=null;
 render();
}
function rxFirmware(){
 const vs=rxOnline?.versions||Array(3).fill(rxRef);
 const rows=['Приёмник · AT405','Приёмник · 820','Мышь · 840'].map((title,i)=>{
    const actual=rx?.['v'+i],v=vs[i],match=actual===v;
    return `<div class="rxFwLine"><b>${title}</b><span>${esc(actual||'—')}</span><span>${esc(v)}</span><small class="${match?'lime':actual?'amber':''}">${actual?match?'Совпадает':'Отличается':'Нет данных'}</small></div>`
 }).join('');
 const lock=busy||rxPending||rxNet;
 return `<section class="panel rxFirmware">
 <div class="between wrap">${heading('info','Прошивки')}<span class="small">${rxOnline?'Сайт · '+esc(rxOnline.at):'Встроенный каталог · 27.06.2025'}</span></div>
 <div class="rxFwLine rxFwHead"><span>Компонент</span><span>Установлено</span><span>Каталог</span><span>Сверка</span></div>${rows}
 <div class="row wrap rxActions">${btn('rx-catalog',rxNet?'Проверяем…':'Сверить с сайтом','refresh','outline',lock)}${btn('rx-hex','Проверить HEX','import','quiet',lock)}
 ${btn(rxTab==='more'?'rx-status':'rx-more',rxTab==='more'?'Свернуть':'Подробнее','','link')}</div>
 ${rxAlert?`<p class="amber">${esc(rxAlert)}</p>`:''}
 ${rxFile?`<div class="rxFile"><b>${esc(rxFile.name||'Файл')}</b> · ${rxFile.slot>=0?'Совпадает с образцом '+esc(rxFile.part)+' · '+esc(rxFile.version):esc(rxFile.error||'Нет совпадения с тремя эталонами PRO 5.7.2.')}${rxFile.hash?`<code>SHA-256 &nbsp; ${esc(rxFile.hash)}</code>`:''}</div>`:''}
 <p>Проверка сайта запрашивает только список версий ATTACK SHARK. Файлы проверяются локально. Записи прошивки нет.</p>
 ${rxTab==='more'?`<div class="rxFile"><b>Как читать результат</b><p>Два контроллера приёмника и мышь проверяются раздельно. При расхождении версий сверьтесь с производителем. Не меняйте образы местами.</p><p>SHA-256 проверяет точное совпадение файла с образцом от 27.06.2025. Для самой мыши сравниваются только номера версий. Копия .r5backup содержит настройки и макросы.</p></div>`:''}
 </section>`
}
function rxLightsView(){
 const can=rxAvailable(),disabled=!can||rxBlocked()||rxWaiting;
 return `<section class="panel rxLights"><div class="between wrap">${heading('bolt','Индикатор')}${I('receiver',19,'ice')}</div>
 <p>Включение LED по профилям. Цвет на корпусе задаёт прошивка.</p>
 ${[0,1,2].map(i=>{
   let x=(rxLights||rx?.leds)?.[i],raw=rx?.leds?.[i];
   return `<div class="rxLed"><span>0${i+1}</span><b>${esc(prefs.names[i])}</b><small class="${x!==raw?'amber':''}">${x==null?'—':x?'Вкл.':'Выкл.'}</small>${sw('rx-led:'+i,x===true,'Индикатор профиля '+(i+1),disabled)}</div>`
 }).join('')}
 <div class="row wrap rxBtns">${btn('rx-night','Все выкл.','','outline',disabled)}${btn('rx-day','Все вкл.','','outline',disabled)}</div>
 ${rxLights?`<div class="row wrap rxBtns">${btn('rx-reset','Сбросить','','quiet',disabled)}${btn('rx-apply','Сверить','','primary',disabled)}</div>`:''}
 <p>${!can?'Подключите R5 по 2,4 ГГц и обновите показания.':rxLights?'Проверьте изменения перед записью.':'Нажмите переключатель, чтобы подготовить правку.'}</p>
 </section>`
}
function receiverPage(){
 const u=rx?.usb,waiting=rxPending||rxScanQueued&&!driver;
 const per=u?.intervalUs>0?fmt(u.intervalUs)+' мкс':'—';
 const read=rxAt?new Date(rxAt).toLocaleTimeString('ru-RU'):'—';
 const lock=busy||waiting||driver||rxWaiting||!!rxLights;
 const fromLed=lamp55.running&&lamp55.operation==='lampOn'&&connected();
 const shownMouse=fromLed||rx?.mouse,shownRx=fromLed?!dev.wired:rx?.receiver;
 const state=fromLed?(dev.wired?'Мышь подключена по USB':'Мышь на связи · 2,4 ГГц'):lamp55.running&&!rxAt?'Данные ещё не считаны':rx?.wired?'Подключён кабель':rx?.receiver&&rx.mouse?'Оба устройства отвечают':rx?.receiver?'Приёмник отвечает':shownMouse?'Мышь отвечает':u?.speed?'USB обнаружен':'Нет ответа';
 const wire=fromLed?dev.wired:rx?.wired??dev.wired;
 const val=(t,v,d)=>`<div class="rxValue"><small>${t}</small><strong>${v}</strong><span>${d}</span></div>`;
 return `<section class="panel rxOverview ${waiting?'scanning':''}">
 <div class="between wrap"><div><div class="rxTag">R5 ULTRA &nbsp; / &nbsp; ${wire?'USB-C':'8K RECEIVER'}</div><h2>${waiting?'Считываем устройства…':state}</h2></div>
 <div class="row wrap">${btn('rx-report','Отчёт','export','quiet',!rxAt||!rx?.leds||busy||waiting)}${btn('rx-scan','Обновить','refresh','outline',lock)}</div></div>
 <div class="rxLink"><div class="rxGraphic" aria-hidden="true">
 <div class="rxRings51"></div>${dongle51('rx',shownRx,fromLed?!dev.wired&&dev.receiverLed===true:rx?.leds?.[num()-1]===true&&connected())}
 <div class="rxWave ${shownMouse&&shownRx?'live':''}"><i></i><i></i><i></i></div>
 ${mouse51('rxMouse51',shownMouse&&connected())}</div>
 ${val('Порт USB',u?.port>0?'№ '+u.port:'—',u?.speed?esc(u.speed)+'-Speed':'Нет данных')}
 ${val('Интервал USB',per,u?.hz>0?'до '+fmt(u.hz)+' Гц':'Нет данных')}
 ${val('Профиль мыши',connected()&&shownMouse&&dev.hz?fmt(dev.hz)+' Гц':'—',connected()&&shownMouse?activeName():'Нет ответа')}
 </div><div class="between wrap rxBottom"><span>${esc(read)} · ${shownMouse?'Мышь отвечает':'Мышь не опрошена'} · ${rx?.v0&&rx?.v1?'2 из 2 контроллеров':'Контроллеры '+[rx?.v0,rx?.v1].filter(Boolean).length+' / 2'}</span>${btn('rx-stability','Сравнить замеры A/B','calibrate','link',busy||rxPending)}</div>
 ${(driver||!waiting&&(rx?.error||u?.error))?`<p class="amber">${esc(driver?'Закройте DriverCore и обновите показания.':[rx?.error,u?.error].filter(Boolean).join(' '))}</p>`:''}
 </section>
 <div class="rxGrid">${rxFirmware()}${rxLightsView()}</div>
 <p class="rxExplanation">Интервал USB показывает возможности порта. Фактическую частоту событий Windows можно сравнить в «Калибровке». Сила радиосигнала и потери пакетов здесь не измеряются.</p>`
}