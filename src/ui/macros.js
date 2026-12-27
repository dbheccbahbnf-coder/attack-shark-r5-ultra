
"use strict";
// Only the focused capture surface handles physical events. The editor never plays input.
let mcCreateBlocked=false,bank=null,bankError='',macroTask='',recSession=null,mcSteps=[],mcRead=null,mcSource=[],mcUndo=[],mcRedo=[],mcPos=-1,mcScroll=0,mcButton='',mcMode=1,mcCount=1,mcDelay=80,mcTiming='real',mcPendingOpen=0,mcResult='',mcWarning='',mcAwait=null;
const mk={...keys,84:'Num /',85:'Num *',86:'Num −',87:'Num +',88:'Num Enter',...Object.fromEntries(Array.from({length:9},(_,i)=>[89+i,'Num '+(i+1)])),98:'Num 0',99:'Num .',224:'Ctrl',225:'Shift',226:'Alt',227:'Win',228:'Правый Ctrl',229:'Правый Shift',230:'Правый Alt',231:'Правый Win'};
const mm={1:'ЛКМ',2:'ПКМ',3:'Колесо',4:'Назад',5:'Вперёд'},mcDest={none:'Сохранить без кнопки',back:'Боковая «Назад»',forward:'Боковая «Вперёд»',middle:'Нажатие колеса',dpi:'Кнопка DPI'},mcModes={1:'Один раз или серия',2:'Пока кнопка нажата',3:'До второго нажатия'};
const step=(kind,code,down=false)=>({kind,code,down}),delay=n=>step('delay',n),tap=(kind,code,ms=45)=>[step(kind,code,true),...(ms?[delay(ms)]:[]),step(kind,code)],chord=(mods,key)=>[...mods.map(m=>step('key',m,true)),...tap('key',key),...mods.slice().reverse().map(m=>step('key',m))];
const canon=arr=>arr.map(x=>step(x.kind,x.code,!!x.down));

// Templates describe device steps. Nothing here dispatches or emulates input.
const psGroups={text:'Текст',web:'Вкладки',system:'Windows'};
const psShortcuts={
 copy:['text','Копировать и вставить','Ctrl+C → Ctrl+V',[224],6],
 save:['text','Сохранить','Ctrl+S',[224],22],
 undo:['text','Отменить','Ctrl+Z',[224],29],
 redo:['text','Повторить','Ctrl+Y',[224],28],
 plain:['text','Вставить без формата','Ctrl+Shift+V',[224,225],25],
 all:['text','Выделить всё','Ctrl+A',[224],4],
 find:['text','Найти','Ctrl+F',[224],9],
 start:['text','В начало документа','Ctrl+Home',[224],74],
 end:['text','В конец документа','Ctrl+End',[224],77],
 selectWord:['text','Выделить слово справа','Ctrl+Shift+→',[224,225],79],
 tab:['web','Новая вкладка','Ctrl+T',[224],23],
 reopen:['web','Вернуть вкладку','Ctrl+Shift+T',[224,225],23],
 nextTab:['web','Следующая вкладка','Ctrl+Tab',[224],43],
 prevTab:['web','Предыдущая вкладка','Ctrl+Shift+Tab',[224,225],43],
 address:['web','Адресная строка','Ctrl+L',[224],15],
 reload:['web','Обновить','Ctrl+R',[224],21],
 resetZoom:['web','Масштаб 100 %','Ctrl+0',[224],39],
 history:['web','История браузера','Ctrl+H',[224],11],
 screen:['system','Снимок области','Win+Shift+S',[227,225],22],
 folder:['system','Проводник','Win+E',[227],8],
 desktop:['system','Рабочий стол','Win+D',[227],7],
 clip:['system','Журнал буфера обмена','Win+V',[227],25],
 taskView:['system','Просмотр задач','Win+Tab',[227],43],
 leftDesk:['system','Рабочий стол слева','Win+Ctrl+←',[227,224],80],
 rightDesk:['system','Рабочий стол справа','Win+Ctrl+→',[227,224],79],
 snapL:['system','Окно слева','Win+←',[227],80],
 snapR:['system','Окно справа','Win+→',[227],79]
};
const psPulses={left:['mouse',1,'ЛКМ'],right:['mouse',2,'ПКМ'],space:['key',44,'Пробел']};
let psLibrary=false,psGroup='text',psKey='left',psRate=12.5;
function psTemplate(k){
 const def=psShortcuts[k];if(!def)return [];
 const strokes=chord(def[3],def[4]);
 return k==='copy'?[...strokes,delay(200),...chord([224],25)]:strokes;
}
// Preserve the familiar half-step scale to 20 Hz. Above it, each step removes
// exactly one millisecond from the cycle. No two positions encode the same delays.
const psMaxIndex=70;
const psRateAt=i=>i<=30?5+i/2:Math.round(10000/(80-i))/10;
const psIndex=ms=>ms>=50?Math.round(2000/ms)-10:80-ms;
const psTicks=Array.from({length:8},(_,i)=>psRateAt(i*10));
function psCycle(k,rate){
 const [kind,code]=psPulses[k],period=Math.round(1000/rate),hold=Math.floor(period/2);
 return [...tap(kind,code,hold),delay(period-hold)];
}
// Detect by actual contents, never by slot number. Preserve hand-edited timings and unrelated sequences.
function psDetect(arr,minPeriod=10,custom=false){
 if(arr.length!==4)return null;
 const [press,hold,lift,gap]=arr;
 if(!press.down||lift.down||lift.kind!==press.kind||lift.code!==press.code||hold.kind!=='delay'||gap.kind!=='delay')return null;
 const k=Object.keys(psPulses).find(x=>psPulses[x][0]===press.kind&&psPulses[x][1]===press.code);
 const period=hold.code+gap.code;
 if(!k||hold.code<1||gap.code<1||period<minPeriod||period>200||(!custom&&Math.abs(hold.code-gap.code)>1))return null;
 return {k,period,rate:psRateAt(psIndex(period)),hold:hold.code,gap:gap.code};
}
function psWave(period,hold){
 // One second, including the final partial cycle. This is a timing preview, not telemetry.
 let d='';
 for(let ms=0;ms<1000;ms+=period)d+=`M${ms} 29V6H${Math.min(1000,ms+hold)}V29H${Math.min(1000,ms+period)}`;
 return `<svg aria-hidden="true" viewBox="0 0 1000 36" preserveAspectRatio="none"><path d="${d}" fill="none" stroke="currentColor" stroke-width="1.6" vector-effect="non-scaling-stroke" stroke-linejoin="round"/></svg>`;
}
function psFrequency(period){return '≈ '+fmt(sideRate(period))+' наж./с'}
function psReadout(period){return psFrequency(period).replace(' наж./с','<small>наж./с</small>')}
// Every compatible linked side sequence has a direct route to the speed controls.
function psLinked(){
 if(!loadedMacro()||mcRead.stale)return '';
 const layer=[0,1].find(n=>sideKeys.some(k=>dev[bankField(n)]?.[k]?.startsWith('macro:'+mcRead.id+':')));
 if(layer==null)return '';
 const entries=dev[bankField(layer)],side=sideKeys.find(k=>entries[k]?.startsWith('macro:'+mcRead.id+':'));
 const mode=+entries[side].split(':')[2];
 const pulse=psDetect(mcSteps,2,true);
 const turbo=['left','space'].find(k=>{
   const [kind,code]=psPulses[k],pair=tap(kind,code,0);
   return same(mcSteps,[...pair,...pair]);
 });
 if(!turbo&&(!pulse||pulse.k==='right'))return '';
 const ms=turbo?0:pulse.period;
 const badge=turbo?'TURBO MAX':psPulses[pulse.k][2];
 const shared=mcRead.links?.length>1;
 return `<div class="between wrap psLinked"><b class="${turbo?'amber':'lime'}">${badge} · ${sideNumber(ms,pulse?.hold,mode)} наж./с</b>${shared?'<small>Несколько назначений</small>':goBtn('buttons',(layer?'Fn · ':'')+'Скорость без копии').replace('data-page=',`data-layer="${layer}" data-page=`)}</div>`;
}
function psSpeed(cycle=null){
 const rate=cycle?.rate||psRate,k=cycle?.k||psKey,p=cycle||psDetect(psCycle(k,rate));
 const opts=Object.entries(psPulses).map(([v,d])=>`<button data-a="mc-pulse:${v}" aria-pressed="${k===v}">${d[2]}</button>`).join('');
 return `<div class="psSpeed ${cycle?'psCompact':''}" data-pulse="${k}">
 <div class="psTop">${cycle?`<b>${k==='space'?'Повтор пробела':'Турбоклик · '+psPulses[k][2]}</b>`:`<div class="psTypes" role="group" aria-label="Повторяемая кнопка">${opts}</div>`}
 <output for="psSpeed" id="psReadout" title="Расчётный темп при повторе">${psReadout(p.period)}</output></div>
 <div class="psRange"><input type="range" min="0" max="${psMaxIndex}" step="1" value="${psIndex(p.period)}" id="psSpeed" aria-label="Нажатий в секунду" aria-valuetext="${psFrequency(p.period)}">
 <div class="psTicks">${psTicks.map(v=>{const hz=fmt(sideRate(Math.round(1000/v)));return `<button data-a="mc-rate:${v}" aria-label="Около ${hz} нажатий в секунду" aria-pressed="${v===rate}">${hz}</button>`}).join('')}</div></div>
 <div class="psPreview"><div id="psWave">${psWave(p.period+25,p.hold)}</div><span id="psTimes">${p.hold} мс нажато · ${p.gap} мс пауза</span>${cycle?'':btn('mc-createPulse','В редактор','plus','outline')}</div>
 </div>`;
}
function psPreview(rate){
 const s=$('.psSpeed');if(!s)return;
 const p=psDetect(psCycle(s.dataset.pulse,rate));
 $('#psReadout').innerHTML=psReadout(p.period);
 $('#psSpeed').setAttribute('aria-valuetext',psFrequency(p.period));
 $('#psWave').innerHTML=psWave(p.period+25,p.hold);
 $('#psTimes').textContent=`${p.hold} мс нажато · ${p.gap} мс пауза`;
 $$('.psSpeed .psTicks button').forEach(b=>b.setAttribute('aria-pressed',String(+b.dataset.a.split(':')[1]===rate)));
}
function psChangeRate(rate){
 if(!Number.isFinite(rate)||rate<5||rate>100||macroTask||recSession||confirmFn)return;
 const p=psDetect(mcSteps);
 psRate=rate;
 if(!p){
   if($('#psSpeed')){$('#psSpeed').value=psIndex(Math.round(1000/rate));psPreview(rate)}
   return;
 }
 const next=psCycle(p.k,rate);
 if(same(mcSteps,next))return;
 const focus=document.activeElement?.id==='psSpeed';
 changeSteps(next,mcPos);
 if(focus)$('#psSpeed')?.focus({preventScroll:true});
}
function psLoad(k){
 if(k&&!Object.hasOwn(psShortcuts,k))return;
 replaceDraft(()=>{
   const steps=k?psTemplate(k):psCycle(psKey,psRate);
   psLibrary=false;
   if(mcRead){changeSteps(steps,-1);return}
   resetEditor();
   if(k)mcMode=mcCount=1;
   changeSteps(steps,-1);
 });
}
function psKeyboard(){
 return `<div class="psCatalog">
 <div class="psTypes" role="group" aria-label="Категории шаблонов">${Object.entries(psGroups).map(([k,name])=>`<button data-a="mc-group:${k}" aria-pressed="${psGroup===k}">${name}</button>`).join('')}</div>
 <div class="psKeys">${Object.entries(psShortcuts).filter(([,d])=>d[0]===psGroup).map(([k,d])=>`<button data-a="mc-template:${k}"><span>${d[1]}</span><kbd>${d[2]}</kbd></button>`).join('')}</div>
 <p class="small">Шаблон откроется в редакторе. Сочетания зависят от активной программы.</p></div>`;
}
function psStarter(){
 return `<div class="psStart">${psSpeed()}<div class="psQuick">${['copy','save','undo'].map(k=>btn('mc-template:'+k,psShortcuts[k][2],'','quiet')).join('')}${btn('mc-lib','Все шаблоны','kbd','link')}</div></div>`;
}
function psRepeat(){
 return `<div class="psModes"><label class="control"><b>Повтор</b>${select('mc-mode',mcModes,mcMode)}</label>
 ${mcMode===1?`<div class="mcBurst">BURST PRO · количество повторов</div><div class="psCounts" role="group" aria-label="Длина серии">${[1,2,3,5,10,20,50,100,255].map(n=>`<button data-a="mc-count:${n}" aria-pressed="${mcCount===n}">${n}×</button>`).join('')}<input id="mcCount" type="number" value="${mcCount}" min="1" max="255" aria-label="Число повторов" title="От 1 до 255 повторов"></div>`:`<p class="small">${mcMode===2?'Для остановки отпустите кнопку.':'Повторное нажатие остановит макрос.'}</p>`}
 </div>`;
}
function macroDirty(){return !same(mcSteps,mcSource)}
const loadedMacro=()=>!!mcRead?.id&&!macroDirty(),mcName=id=>'Макрос №'+id;
// Preserve origin across disconnections and failures. An edit must never turn
// into an implicit request to allocate a new slot, even after a refresh.
function staleMacro(){
 if(mcRead)mcRead={...mcRead,stale:true,token:null,editToken:null};
}
function invalidateBank(){
 if(mcRead)mcWarning='Изменилась связь с мышью. Откройте номер заново перед записью.';
 bank=null;bankError='';staleMacro();mcPendingOpen=0;mcResult='';
}
function issueMemory(op,data={}){
 if(!deviceAccess571()||lamp55.pending||ledRefresh571)return false;
 if(!connected()||macroTask||busy||recSession)return false;
 macroTask=op;mcResult='';bankError='';mcAwait=data;post(op,data);if(page==='macros')render();return true;
}
function requestBank(force=false){
 if(mcSpeedView&&page==='macros'){updateMacroStatus();return}
 if(sideTask)return;
 if(ledOwnsDevice571()){if(force)deviceAccess571();return}
 if(!connected()||busy||recSession||macroTask||page!=='macros')return;
 if(mcPendingOpen){let id=mcPendingOpen;mcPendingOpen=0;issueMemory('macroOpen',{id});return}
 if(!bank||force)issueMemory('macroList');
}
function openForButton(){
 let k=editButton;
 if(edits()){render();return toast('Сначала примените или отмените правки кнопок и сенсора.',true)}
 const go=()=>{
    mcSpeedView=false;
    mcButton=k;mcMode=1;mcCount=1;
    const v=dev.buttons?.[k];
    if(v?.startsWith('macro:')){let [,n,m,c]=v.split(':');mcPendingOpen=+n;mcMode=+m;mcCount=+c}
    navigate('macros');
 };
 if(macroDirty()&&dev.buttons?.[k]?.startsWith('macro:'))return replaceDraft(go);
 go();
}
function resetEditor(steps=[],record=null){
 psLibrary=false;timeOffset=0;
 mcCreateBlocked=false;mcRead=record;mcSteps=canon(steps);mcSource=record?clone(mcSteps):[];mcUndo=[];mcRedo=[];mcPos=-1;mcScroll=0;mcWarning='';mcResult='';notifyEdit();
}
function replaceDraft(fn){
 if(!macroDirty())return fn();
 ask('Заменить черновик?','<p>Несохранённые шаги в редакторе будут заменены. Данные в памяти мыши останутся на месте.</p>','Заменить',fn);
}
function macroResponse(d){
 const {action,info:r}=d, pending=mcAwait;macroTask='';mcAwait=null;
 if(r.items&&r.free)bank={items:r.items,free:r.free,unknown:r.unknown||[],profile:r.profile,usage:r.usage};
 if(action==='macroPut'&&r.ok&&pending?.editToken&&
    (r.created||!r.edited||r.id!==pending.id||r.profile!==pending.guard||num()!==pending.guard||
     !connected()||!r.token||!r.editToken||r.size!==mcStats().bytes||!Array.isArray(r.links)||(pending.sharedCount&&
      (pending.sharedCount!==r.links.length||!same(mcSignatures(mcRead?.links),mcSignatures(r.links)))))){
   r.ok=false;r.error='Нет подтверждения записи в исходный номер. Считайте макрос повторно.';
 }
 if(!r.ok){
   const msg=r.error||'Мышь не подтвердила операцию.';
   if(action==='macroList'||!bank)bankError=msg;
   if(action==='macroPut'||action==='macroDelete'){
     bank=null;bankError=msg;staleMacro();
     if(pending?.create&&r.uncertain)mcCreateBlocked=true;
   }
   mcWarning=msg;toast(msg,true);
 }else{
   mcWarning='';bankError='';
   if(action==='macroOpen'){
     resetEditor(r.steps||[],r);
     if(r.editable&&r.steps){
       let bind=Object.entries(dev.buttons||{}).find(([b,v])=>mcDest[b]&&v?.startsWith('macro:'+r.id+':')&&(!mcButton||mcButton===b));
       if(bind){mcButton=bind[0];mcMode=+bind[1].split(':')[2];mcCount=+bind[1].split(':')[3]}
     }
     if(!r.editable||!r.steps)mcWarning=r.reason||'Неизвестный формат. Содержимое этого макроса защищено от изменения.';
     else mcResult='Считано с мыши · '+r.size+' байт';
   }else if(action==='macroPut'){
     let id=+r.id||pending.id;
     resetEditor(mcSteps,{...r,id,steps:mcSteps,editable:true});
     mcResult='Подтверждено чтением · №'+id+(r.edited?' · шаги обновлены без копии':pending.button?' · '+mcDest[pending.button]:' · без привязки');
     if(r.edited){
       const link=r.links.find(x=>x.profile===num()&&!x.layer);
       mcButton=link?.button||'';
       if(link){const parts=dev.buttons[mcButton]?.split(':');mcMode=+parts?.[2]||1;mcCount=+parts?.[3]||1}
     }
     toast(mcResult);
     if(!r.token&&id)mcPendingOpen=id;
   }else if(action==='macroDelete'){
     resetEditor();mcResult='Удаление подтверждено мышью.';toast(mcResult);
   }else if(action==='macroList'&&mcRead&&!r.items.some(it=>it.id===mcRead.id&&it.size===mcRead.size)){
     staleMacro();mcWarning='Набор макросов изменился. Откройте нужный номер заново.';
   }
 }
 if(page==='macros'||page==='buttons')render();else notifyEdit();
}
function loadFileSteps(s){
 replaceDraft(()=>{
   if(mcRead){psLibrary=false;changeSteps(canon(s),-1)}
   else resetEditor(s);
   mcResult=mcRead?'Файл открыт для правки №'+mcRead.id+'. Запись потребует подтверждения.':'Файл открыт в редакторе. Для сохранения выберите «Записать в мышь».';
   render();
 });
}
function mcValue(x){return x.kind==='key'?mk[x.code]:x.kind==='mouse'?mm[x.code]:x.kind==='wheel'?(x.code===1?'Вверх':'Вниз'):x.code+' мс'}
function mcStats(arr=mcSteps){
 let down=new Set(),duration=0,bytes=0,error='',any=false,heldMouse=0;
 for(const [i,s] of arr.entries()){
    const k=s.kind+s.code,fail=t=>{if(!error)error='Шаг '+(i+1)+'. '+t};
    bytes+=s.kind==='delay'&&s.code>255?3:2;
    if(s.kind==='delay'){duration+=s.code;if(s.code<1||s.code>60000||!Number.isInteger(s.code))fail('Пауза от 1 до 60 000 мс.');continue}
    any=true;
    if(s.kind==='wheel')continue;
    if(s.down){
      if(down.has(k))fail(mcValue(s)+' уже нажата.');
      if(s.kind==='mouse'&&heldMouse)fail('Сначала отпустите другую кнопку мыши.');
      down.add(k);
      if(s.kind==='mouse')heldMouse=s.code;
      if([...down].filter(v=>v.startsWith('key')&&+v.slice(3)<224).length>6)fail('Не больше шести обычных клавиш сразу.');
    }else{
      if(!down.delete(k))fail('Нет нажатия для '+mcValue(s)+'.');
      if(s.kind==='mouse')heldMouse=0;
    }
 }
 if(!error&&down.size)error='В конце не отпущена клавиша или кнопка.';
 if(!error&&arr.length&&!any)error='Добавьте хотя бы одно нажатие или прокрутку.';
 if(duration>60000)error='Сумма пауз за проход превышает 60 секунд.';
 if(arr.length>256)error='Редактор поддерживает до 256 шагов.';
 return {duration,bytes,error};
}
function mcIcon(a,i,t,dis=false){
 return `<button aria-label="${esc(t)}" title="${esc(t)}" class="tool" data-a="mc-${a}"${off(dis)}>${I(i,16)}</button>`;
}
function mcSignatures(links){
 return links?.map(x=>[x.profile,x.layer,x.button,x.binding].join('/')).sort()||[];
}
function mcAvailable(id){
 return bank.free.includes(id)&&!bank.usage?.some(x=>x.id===id);
}
function mcLinkLabel(r){
 const bits=r.binding?.split(':'),mode=+bits?.[2];
 const how=mode===1?'серия × '+bits[3]:mode===2?'удержание':mode===3?'до повтора':'';
 return 'П'+r.profile+' · '+(r.layer?'Fn + ':'')+(btnNames[r.button]||r.button)+(how?' · '+how:'');
}
function mcAllLinks(links){
 return '<div class="mcLinks">'+links.map(x=>'<div>'+esc(mcLinkLabel(x))+'</div>').join('')+'</div>';
}
let slotGrid=false,timelineOpen=true,timeOffset=0;
function mcMeter(){
 if(!bank)return '';
 const known=bank.items.reduce((v,s)=>v+s.size,0),missing=bank.unknown?.length||0;
 return `<button data-a="mc-memory" class="mcMeter" aria-expanded="${slotGrid}" title="Номера и размеры макросов"><span>${bank.items.length} / 29 номеров · ${missing?'от ':''}${known} Б ${slotGrid?'▴':'▾'}</span><span class="mcMap">${Array.from({length:29},(_,i)=>`<i class="${bank.items.some(t=>t.id===i+1)?'used':mcAvailable(i+1)?'free':'missing'}"></i>`).join('')}</span></button>`;
}
function mcSlotGrid(){
 if(!slotGrid||!bank)return '';
 const list=Array.from({length:29},(_,i)=>{
   const id=i+1,m=bank.items.find(t=>t.id===id);
   const refs=bank.usage?.filter(u=>u.id===id);
   const desc=refs?.map(mcLinkLabel).join(' / ')||(refs?'Без назначения':'Не проверено');
   if(!m){
      const label=!bank.free.includes(id)?'Нет ответа':refs?.length?'Пусто · назначен':refs?'Свободно':'Пусто';
      return `<span class="mcSlot" title="${esc(desc)}"><b>№${id}</b>${label}</span>`;
   }
   return `<button data-a="mc-open:${id}" class="mcSlot${check(mcRead?.id===id)}" title="${esc(desc)}"><b>№${id} · ${m.size} Б</b><span>${esc(desc)}</span></button>`;
 }).join('');
 return `<section class="panel mcSlotPanel"><div class="between"><b>Номера в памяти мыши</b>${btn('mc-memory','Свернуть','','link')}</div><p>Показаны размеры считанных последовательностей. Объём свободной памяти в байтах устройство не сообщает.</p><div class="mcSlotGrid">${list}</div></section>`;
}
function mcTimeline(){
 let at=0;
 const chips=mcSteps.map((s,i)=>{
    const start=at,isDelay=s.kind==='delay',title=s.kind==='wheel'?'Прокрутка':isDelay?'Пауза':s.down?'Нажать':'Отпустить';
    if(isDelay)at+=s.code;
    const label=(isDelay?'':s.kind==='wheel'?'↕ ':s.down?'↓ ':'↑ ')+mcValue(s);
    const cls=isDelay?'tlPause':s.kind==='wheel'?'tlMove':s.down?'tlDown':'tlUp';
    const width=isDelay?Math.min(230,85+Math.round(Math.sqrt(s.code)*2.5)):86;
    return `<button draggable="true" class="tlBlock ${cls}${check(mcPos===i)}" style="flex-basis:${width}px" data-tl="${i}" aria-label="Шаг ${i+1}. ${title} ${esc(mcValue(s))}. Начало ${start} мс" title="${i+1} · ${title} ${esc(mcValue(s))} · ${start} мс"><small>${start} мс</small><span>${esc(label)}</span>${isDelay?'<i draggable="false" title="Потяните для изменения паузы"></i>':''}</button>`;
 }).join('');
 return `<div class="mcTrack"><div class="between"><button class="link" data-a="mc-timeline" aria-expanded="${timelineOpen}">${I('clock',15)}Шкала · ${at} мс ${timelineOpen?'▴':'▾'}</button>
 ${timelineOpen?'<div class="mcPan"><button data-a="mc-pan:-1" aria-label="Шкала влево">←</button><button data-a="mc-pan:1" aria-label="Шкала вправо">→</button></div>':''}
 ${btn('mc-optimize','Оптимизация','edit','link',!!mcStats().error)}</div>
 ${timelineOpen?`<div class="mcRail" aria-label="Временная шкала шагов">${chips}</div><div class="tlHint">Перетащите шаг или потяните край паузы. Метки показывают сумму пауз.</div>`:''}</div>`;
}
function selectTimeline(i,scroll=true){
 mcPos=mcPos===i?-1:i;
 for(const el of $$('[data-step],[data-tl]'))el.classList.toggle('active',+(el.dataset.step??el.dataset.tl)===mcPos);
 if(scroll)scrollToStep();
 const chip=$('.tlBlock.active');
 if(chip)chip.scrollIntoView({block:'nearest',inline:'nearest'});
}
let tlDrag=-1,tlResize=null;
function updateTlNav(){
 const rail=$('.mcRail'),controls=$('.mcPan');
 if(!rail||!controls)return;
 const max=rail.scrollWidth-rail.clientWidth;
 controls.hidden=max<2;
 controls.firstElementChild.disabled=rail.scrollLeft<1;
 controls.lastElementChild.disabled=rail.scrollLeft>=max-1;
}
window.addEventListener('resize',updateTlNav);
document.addEventListener('scroll',e=>{
 if(e.target.classList?.contains('mcRail')){timeOffset=e.target.scrollLeft;updateTlNav()}
},true);
document.addEventListener('dragstart',e=>{
 const chip=e.target.closest('[data-tl]');if(!chip)return;
 if(tlResize||macroTask||recSession||confirmFn)return e.preventDefault();
 tlDrag=+chip.dataset.tl;e.dataTransfer.setData('text/plain',String(tlDrag));e.dataTransfer.effectAllowed='move';chip.classList.add('lift');
});
function finishTlDrag(){
 tlDrag=-1;for(const x of $$('.tlBlock.lift,.tlBlock.target'))x.classList.remove('lift','target');
}
document.addEventListener('dragover',e=>{
 const chip=e.target.closest('[data-tl]');if(tlDrag<0||!chip)return;
 e.preventDefault();
 for(const x of $$('.tlBlock.target'))x.classList.remove('target');
 chip.classList.add('target');
 const rail=chip.closest('.mcRail'),box=rail.getBoundingClientRect();
 if(e.clientX<box.left+24)rail.scrollLeft-=16;
 if(e.clientX>box.right-24)rail.scrollLeft+=16;
});
document.addEventListener('dragend',finishTlDrag);
document.addEventListener('drop',e=>{
 const chip=e.target.closest('[data-tl]'),from=tlDrag;finishTlDrag();
 if(from<0||!chip||macroTask||recSession||confirmFn)return;
 e.preventDefault();moveMc(from,+chip.dataset.tl);
});
document.addEventListener('click',e=>{
 const chip=e.target.closest('[data-tl]');if(!chip||e.target.matches('i')||macroTask||confirmFn)return;
 selectTimeline(+chip.dataset.tl);
});
document.addEventListener('keydown',e=>{
 const chip=e.target.closest('[data-tl]');if(!chip||!['ArrowLeft','ArrowRight'].includes(e.key)||macroTask||confirmFn||recSession)return;
 e.preventDefault();
 const i=+chip.dataset.tl,step=mcSteps[i],dx=e.key==='ArrowRight'?1:-1;
 if(e.shiftKey){moveMc(i,i+dx);$('[data-tl="'+mcPos+'"]')?.focus()}
 else if(step.kind==='delay'){spliceSteps(i,1,delay(mcNum(step.code+dx,1,60000)));$('[data-tl="'+i+'"]')?.focus()}
 else $('[data-tl="'+(i+dx)+'"]')?.focus();
});
document.addEventListener('pointerdown',e=>{
 if(!e.target.matches('.tlPause i')||e.button!==0||macroTask||confirmFn||recSession)return;
 e.preventDefault();
 const chip=e.target.closest('[data-tl]'),i=+chip.dataset.tl;
 chip.draggable=false;chip.setPointerCapture(e.pointerId);
 tlResize={chip,i,x:e.clientX,prior:mcSteps[i].code,v:mcSteps[i].code,pid:e.pointerId};
});
document.addEventListener('pointermove',e=>{
 const r=tlResize;if(!r||e.pointerId!==r.pid||!r.chip.isConnected)return;
 r.v=mcNum(r.prior+(e.clientX-r.x)*(e.shiftKey?10:1),1,60000);
 r.chip.querySelector('span').textContent=r.v+' мс';
});
function endResize(e){
 const r=tlResize;if(!r||(e.pointerId!=null&&e.pointerId!==r.pid))return;
 tlResize=null;r.chip.draggable=true;
 if(!r.chip.isConnected)return;
 if(e.type==='pointerup'&&r.v!==r.prior&&!macroTask&&!recSession&&!confirmFn&&mcSteps[r.i]?.code===r.prior)spliceSteps(r.i,1,delay(r.v));
 else r.chip.querySelector('span').textContent=r.prior+' мс';
}
for(const type of ['pointerup','pointercancel','lostpointercapture'])document.addEventListener(type,endResize);
window.addEventListener('blur',endResize);
// Every change is a draft preview. A repeated cycle may be collapsed only when
// the candidate itself releases all keys, including modifiers and mouse buttons.
function mcCycles(steps){
 for(let i=1;i<=steps.length/2;i++){
   if(steps.length%i===0&&steps.every((s,j)=>same(s,steps[j%i]))&&!mcStats(steps.slice(0,i)).error)
     return steps.length/i;
 }
 return 1;
}
function mcPlan(steps,{cycles=1,speed=false,limit=null,merge=false}={}){
 const next=[];
 for(const raw of steps.slice(0,steps.length/cycles)){
   if(raw.kind!=='delay'){next.push({...raw});continue}
   let value=raw.code;
   if(speed)value=Math.max(1,Math.round(value*.8));
   if(limit)value=Math.min(value,limit);
   const last=next.at(-1);
   if(merge&&last?.kind==='delay'&&last.code+value<=60000&&(!limit||last.code+value<=limit))last.code+=value;
   else next.push(delay(value));
 }
 return next;
}
function mcOptimize(){
 if(confirmFn||!mcSteps.length||mcStats().error)return;
 const src=clone(mcSteps),record=mcRead,before=mcStats(src),cycles=mcCycles(src);
 const adjacent=src.some((x,i)=>x.kind==='delay'&&src[i-1]?.kind==='delay');
 const choice=(name,label,enabled)=>`<label class="mcChoice"><input type="checkbox" name="${name}"${off(!enabled)}><span>${label}</span></label>`;
 const options=`<div id="mcAnalysis">
 ${choice('merge','Объединить соседние паузы',adjacent)}
 ${choice('speed','Сократить паузы на 20 %',src.some(s=>s.kind==='delay'&&s.code>2))}
 <div class="between">${choice('cap','Ограничить каждую паузу, мс',before.duration>0)}<input type="number" aria-label="Предел паузы" value="100" min="1" max="60000" name="limit"${off(!before.duration)}></div>
 ${choice('trim',cycles>1?'Оставить один цикл из '+cycles+' одинаковых':'Повторяющихся циклов нет',cycles>1)}
 ${cycles>1?'<small>Если оставить один цикл, число действий уменьшится. Режим повтора на кнопке останется прежним.</small>':''}
 <div class="mcPreview" aria-live="polite"></div><small>Изменения попадут в редактор. Для записи на мышь нужно отдельное подтверждение.</small></div>`;
 let next=null;
 ask('Оптимизация макроса',options,'Применить к черновику',()=>{
    if(next&&mcRead===record&&same(src,mcSteps)&&!macroTask&&!recSession)changeSteps(next,-1);
 });
 const root=$('#mcAnalysis'),confirm=$('#modal [data-a="confirm"]');
 const input=n=>root.querySelector('[name="'+n+'"]');
 const preview=()=>{
   const limit=input('cap').checked?+input('limit').value:null;
   const candidate=mcPlan(src,{cycles:input('trim').checked?cycles:1,merge:input('merge').checked,speed:input('speed').checked,limit});
   const after=mcStats(candidate);
   const error=limit!=null&&(!Number.isInteger(limit)||limit<1||limit>60000)?'Предел от 1 до 60 000 мс.':
      after.error||(record&&(after.bytes!==record.size||after.bytes>51)?'Для №'+record.id+' нужен исходный размер '+record.size+' Б, до 51 Б включительно.':'');
   next=!error&&!same(src,candidate)?candidate:null;
   confirm.disabled=!next;
   root.querySelector('.mcPreview').innerHTML=`<div>Шагов <b>${src.length} → ${candidate.length}</b></div><div>Паузы <b>${before.duration} → ${after.duration} мс</b></div><div>Размер <b>${before.bytes} → ${after.bytes} Б</b></div>${error?'<span class="amber">'+esc(error)+'</span>':next?'':'<span>Без изменений</span>'}`;
 };
 root.addEventListener('input',preview);preview();
}
function memoryStrip(){
 let ls=bank?.items||[],n=ls.length,unknown=bank?.unknown?.length||0;
 const status=macroTask==='macroList'?'Читаем память…':bank?`${n} занято · ${bank.free.filter(mcAvailable).length} ${bank.usage?'свободно':'пусто'}${unknown?' · без ответа '+unknown:''}`:!connected()?'Подключите мышь':'Нет данных';
 return `<section class="panel memoryStrip">
 <div class="between"><div class="row">${heading('chip','Память мыши')}<span class="small">${status}</span>${mcMeter()}</div>
 <div class="row mini">${mcIcon('refresh','refresh','Проверить память',!connected()||busy)}${btn('mc-new','Новый','plus','outline')}</div></div>
 <div class="row memList">${ls.map(x=>{
    const all=bank.usage?.filter(t=>t.id===x.id);
    const assigned=all?.map(t=>'П'+t.profile+' · '+(t.layer?'Fn + ':'')+(btnNames[t.button]||t.button))||
       Object.entries(dev.buttons||{}).filter(([b,v])=>mcDest[b]&&v?.startsWith('macro:'+x.id+':')).map(([b])=>btnNames[b]);
    const hint=assigned.join(' / ')||(all?'Без назначения':'Назначения не проверены');
    const label=assigned.length>1?assigned.length+' назн.':assigned[0]||(all?'Без кнопки':x.size+' Б');
    return `<button class="stored${check(x.id===mcRead?.id)}" data-a="mc-open:${x.id}" title="№${x.id} · ${x.size} Б · ${esc(hint)}">${I('macros',16)}№${x.id}<small>${esc(label)}</small></button>`;
 }).join('')||`<span class="small">${bank?'Сохранённых макросов не найдено.':esc(bankError||(lamp55.running?'Для чтения номеров выключите LED.':'После подключения здесь появятся сохранённые номера.'))}</span>`}</div></section>`;
}
function macroStepRow(s,i){
 const isPause=s.kind==='delay',ic=isPause?'clock':s.kind==='key'?'kbd':'buttons',label=isPause?'Пауза':s.kind==='wheel'?'Прокрутка':s.down?'Нажать':'Отпустить';
 return `<div class="mstep ${isPause?'pause':''}${check(i===mcPos)}" data-step="${i}" draggable="true">
 <div class="stepIndex">${i+1}</div>${I(ic,16)}<span class="kind">${label}</span>
 <div class="grow">${isPause?`<input draggable="false" class="mTime" type="number" value="${s.code}" min="1" max="60000" aria-label="Пауза ${i+1}, мс" data-time="${i}"> мс`:`<kbd>${esc(mcValue(s))}</kbd>`}</div>
 <div class="row stepOps">${mcIcon('up:'+i,'arrowUp','Выше',!i)}${mcIcon('down:'+i,'arrowDown','Ниже',i===mcSteps.length-1)}${mcIcon('edit:'+i,'edit','Изменить шаг')}${mcIcon('dup:'+i,'copy','Дублировать')}${mcIcon('remove:'+i,'close','Убрать шаг')}</div></div>`;
}
function sequencePanel(){
 const st=mcStats(),isNew=!mcRead,has=mcSteps.length>0,pulse=psDetect(mcSteps);
 const title=psLibrary?'Шаблоны клавиатуры':!has&&isNew?'Турбоклик и пробел':isNew?'Новый макрос':mcName(mcRead.id);
 return `<section class="panel mSequence">
  <div class="between psHead"><div class="row mini">${heading(psLibrary?'kbd':!has?'bolt':'macros',title)}${macroDirty()&&!psLibrary?`<span class="draft">${mcRead?'Правка №'+mcRead.id:'Черновик'}</span>`:''}</div>
  ${psLibrary?btn('mc-lib','В редактор','undo','link'):`<div class="row mini">${mcIcon('undo','undo','Отменить действие',!mcUndo.length)}${mcIcon('redo','redo','Вернуть действие',!mcRedo.length)}${mcIcon('clear','trash','Очистить редактор',!has)}</div>`}</div>
  ${psLibrary?psKeyboard():`
  ${psLinked()||(pulse?psSpeed(pulse):'')}
  ${has?`<div class="row macroFacts"><span>Шагов <b>${mcSteps.length} / 256</b></span><span>Паузы <b>${st.duration} мс</b></span><span>Размер <b>${st.bytes} Б</b></span>${btn('mc-lib','Шаблоны','kbd','link')}</div>
  ${mcTimeline()}<div class="stepList${pulse?' psShort':''}" id="stepList">${mcSteps.map(macroStepRow).join('')}</div>`:psStarter()}
  <div class="row mTools">${btn('mc-record','Записать нажатия','record','rec')}${btn('mc-insert','Шаг','plus','outline')}${btn('mc-delay','Пауза','clock','outline')}<span class="grow"></span><button title="Изменить все паузы" aria-label="Изменить все паузы" data-a="mc-batch" class="quiet batchTool"${off(!mcSteps.some(x=>x.kind==='delay'))}>${I('clock',16)}<span>Все паузы</span></button></div>
  <div class="between mTiming"><span>Паузы при записи</span>${select('mc-timing',{real:'Как нажимаю',fixed:'Одинаковые',none:'Без пауз'},mcTiming)}${mcTiming==='fixed'?`<input type="number" id="mcDelay" aria-label="Пауза при записи" value="${mcDelay}" min="1" max="60000"> мс`:''}</div>
  ${st.error?`<p class="amber">${esc(st.error)}</p>`:''}`}
  </section>`;
}
function mcBlocked(){
 if(edits())return 'Сначала завершите изменения в «Сенсоре» или «Кнопках».';
 if(mcRead?.stale)return 'Откройте номер заново. Черновик можно экспортировать.';
 if(mcCreateBlocked)return 'Запись могла пройти частично. Проверьте память перед созданием нового макроса.';
 if(!bank)return 'Для записи нужно считать память мыши.';
 if(mcRead&&!mcRead.editable)return 'Формат защищён от изменения.';
 if(mcRead&&macroDirty()){
   const {links,size,token,editToken}=mcRead;
   if(!Array.isArray(links))return 'Назначения не проверены. Откройте номер повторно.';
   if(links.length>1&&links.some(x=>![0,1].includes(x.layer)||!x.binding?.startsWith('macro:'+mcRead.id+':')))return 'Для нескольких назначений требуется новое чтение обеих раскладок.';
   if(links.length===1&&links[0].profile!==num())return 'Для правки переключитесь на профиль '+links[0].profile+'.';
   if(links.some(x=>!mcDest[x.button]))return 'Кнопка запуска защищена от изменений.';
   if(size>51)return 'За одну запись можно обновить до 51 байта. Сейчас '+size+' Б. Доступен экспорт.';
   if(mcStats().bytes!==size)return 'Сохраните исходный размер '+size+' Б. Изменение длины в том же номере недоступно.';
   if(!token||!editToken)return 'Считайте номер заново для проверки назначения.';
   if(links.some(l=>mcSteps.some(x=>x.kind==='mouse'&&x.code===({middle:3,back:4,forward:5})[l.button])))
     return 'Макрос не должен нажимать свою кнопку запуска.';
   return '';
 }
 if(loadedMacro()&&!mcRead.token)return 'Считайте номер заново.';
 if(loadedMacro()&&!mcButton)return 'Выберите кнопку для назначения этого номера.';
 if(!mcRead&&bank.unknown?.length)return 'Не все номера ответили. Обновите список для проверки совпадений.';
 if(!mcRead&&!bank.free?.some(mcAvailable))return 'Нет подтверждённых свободных номеров.';
 if(!mcSteps.length)return 'Сначала добавьте шаги в редактор.';
 if(mcButton&&!dev.buttons?.[mcButton])return 'Проверьте текущее назначение кнопки.';
 return '';
}
function mcPutDisabled(){return !!(disabled()||!mcSteps.length||mcStats().error||mcBlocked())}
function macroPanel(){
 const attached=mcButton?dev.buttons?.[mcButton]:null,isStored=loadedMacro(),has=mcSteps.length>0,old=mcRead?.id,links=mcRead?.links;
 const editing=old&&macroDirty(),reason=mcBlocked(),bytes=mcStats().bytes;
 const mapped=links?.map(x=>esc(mcLinkLabel(x))).join(' / ');
 const help=reason||(editing&&links?.length>1?'Общий макрос. После подтверждения шаги изменятся сразу для всех указанных кнопок.':editing?'Обновятся только шаги. Назначение и режим запуска сохранятся.':isStored?'Используется сохранённый номер.':'Перед записью PRO проверит совпадения, после — сверит шаги с памятью мыши.');
 const submit=editing?'Сохранить в №'+old:isStored?'Назначить на кнопку':'Записать в мышь';
 const attach=[0,1].map(layer=>Object.entries(dev[bankField(layer)]||{}).filter(([b,v])=>v?.startsWith('macro:')).map(([b,v])=>`<div class="between mMapping"><span>${layer?'Fn + ':''}${btnNames[b]} · ${esc(labelKey(v))}</span>${btn((layer?'mc-detachFn:':'mc-detach:')+b,'Снять','','link',disabled()||edits()||editing)}</div>`).join('')).join('');
 return `<section class="panel mBind stack">${heading(editing?'chip':'buttons',editing?'Правка без копии':'Запуск на мыши')}
 <div class="row mini mProfile"><i class="dot ${connected()?'live':''}"></i>${connected()?'Профиль '+num()+' · '+activeName():'Нет связи'}</div>
 ${editing?`<div class="mRevision">
   <div class="between"><b>Макрос №${old}</b><span class="${bytes===mcRead.size&&bytes<=51?'lime':'amber'}">${bytes} / ${mcRead.size} Б</span></div>
   <div class="small">${mapped||(Array.isArray(links)?'Без назначения':'Назначения не считаны')}</div>
   ${btn('mc-revert','Отменить правки','undo','link')}
 </div>`:`<label class="control"><b>Кнопка запуска · основной слой</b>${select('mc-button',mcDest,mcButton||'none')}</label>
 ${mcButton?`<div class="small currentBinding">Сейчас · ${esc(labelKey(attached))}</div>`:''}
 ${fnReady()?'<small>Для запуска через Fn выберите сохранённый номер в разделе «Кнопки».</small>':''}
 ${psRepeat()}
 ${mcButton?'':'<p class="small">Режим повтора сохранится только при назначении кнопки.</p>'}`}
 <div class="stack mini mWrite">${btn('mc-put',submit,isStored?'buttons':'chip','primary',mcPutDisabled())}
 <div class="small${editing&&reason?' amber':''}">${esc(help)}</div></div>
 ${attach&&!editing?`<div class="mMappings">${attach}</div>`:''}
 <div class="between mFiles">${btn('mc-export','Экспорт','export','quiet',!has||!!mcStats().error)}${btn('mc-import','Импорт','import','quiet')}</div>
 ${old&&!editing?`<div class="mDelete">${mapped?`<p class="small">${mapped}</p>`:''}
 ${btn('mc-delete','Удалить №'+old+' с мыши','trash','quiet',disabled()||!mcRead.token||!Array.isArray(links)||links.length>0||macroDirty()||!mcRead.editable)}
 ${links===null?'<p class="small">Не все назначения удалось проверить.</p>':''}</div>`:''}
 </section>`;
}
// Keep the sequence editor and the side-speed editor mutually exclusive.
// Both speed entry points use the same device tokens, drafts and save path.
let mcSpeedView=false;
function mcSpeedHeader(){
 const hint=macroDirty()?'Сохраните или отмените правки в редакторе макроса.':sideBlocked()||
   (!connected()?'Подключите R5 для настройки боковых кнопок.':'Скорость, серии и TURBO MAX для боковых кнопок. Номера макросов сохраняются.');
 return `<section class="panel between wrap"><div class="grow">${heading('bolt','Быстрые клики ЛКМ и пробел')}
 <p class="small">${esc(hint)}</p></div>${btn('mc-speeds','Настроить повторы','next','primary',!connected()||driver||sideTask||sideBlocked())}</section>`;
}
function mcSpeedPanel(){
 const fnHint=buttonLayer&&!fnSources().length?'Чтобы использовать слой Fn, назначьте Fn в разделе «Кнопки».':'';
 const empty=bank?.profile===num()&&!bank.items.length;
 return `<div id="mcBody" class="stack">
 <section class="panel between wrap"><div class="grow">${heading('bolt','Быстрые клики ЛКМ и пробел')}
 <p class="small">${connected()?'Профиль '+num()+' · '+activeName():'Нет связи с R5'} · ЛКМ и ПКМ защищены</p></div>
 ${btn('mc-editor','К редактору','macros','outline',sideTask||sideDirty())}</section>
 ${connected()?`<div class="between wrap">${layerTabs()}<small>${fnHint||'Изменения записываются в исходные номера.'}</small></div>
 ${speedPanel()}
 ${empty?banner('Память макросов пуста. В редакторе выберите «ЛКМ» или «Пробел» и сохраните макрос.'):''}`:
 banner('Подключите мышь по USB или через приёмник.',true)}
 </div>`;
}
function switchMacroView(quick){
 if(page!=='macros'||quick===mcSpeedView||sideTask||sideDirty()||confirmFn)return;
 if(quick){
   if(!connected()||driver||sideBlocked())return;
   const assigned=n=>sideKeys.filter(k=>dev[bankField(n)]?.[k]?.startsWith('macro:')).length;
   if(!fnReady())buttonLayer=0;
   else if(assigned(1-buttonLayer)>assigned(buttonLayer))buttonLayer=1-buttonLayer;
   pickingSlot=false;
 }
 clearSides();mcSpeedView=quick;render(true);
 if(!quick)requestBank();
}
function macros(){
 if(mcSpeedView)return mcSpeedPanel();
 return `${driver?banner(driverMsg,true,btn('refresh','Проверить','refresh','outline',busy)):!connected()?banner('Редактор доступен. Для записи нужна R5 Ultra по USB или через приёмник.',true):''}
 <div id="mcBody" class="stack">${mcSpeedHeader()}${hsPanel572()}${memoryStrip()}${mcSlotGrid()}
 ${mcWarning?banner(esc(mcWarning),true):mcResult?`<div class="mcResult row">${I('check',16)}${esc(mcResult)}</div>`:''}
 <div class="mGrid">${sequencePanel()}<div class="psLaunch"${psLibrary?' inert':''}>${macroPanel()}</div></div></div>
 <div class="small row mini">${I('info',15)}Нажатия воспроизводит мышь. Для работы привязанных макросов PRO можно закрыть.</div>`;
}
function afterMacroRender(){
 if($('.mcRail')){$('.mcRail').scrollLeft=timeOffset;updateTlNav()}
 if($('#stepList'))$('#stepList').scrollTop=mcScroll;
 updateMacroStatus();
}
function updateMacroStatus(){
 const wrap=$('#mcBody');if(!wrap||page!=='macros')return;
 if(mcSpeedView){
   // A poll can finish after this view opens. Retry the pending read then.
   if(!busy&&!sideTask&&!sideRows&&!sideError){
     readSides();
     if(sideTask||sideRows){render();return}
   }
   sideStatus();return;
 }
 wrap.inert=!!(macroTask||sideTask);wrap.classList.toggle('waiting',wrap.inert);
 if(!busy&&!macroTask){
   const put=$('[data-a=mc-put]'),del=$('[data-a=mc-delete]');
   if(put)put.disabled=mcPutDisabled();
   if(del)del.disabled=disabled()||!mcRead?.token||!Array.isArray(mcRead?.links)||!!mcRead.links.length||macroDirty()||!mcRead.editable;
   for(const e of $$('[data-a^="mc-detach:"]'))e.disabled=disabled()||edits();
   if($('[data-a=mc-refresh]'))$('[data-a=mc-refresh]').disabled=!connected();
 }
}
function macroSelect(k,v){
 if(k==='mc-batchMode'){addOpt.scale=v==='fixed'?0:+v;$('#batchTime').style.display=addOpt.scale?'none':'flex';return}
 if(k==='mc-timing')mcTiming=v;
 if(k==='mc-button')mcButton=v==='none'?'':v;
 if(k==='mc-mode')mcMode=+v;
 if(k.startsWith('mc-add')){insertSelection(k,v);return}
 render();
}
function rememberMc(){
 mcUndo.push({data:clone(mcSteps),pos:mcPos});if(mcUndo.length>40)mcUndo.shift();mcRedo=[];
}
function scrollToStep(){
 const node=$('#stepList .active');if(!node)return;
 let b=$('#stepList'),d=node.getBoundingClientRect(),r=b.getBoundingClientRect();
 if(d.bottom>r.bottom)b.scrollTop+=d.bottom-r.bottom;
 if(d.top<r.top)b.scrollTop-=r.top-d.top;
 mcScroll=b.scrollTop;
}
function changeSteps(arr,at){
 if(arr.length>256)return toast('Редактор поддерживает 256 шагов. Сократите запись.',true);
 rememberMc();mcSteps=arr;mcPos=at;mcWarning=mcResult='';render();scrollToStep();
}
function spliceSteps(idx,n,...list){
 const arr=clone(mcSteps);arr.splice(idx,n,...list);
 changeSteps(arr,Math.min(arr.length-1,idx+Math.max(0,list.length-1)));
}
function moveMc(from,to){
 if(from<0||to<0||from>=mcSteps.length||to>=mcSteps.length||from===to)return;
 let arr=mcSteps.slice();arr.splice(to,0,arr.splice(from,1)[0]);changeSteps(arr,to);
}
function nextIndex(){return mcPos<0?mcSteps.length:mcPos+1}
function mcRestore(back){
 let src=back?mcUndo:mcRedo,dst=back?mcRedo:mcUndo;if(!src.length)return;
 dst.push({data:clone(mcSteps),pos:mcPos});let x=src.pop();mcSteps=x.data;mcPos=x.pos;mcWarning=mcResult='';render();scrollToStep();
}
function stageWrite(){
 if(psLibrary||!guard()||mcPutDisabled())return;
 const existing=loadedMacro();
 const q={guard:num()};
 if(mcRead){q.id=mcRead.id;q.token=mcRead.token}
 if(mcRead&&!existing){
   q.steps=clone(mcSteps);q.editToken=mcRead.editToken;
   const shared=mcRead.links.length>1;
   if(shared)q.sharedCount=mcRead.links.length;
   const warning=shared?`<p class="amber">Один общий макрос. Изменения затронут все назначения (${q.sharedCount}).</p>${mcAllLinks(mcRead.links)}`:'';
   const body=warning+`<p>Заменить шаги в макросе №${q.id} · ${mcRead.size} Б. Прежняя последовательность будет перезаписана. Назначения сохранятся.</p><p>Остановите повтор и отпустите кнопки. Дождитесь проверки записи.</p>`;
   return ask('Обновить макрос №'+q.id+'?',body,shared?'Обновить все назначения':'Сохранить в №'+q.id,()=>{
      if(guard()&&num()===q.guard&&mcRead?.editToken===q.editToken&&!mcPutDisabled()&&same(q.steps,mcSteps))issueMemory('macroPut',q);
   });
 }
 if(!mcRead){q.steps=clone(mcSteps);q.create=true}
 const pulse=psDetect(mcSteps);
 let text=existing?`Использовать №${q.id} без изменения его шагов.`:`Сохранить ${q.steps.length} шагов в свободном месте. Другие макросы останутся без изменений.`;
 if(pulse)text+=`</p><p><b>${psPulses[pulse.k][2]} · ${psFrequency(pulse.period)}</b><br>${pulse.hold} мс нажато · ${pulse.gap} мс пауза.`;
 if(mcButton){
   q.button=mcButton;q.mode=mcMode;q.repeat=mcMode===1?mcCount:1;q.previous=dev.buttons?.[mcButton];
   text+=`</p><p><b>Профиль ${q.guard} · ${mcDest[q.button]}</b><br>Заменить действие «${esc(labelKey(q.previous))}».<br>Запуск · ${q.mode===1?q.repeat===1?'один раз':'серия × '+q.repeat:mcModes[q.mode].toLowerCase()}.`;
   if(q.mode===3)text+=' Для остановки повторно нажмите эту кнопку.';
   if(mcSteps.some(x=>x.kind==='mouse'&&x.code===({middle:3,back:4,forward:5})[mcButton]))return toast('Выберите запуск с кнопки, которую макрос не нажимает.',true);
   if(q.previous==='custom')return toast('У кнопки нестандартное действие. Выберите другую кнопку.',true);
 }else text+=' Кнопки сохранят текущие назначения. Режим повтора не записывается.';
 ask(existing?'Изменить назначение?':'Записать в память R5 Ultra?',`<p>${text}</p><p>Дождитесь проверки перед отключением мыши.</p>`,existing?'Назначить':'Записать',()=>{if(guard()&&num()===q.guard)issueMemory('macroPut',q)});
}
function removeMacro(){
 if(!guard()||!mcRead?.token||macroDirty())return;
 const q={guard:num(),delete:mcRead.id,token:mcRead.token};
 ask('Удалить макрос №'+q.delete+'?',`<p>После удаления восстановить последовательность можно только из файла. Перед удалением будут проверены назначения всех трёх профилей.</p>`,'Удалить с мыши',()=>{if(guard())issueMemory('macroDelete',q)});
}
function unbindMacro(k,layer=0){
 if(!guard()||edits())return;
 const field=bankField(layer),old=dev[field]?.[k],id=dev.profile,b={back:'back',middle:'middle',forward:'forward',dpi:'dpiUp'}[k];
 if(!b||!old?.startsWith('macro:'))return;
 ask('Снять назначение?',`<p>В профиле ${id} кнопка «${layer?'Fn + ':''}${btnNames[k]}» вернётся к действию «${labelKey(b)}». Сам макрос останется в памяти.</p>`,'Снять',()=>{if(guard()&&dev.profile===id&&old===dev[field]?.[k])write({[field]:{[k]:b}},id)});
}
function macroAction(a){
 let [op,arg]=a.slice(3).split(':'),i=+arg;
 if(op==='stopRec'){finishRecording();return}
 if(recSession||macroTask||busy==='write'||sideTask)return;
 if(op==='editor'||op==='speeds')return switchMacroView(op==='speeds');
 if(mcSpeedView)return;
 switch(op){
 case 'memory':slotGrid=!slotGrid;render();break;
 case 'pan':{
   const rail=$('.mcRail');if(rail)rail.scrollLeft+=i*Math.max(100,rail.clientWidth*.8);
   break;
 }
 case 'timeline':timelineOpen=!timelineOpen;render();break;
 case 'optimize':mcOptimize();break;
 case 'new':replaceDraft(()=>{resetEditor();mcButton='';mcMode=mcCount=1;render()});break;
 case 'refresh':requestBank(true);break;
 case 'open':if(!deviceAccess571())return;replaceDraft(()=>{if(!issueMemory('macroOpen',{id:i}))toast('Дождитесь окончания чтения.',true);else {mcButton='';mcMode=mcCount=1}});break;
 case 'put':stageWrite();break;
 case 'delete':removeMacro();break;
 case 'detach':unbindMacro(arg);break;
 case 'detachFn':unbindMacro(arg,1);break;
 case 'export':post('macroExport',{steps:mcSteps});break;
 case 'import':post('macroImport');break;
 case 'lib':psLibrary=!psLibrary;render();break;
 case 'group':if(Object.hasOwn(psGroups,arg)){psGroup=arg;render()}break;
 case 'pulse':if(Object.hasOwn(psPulses,arg)){psKey=arg;render()}break;
 case 'rate':psChangeRate(i);break;
 case 'createPulse':psLoad();break;
 case 'template':psLoad(arg);break;
 case 'count':mcMode=1;mcCount=mcNum(i,1,255);render();break;
 case 'revert':if(mcRead&&macroDirty())changeSteps(clone(mcSource),-1);break;
 case 'insert':askInsert(-1);break;
 case 'edit':askInsert(i);break;
 case 'delay':spliceSteps(nextIndex(),0,delay(mcDelay));break;
 case 'batch':askBatch();break;
 case 'clear':changeSteps([],-1);break;
 case 'record':startRecording();break;
 case 'undo':case 'redo':mcRestore(op==='undo');break;
 case 'up':case 'down':moveMc(i,i+(op==='up'?-1:1));break;
 case 'dup':spliceSteps(i+1,0,clone(mcSteps[i]));break;
 case 'remove':spliceSteps(i,1);break;
 }
}


let addOpt={};
const mcNum=(v,lo,hi)=>Math.min(hi,Math.max(lo,Math.round(Number(v)||lo)));
function askInsert(i){
 const s=mcSteps[i];
 addOpt={kind:s?.kind||'key',code:s?.code||4,act:s?s.down?'down':'up':'tap',delay:s?.kind==='delay'?s.code:mcDelay};
 ask(s?'Изменить шаг '+(i+1):'Вставить шаг '+(nextIndex()+1),'<div id="insertMenu" class="stack"></div>',s?'Изменить':'Добавить',()=>{
   const {kind,code,act}=addOpt;
   let list=kind==='delay'?[delay(addOpt.delay)]:kind==='wheel'?[step(kind,code)]:act==='tap'?tap(kind,code):[step(kind,code,act==='down')];
   spliceSteps(s?i:nextIndex(),s?1:0,...list);
 });
 showInsert();
}
function insertSelection(k,v){
 if(k==='mc-addKind'){addOpt.kind=v;addOpt.code=v==='key'?4:1;addOpt.act='tap'}
 if(k==='mc-addCode')addOpt.code=+v;
 if(k==='mc-addAct')addOpt.act=v;
 showInsert();
}
function showInsert(){
 const o=addOpt,a=o.kind==='delay',b=o.kind==='wheel';
 $('#insertMenu').innerHTML=`<label class="control">Событие${select('mc-addKind',{key:'Клавиатура',mouse:'Кнопка мыши',wheel:'Прокрутка',delay:'Пауза'},o.kind)}</label>
 ${a?`<label class="between">Пауза, мс<input type="number" id="mcAddTime" min="1" max="60000" value="${o.delay}"></label>`:`<label class="control">${b?'Направление':o.kind==='key'?'Клавиша':'Кнопка'}${select('mc-addCode',b?{'1':'Вверх','-1':'Вниз'}:o.kind==='key'?mk:mm,o.code)}</label>`}
 ${a||b?'':`<label class="control">Действие${select('mc-addAct',{tap:'Нажать и отпустить через 45 мс',down:'Нажать',up:'Отпустить'},o.act)}</label>`}`;
}
function askBatch(){
 addOpt={delay:mcDelay,scale:0};
 ask('Паузы во всём макросе',`<p>Изменения попадут в черновик. Их можно отменить до записи.</p>
 <label class="control">Длительность пауз${select('mc-batchMode',{fixed:'Установить одинаковые','0.5':'Сократить вдвое','0.8':'Сократить на 20%','1.25':'Увеличить на 25%','2':'Увеличить вдвое'},'fixed')}</label>
 <label class="between" id="batchTime">Пауза, мс<input type="number" id="mcAddTime" value="${mcDelay}" min="1" max="60000"></label>`,'Изменить',()=>{
   const next=mcSteps.map(x=>x.kind==='delay'?delay(addOpt.scale?Math.max(1,Math.round(x.code*addOpt.scale)):addOpt.delay):x);
   if(next.reduce((v,s)=>s.kind==='delay'?v+s.code:v,0)>60000)return toast('Общее время пауз превышает 60 секунд.',true);
   changeSteps(next,mcPos);
 });
}
let dragStep=-1;
document.addEventListener('dragstart',e=>{
 const it=e.target.closest('[data-step]');if(!it)return;
 if(e.target.matches('button,input,svg'))return e.preventDefault();
 dragStep=+it.dataset.step;e.dataTransfer.setData('text/plain',String(dragStep));e.dataTransfer.effectAllowed='move';
});
document.addEventListener('dragover',e=>{if(dragStep>=0&&e.target.closest('[data-step]'))e.preventDefault()});
document.addEventListener('dragend',()=>dragStep=-1);
document.addEventListener('drop',e=>{
 e.preventDefault();const el=e.target.closest('[data-step]');if(!el||dragStep<0)return;
 const from=dragStep;dragStep=-1;moveMc(from,+el.dataset.step);
});
document.addEventListener('click',e=>{
 const el=e.target.closest('[data-step]');if(!el||e.target.closest('button,input'))return;
 selectTimeline(+el.dataset.step,false);
});
document.addEventListener('scroll',e=>{if(e.target.id==='stepList')mcScroll=e.target.scrollTop},true);
document.addEventListener('input',e=>{
 const t=e.target;
 if(t.id==='psSpeed')psPreview(psRateAt(+t.value));
 if(t.id==='mcCount')$$('.psCounts button').forEach(b=>b.setAttribute('aria-pressed',String(+b.dataset.a.split(':')[1]===+t.value)));
});
document.addEventListener('change',e=>{
 const t=e.target;
 if(t.id==='psSpeed')psChangeRate(psRateAt(+t.value));
 if(t.id==='mcCount'){
    t.value=mcCount=mcNum(t.value,1,255);
    $$('.psCounts button').forEach(b=>b.setAttribute('aria-pressed',String(+b.dataset.a.split(':')[1]===mcCount)));
 }
 if(t.id==='mcDelay')t.value=mcDelay=mcNum(t.value,1,60000);
 if(t.id==='mcAddTime')t.value=addOpt.delay=mcNum(t.value,1,60000);
 if(t.matches('[data-time]')){
   const i=+t.dataset.time,v=mcNum(t.value,1,60000);t.value=v;
   if(mcSteps[i]?.code!==v){
     rememberMc();mcSteps[i]=delay(v);mcPos=i;mcWarning=mcResult='';notifyEdit();
     // Let the next button click finish before replacing the list.
     setTimeout(()=>{if(page==='macros'&&!recSession&&!macroTask&&!confirmFn)render()},160);
   }
 }
});
const keyUsages={
 ...Object.fromEntries(Array.from('ABCDEFGHIJKLMNOPQRSTUVWXYZ').map((v,i)=>['Key'+v,4+i])),
 ...Object.fromEntries(Array.from('1234567890').map((v,i)=>['Digit'+v,30+i])),
 ...Object.fromEntries(Array.from({length:12},(_,i)=>['F'+(i+1),58+i])),
 ...Object.fromEntries(Array.from({length:9},(_,i)=>['Numpad'+(i+1),89+i])),
 Enter:40,Backspace:42,Tab:43,Space:44,Minus:45,Equal:46,BracketLeft:47,BracketRight:48,Backslash:49,Semicolon:51,Quote:52,Backquote:53,Comma:54,Period:55,Slash:56,CapsLock:57,PrintScreen:70,ScrollLock:71,Pause:72,Insert:73,Home:74,PageUp:75,Delete:76,End:77,PageDown:78,ArrowRight:79,ArrowLeft:80,ArrowDown:81,ArrowUp:82,NumLock:83,NumpadDivide:84,NumpadMultiply:85,NumpadSubtract:86,NumpadAdd:87,NumpadEnter:88,Numpad0:98,NumpadDecimal:99,
 ControlLeft:224,ShiftLeft:225,AltLeft:226,MetaLeft:227,ControlRight:228,ShiftRight:229,AltRight:230,MetaRight:231
};
function startRecording(){
 if(busy||recordingActive()||confirmFn||mcSteps.length>=255)return toast('Дождитесь чтения или освободите место в редакторе.',true);
 recSession={keys:new Map(),events:[],last:0,total:mcStats().duration,at:nextIndex(),mouse:0};notifyEdit();post('recording',true);
 $('#modal').innerHTML=`<div class="dialogShade"><div class="dialog panel stack" role="dialog" aria-modal="true" aria-label="Запись нажатий">
 <div class="between">${heading('record','Запись нажатий')}<span class="draft" id="recCount">0 шагов</span></div>
 <p>Клавиши записываются только в этой области. Щёлкайте или прокручивайте внутри неё. Не вводите пароли.</p>
 <div tabindex="0" id="capture"><div class="redDot"></div><b>Нажимайте клавиши или кнопки</b><div id="recent" class="row wrap"></div></div>
 <p class="small">Esc или потеря фокуса завершит запись. Системные сочетания могут перехватываться Windows.</p>
 <div class="row buttons">${btn('mc-stopRec','Завершить','stop','primary')}</div></div></div>`;
 const area=$('#capture');
 area.addEventListener('keydown',e=>{
   e.preventDefault();e.stopPropagation();
   if(e.code==='Escape'){finishRecording();return}
   if(!e.repeat&&keyUsages[e.code])captureEvent('key',keyUsages[e.code],true);
 });
 area.addEventListener('keyup',e=>{e.preventDefault();e.stopPropagation();if(keyUsages[e.code])captureEvent('key',keyUsages[e.code],false)});
 for(const name of ['pointerdown','pointerup'])area.addEventListener(name,e=>{
    e.preventDefault();e.stopPropagation();
    if(e.pointerType!=='mouse'||e.button<0||e.button>4)return;
    if(name==='pointerdown')area.setPointerCapture(e.pointerId);
    captureEvent('mouse',[1,3,2,4,5][e.button],name==='pointerdown');
 });
 for(const evt of ['auxclick','contextmenu','mousedown'])area.addEventListener(evt,e=>e.preventDefault());
 area.addEventListener('wheel',e=>{e.preventDefault();if(e.deltaY)captureEvent('wheel',Math.sign(-e.deltaY),false)},{passive:false});
 area.addEventListener('blur',finishRecording,{once:true});area.focus();
}
function recordingActive(){return recSession!==null}
function captureEvent(kind,code,down){
 const r=recSession;if(!r)return;
 const idx=kind+code,isWheel=kind==='wheel';
 if(!isWheel&&(r.keys.has(idx)===down||kind==='mouse'&&down&&r.mouse))return;
 let now=performance.now(),dt=r.last?(mcTiming==='real'?Math.max(1,Math.round(now-r.last)):mcTiming==='fixed'?mcDelay:0):0;
 const space=mcSteps.length+r.events.length+(dt?1:0)+1+r.keys.size+(isWheel?0:down?1:-1);
 if(dt+r.total>60000||space>256){
   finishRecording();return toast('Лимит редактора. Проверьте записанные шаги.',true)
 }
 if(!isWheel){
    if(down)r.keys.set(idx,{kind,code});else r.keys.delete(idx);
    if(kind==='mouse')r.mouse=down?code:0;
 }
 if(dt)r.events.push(delay(dt));r.total+=dt;r.last=now;
 r.events.push(step(kind,code,down));
 $('#recCount').textContent=r.events.length+' / 256';
 $('#recent').innerHTML=r.events.filter(x=>x.kind!=='delay').slice(-5).map(x=>`<kbd>${esc(mcValue(x))} ${x.kind==='wheel'?'':x.down?'↓':'↑'}</kbd>`).join('');
}
function finishRecording(){
 const r=recSession;if(!r)return;
 recSession=null;post('recording',false);
 for(const x of [...r.keys.values()].reverse())r.events.push(step(x.kind,x.code));
 cancel();if(r.events.length)spliceSteps(r.at,0,...r.events);else notifyEdit();
 if(r.keys.size)toast('Для зажатых клавиш добавлено отпускание. Проверьте шаги.');
}
window.addEventListener('blur',finishRecording);
document.addEventListener('visibilitychange',()=>{if(document.hidden)finishRecording()});

