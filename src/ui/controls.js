
const actions={middle:'Средняя кнопка',back:'Назад',forward:'Вперёд',dpiUp:'Следующий DPI',dpiDown:'Предыдущий DPI',scrollUp:'Прокрутка вверх',scrollDown:'Прокрутка вниз',volUp:'Громче',volDown:'Тише',mute:'Вкл./выкл. звук',play:'Пуск / пауза',next:'Следующий трек',prev:'Предыдущий трек',copy:'Копировать',cut:'Вырезать',paste:'Вставить',left:'Левая кнопка',right:'Правая кнопка',off:'Отключить',key:'Сочетание клавиш'};
Object.assign(actions,{dblLeft:'Двойной щелчок ЛКМ',lock:'Фиксация DPI',mediaPlayer:'Медиаплеер',mediaStop:'Стоп',calc:'Калькулятор',computer:'Этот компьютер',homepage:'Домашняя страница',mail:'Почта',brightPlus:'Яркость +',brightMinus:'Яркость −'});
const btnNames={left:'Левая',right:'Правая',middle:'Колесо',back:'Назад',forward:'Вперёд',dpi:'Кнопка DPI',wheelUp:'Колесо вверх',wheelDown:'Колесо вниз'};
const changeable=['middle','back','forward','dpi'],mods={0:'Без модификатора',1:'Ctrl',2:'Shift',4:'Alt',8:'Win'},keys={...Object.fromEntries(Array.from('ABCDEFGHIJKLMNOPQRSTUVWXYZ1234567890').map((v,i)=>[i+4,v])),40:'Enter',41:'Esc',42:'Backspace',43:'Tab',44:'Пробел',45:'−',46:'=',47:'[',48:']',49:'\\',51:';',52:"'",53:'`',54:',',55:'.',56:'/',57:'Caps Lock',...Object.fromEntries(Array.from({length:12},(_,i)=>[58+i,'F'+(i+1)])),70:'Print Screen',71:'Scroll Lock',72:'Pause',73:'Insert',74:'Home',75:'Page Up',76:'Delete',77:'End',78:'Page Down',79:'→',80:'←',81:'↓',82:'↑',83:'Num Lock'};
Object.assign(keys,{84:'Num /',85:'Num ×',86:'Num −',87:'Num +',88:'Num Enter',...Object.fromEntries(Array.from({length:9},(_,i)=>[89+i,'Num '+(i+1)])),98:'Num 0',99:'Num .',100:'ISO 102',101:'Меню'});
changeable.push('wheelUp','wheelDown');
const labelKey=s=>{if(!s)return 'Нет данных';if(s.startsWith('macro:'))return 'Макрос №'+s.split(':')[1];if(s.startsWith('lock:'))return 'Фиксация '+s.split(':')[1]+' DPI';if(s.startsWith('key:')){let [,m,k]=s.split(':');return (m==='0'?'':mods[m]+' + ')+(keys[k]||'HID '+k)}return actions[s]||'Другое назначение'};
const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b),val=k=>drawer[k]??dev[k];
// One independent draft per layer. The selected layer also determines which side slots are read.
let buttonLayer=0,pickingSlot=false;
const bankField=(layer=buttonLayer)=>layer?'fnButtons':'buttons';
const fnReady=()=>!!dev.fnButtons&&Object.keys(btnNames).every(k=>typeof dev.fnButtons[k]==='string');
const binding=(k,layer=buttonLayer)=>drawer[bankField(layer)]?.[k]??dev[bankField(layer)]?.[k];
const fnSources=()=>changeable.filter(k=>binding(k,0)==='fn');
const fnSwitches={profileNext:'Следующий профиль ↻',profilePrev:'Предыдущий профиль ↺',rateNext:'Частота опроса ↻'};
const layerActions={fn:'Fn · удерживать',...fnSwitches};
Object.assign(actions,layerActions);
const layerLabel=()=>buttonLayer?'Fn':'Основной';
const defaultClick={middle:'middle',back:'back',forward:'forward',dpi:'dpiUp',wheelUp:'scrollUp',wheelDown:'scrollDown'};
const physical=k=>['middle','back','forward','dpi'].includes(k);
function setLayer(n,key=editButton){
 if(sideWait()||sideTask||macroTask||busy==='write')return toast('Сначала завершите настройку повторов.',true);
 if(n&&!fnReady())return toast('Не удалось прочитать второй слой.',true);
 pickingSlot=false;editButton=key;
 const changed=n!==buttonLayer;
 if(changed){buttonLayer=n;clearSides()}
 render();
 if(changed)window.proMotion?.layer(n);
}
function layerTabs(){
 return `<div class="layerTabs" role="group" aria-label="Слой назначений">${[0,1].map(n=>`<button data-a="layer:${n}" aria-pressed="${n===buttonLayer}"${off(sideWait()||sideTask||busy==='write'||(n&&!fnReady()))}>${n?'<strong>Fn</strong> HYPER SHIFT':'Основной'}${drawer[bankField(n)]?'<i aria-label="Изменён"></i>':''}</button>`).join('')}</div>`;
}
function layerIntro(){
 const source=fnSources(),change=source.some(k=>drawer.buttons?.[k]==='fn');
 const tagged=source.filter(k=>binding(k,1)==='off');
 if(tagged.length)return `<div class="layerInfo"><div class="between"><b>HYPERSHIFT</b><small>${edits()?'Черновик':'Fn + Отключить'}</small></div><p>${esc(tagged.map(k=>mapNames40[k]).join(', '))} · в HS1 и HS2 нажатие переключает слои. На штатной прошивке и Dorsal A удерживайте Fn.</p></div>`;
 const info=source.length?'Удерживайте '+source.map(k=>'«'+mapNames40[k]+'»').join(' или ')+', затем нажмите нужную кнопку или прокрутите колесо.':'Назначьте Fn на основном слое. Она заменит обычное нажатие выбранной кнопки.';
 return `<div class="layerInfo"><div class="between"><b>HYPER SHIFT</b><small>${fnReady()?source.length?change?'Черновик':'Fn назначена':'Fn не назначена':'Нет данных Fn'}</small></div>
 <p>${fnReady()?info:'Второй слой не прочитан. Обновите показания мыши.'}</p>
 ${!sideRows?.some(sideEnabled)&&moveControl()?moveControl():!source.length&&fnReady()&&!canShiftSides()?btn('fnSetup','Выбрать кнопку Fn','edit','outline',!!sideTask||sideWait()):''}</div>`;
}
function canShiftSides(){
 const keys=fnSources();
 return fnReady()&&(!keys.length?(dev.buttons?.dpi==='dpiUp'||dev.buttons?.middle==='middle'):keys.length===1&&['dpi','middle'].includes(keys[0]))&&
    sideKeys.every(k=>dev.buttons[k]?.startsWith('macro:')&&dev.fnButtons[k]===k);
}
function canReturnSides(){
 return fnReady()&&sideKeys.every(k=>dev.fnButtons[k]?.startsWith('macro:')&&dev.buttons[k]===k);
}
function moveControl(){
 if(!fnReady()||edits())return '';
 const off=!!busy||sideWait()||!!sideTask||macroDirty()||!!driver;
 if(canShiftSides())return btn('shiftSides','Перенести повторы на Fn','next','link',off);
 if(canReturnSides())return btn('returnSides','Вернуть повторы на основной','next','link',off);
 return '';
}
function shiftSides(reverse=false){
 if(busy||driver||edits()||macroDirty()||sideTask||sideWait()||!(reverse?canReturnSides():canShiftSides()))return;
 const existing=fnSources()[0],index=num(),before=JSON.stringify([dev.buttons,dev.fnButtons]);
 const sources=['dpi','middle'].filter(k=>dev.buttons[k]===defaultClick[k]);
 let src=existing||sources[0];
 const current=reverse?dev.fnButtons:dev.buttons;
 const intro=reverse?'Повторы будут запускаться обычным нажатием боковых кнопок. На слое Fn вернутся «Вперёд» и «Назад». Остальные назначения сохранятся.':'Боковые кнопки получат действия «Вперёд» и «Назад». Для повтора сначала зажмите Fn, затем нужную боковую.';
 const choice=reverse?'':existing?`<p>Кнопка Fn · ${btnNames[existing]}</p>`:
   `<label class="stack mini"><b>Что удерживать для Fn</b><select id="shiftModifier" aria-label="Кнопка Fn">${sources.map(k=>`<option value="${k}">${k==='dpi'?'Кнопка DPI · заменит переключение DPI':'Нажатие колеса · заменит средний клик'}</option>`).join('')}</select></label>`;
 ask(reverse?'Вернуть повторы на основной слой?':'Перенести повторы на Fn?',`<p>Профиль ${index} · ${intro}</p>${choice}
 ${sideKeys.map(k=>`<div class="between"><b>${reverse?sideName[k]:'Fn + '+sideName[k].toLowerCase()}</b><span>${esc(labelKey(current[k]))}</span></div>`).join('')}
 <p>Номера и режимы не изменятся. Проверьте черновик перед записью.</p>`,'В черновик',()=>{
  if(!connected()||index!==num()||busy||edits()||sideTask||sideWait()||driver||before!==JSON.stringify([dev.buttons,dev.fnButtons]))return toast('Данные изменились. Обновите показания.',true);
  if(!reverse)setBinding(src,'fn',0);
  for(const k of sideKeys){setBinding(k,current[k],reverse?0:1);setBinding(k,k,reverse?1:0)}
  setLayer(reverse?0:1,'forward');
 });
 $('#shiftModifier')?.addEventListener('change',e=>{if(sources.includes(e.target.value))src=e.target.value});
}
function layerMacro(v){
 const old=v?.startsWith('macro:'),[,id,mode,count]=old?v.split(':'):[],options={none:'Выберите номер…'};
 const lookup=bank?.profile==null||bank.profile===num()?bank:null;
 for(const item of lookup?.items||[]){
   const link=lookup.usage?.find(m=>m.id===item.id&&m.profile===num());
   options[item.id]='№'+item.id+' · '+item.size+' Б'+(link?' · '+(link.layer?'Fn + ':'')+(btnNames[link.button]||link.button):'');
 }
 if(old&&!options[id])options[id]='№'+id+' · текущий';
 return `<div class="slotAssign">
  <div class="between"><small>Номер в памяти мыши</small>${btn('slotRead',macroTask?'Чтение…':'Обновить','refresh','link',!!macroTask||!!busy||!!sideTask)}</div>
  ${select('slotNumber',options,id??'none',!!macroTask||!lookup?.items?.length)}
  ${old?`<div class="row mini">${select('slotMode',{1:'Серия · циклы',2:'Пока удерживаю',3:'До второго нажатия'},mode)}${mode==='1'?`<input id="slotCount" type="number" aria-label="Число циклов" min="1" max="255" value="${count}">`:''}</div>`:''}
  <small>${bankError?esc(bankError):!lookup?.items?.length&&!macroTask?'Нажмите «Обновить», чтобы прочитать сохранённые номера.':'Назначение использует существующий номер без копии.'}${mode==='3'?' Для остановки повторите то же сочетание.':mode==='1'?' Один цикл TURBO MAX даёт два нажатия.':''}</small>
  ${!old?btn('slotCancel','Отмена','','link'):''}
 </div>`;
}
function slotPick(){
 if((!bank||bank.profile!==num())&&!deviceAccess571()){render();return}
 if(!physical(editButton)||sideTask||sideWait()||busy||macroTask){render();return toast('Дождитесь окончания чтения.',true)}
 pickingSlot=true;
 if(!bank||bank.profile!==num())issueMemory('macroList');
 render();
}
function slotChange(k,value){
 const v=binding(editButton),parts=v?.split(':');
 if(!physical(editButton)||!connected()||macroTask||sideWait())return;
 if(k==='slotNumber'){
  if(value==='none'){pickingSlot=false;render();return}
  if(!bank?.items?.some(x=>x.id===+value)||bank.profile!=null&&bank.profile!==num())return;
  const prior=[v,binding(editButton,1-buttonLayer),dev[bankField()]?.[editButton]].find(x=>x?.startsWith('macro:'+value+':'));
  setBinding(editButton,prior||'macro:'+value+':1:1');
 }else if(parts?.[0]==='macro'){
   const mode=k==='slotMode'?+value:+parts[2],repeat=mode===1?(k==='slotCount'?Math.min(255,Math.max(1,Math.round(Number(value)||1))):+parts[3]):1;
   if([1,2,3].includes(mode))setBinding(editButton,'macro:'+parts[1]+':'+mode+':'+repeat);
 }
 pickingSlot=false;render();
}

const fields={dpi:'Уровни DPI · X',dpiY:'Уровни DPI · Y',stage:'Активный уровень',hz:'Частота опроса',debounce:'Фильтр дребезга',sleep:'Сон',lod:'Высота отрыва',sync:'Motion Sync',angle:'Выпрямление линий',ripple:'Сглаживание',buttons:'Основной слой',fnButtons:'Слой Fn'};
function edits(){return Object.keys(drawer).length>0}
let editingNow=false;
let editingLight=false;
function notifyEdit(){
 if(editingLight!==!!rxLights){editingLight=!!rxLights;if(native)post('editingLight',editingLight)}
 let dirty=sideDirty()||edits()||macroDirty()||!!recSession;if(editingNow!==dirty){editingNow=dirty;if(native)post('editing',editingNow)}}
function discard(){pickingSlot=false;axisOpen=false;drawer={};slot=null;stagePos=Math.max(0,(dev.stage||1)-1);notifyEdit()}
function setField(k,v){
 if(!connected()){toast('Сначала подключите мышь.',true);return}
 if(!edits())slot=dev.profile;
 if(same(dev[k],v))delete drawer[k];else drawer[k]=v;
 if(!edits())slot=null;
 notifyEdit();
}
function setBinding(k,v,layer=buttonLayer,draft=drawer){
 if(!connected()||!changeable.includes(k)||!dev[bankField(layer)]?.[k])return;
 const field=bankField(layer),updates={...draft[field]};
 if(dev[field][k]===v)delete updates[k];else updates[k]=v;
 // A detached draft is scoped to the HS1 dialog. Cancel never changes the editor.
 if(draft!==drawer){
   if(Object.keys(updates).length)draft[field]=updates;else delete draft[field];
   return;
 }
 if(Object.keys(updates).length)setField(field,updates);else delete drawer[field];
 if(!edits())slot=null;
 notifyEdit();
}
const driverMsg='Для записи закройте штатную программу DriverCore через значок в трее и обновите данные.';
function configTop(){
 if(!connected())return banner(esc(dev.error||'Подключите R5 Ultra по USB или через приёмник 2,4 ГГц.'),true,btn('refresh','Обновить','refresh','outline',busy));
 return `<div class="between configTop"><div class="row profileLabel">${I('profiles',18,'lime')}<b class="truncate">${num()} · ${activeName()}</b>${page==='buttons'?'':'<span class="muted">/　Настройки мыши</span>'}</div>${page==='buttons'?layerTabs():''}${goBtn('storage','Полная копия','storage')}</div>`+(driver?banner(driverMsg,true,btn('refresh','Обновить','refresh','outline',busy)):'');
}
function footer(){
 return `<div id="saveBar" class="between sticky"${page==='buttons'&&!edits()?' hidden':''}><p>${edits()?`Изменения для профиля ${slot} · ${Object.keys(drawer).map(k=>fields[k]).join(', ')}`:connected()?'Настройки считаны с мыши.':'Данные недоступны.'}</p><div class="row mini">${btn('discard','Отменить','','quiet',!edits()||busy==='write')}${btn('apply',page==='buttons'?'Сохранить в мышь':'Применить','check','primary',!edits()||disabled())}</div></div>`;
}
function updateBar(){if(page==='sensor')paintTracking();if($('#saveBar'))$('#saveBar').outerHTML=footer()}
// The native bridge independently checks profile, connection, previous value
// and readback. Keep this setting out of presets and the legacy JSON archive.
let trackingValue=null,trackingPending=null,trackingSerial=0,trackingDue=false;
const trackingKey=()=>connected()?num()+'-'+(dev.wired?'usb':'radio'):'';
function trackingBlocked(){
 if(!connected()||!dev.ok)return 'Нет данных мыши.';
 if(driver)return 'Закройте DriverCore, затем обновите данные.';
 if(ledOwnsDevice571())return 'Сначала завершите управление подсветкой с ПК.';
 if(edits()||macroDirty()||sideDirty())return 'Сохраните или отмените правки перед переключением.';
 return '';
}
function trackingPanel(){
 const key=trackingKey(),data=trackingValue?.key===key?trackingValue:null;
 const unavailable=trackingBlocked(),pending=trackingPending;
 const title='Охота на акул',valid=typeof data?.enabled==='boolean';
 const label=valid?(data.enabled?'Включён':'Выключен')+' · профиль '+num():'';
 const note=unavailable||data?.error||'Соревновательный режим сенсора. Повышает расход заряда.';
 const status=pending?(pending.write?'Сверяю запись…':'Читаю режим…'):label;
 const control=valid?sw('trackingToggle',data.enabled,title,!!unavailable||!!pending||!!busy):
   btn('trackingRead',data?.error?'Повторить':'Считать','refresh','outline',!!unavailable||!!pending||!!busy);
 return setting(title,(status?'<strong class="'+(data?.enabled?'lime':'muted')+'">'+status+'</strong><br>':'')+esc(note),control);
}
function paintTracking(){
 const panel=$('#trackingMode');
 if(panel)panel.innerHTML=trackingPanel();
}
function requestTracking(write=false){
 if(page!=='sensor'||!native||trackingPending||trackingBlocked()||busy||confirmFn||test.active||recSession)return;
 const key=trackingKey(),enabled=trackingValue?.enabled;
 if(write&&(trackingValue?.key!==key||typeof enabled!=='boolean'))return;
 const request={id:++trackingSerial,profile:num(),wired:!!dev.wired};
 if(write){request.previous=enabled;request.enabled=!enabled}
 trackingPending={key,id:request.id,write,target:request.enabled};
 paintTracking();post(write?'trackSet':'trackRead',request);
}
function checkTracking(){
 if(page!=='sensor')return;
 paintTracking();
 if(!trackingDue||busy)return;
 trackingDue=false;
 if(trackingValue?.key!==trackingKey())requestTracking();
}
function toggleTracking(){
 const prior=trackingValue,key=trackingKey();
 if(!prior||prior.key!==key||typeof prior.enabled!=='boolean'||busy||trackingPending||trackingBlocked())return;
 const action=prior.enabled?'Выключить':'Включить';
 ask(action+' «Охоту на акул»?',
   '<p>Профиль '+num()+' · '+activeName()+'</p><p>Изменится только соревновательный режим сенсора. При включении расход заряда повышается. Макросы, DPI и частота опроса сохранятся.</p>',
   'Записать в мышь',()=>{
    if(page!=='sensor'||busy||trackingPending||key!==trackingKey()||trackingValue?.enabled!==prior.enabled||trackingBlocked())
      return toast('Данные изменились. Обновите состояние режима.',true);
    requestTracking(true);
   });
}
function trackingReply(d){
 const task=trackingPending;
 if(!task||task.id!==d?.id)return;
 trackingPending=null;
 if(task.key!==trackingKey()){trackingValue=null;paintTracking();return}
 const r=d.result;
 const valid=r?.ok===true&&r.profile===num()&&r.wired===!!dev.wired&&typeof r.trackMode==='boolean'&&
   (!task.write||(r.changed===true&&r.trackMode===task.target));
 trackingValue=valid?{key:task.key,enabled:r.trackMode}:{key:task.key,error:r?.error||'Режим не подтверждён мышью.'};
 paintTracking();
 if(task.write)toast(valid?'R5 подтвердила режим «Охота на акул» · '+(r.trackMode?'включён':'выключен'):trackingValue.error,!valid);
}
function sensor(){
 const d=val('dpi')||[],st=val('stage'),hz=val('hz'),sl=val('sleep');
 stagePos=Math.max(0,Math.min((st||1)-1,d.length-1));
 const sleepers=Object.fromEntries([...new Set([15,30,60,120,180,300,360,600,900,1200,1800,65535,...(sl?[sl]:[])])].sort((a,b)=>a-b).map(n=>[n,n===65535?'Не засыпать':n%60===0?n/60+' мин':n+' с']));
 const options=(k,list,v)=>`<div class="options">${list.map(n=>`<button data-a="field:${k}:${n}" class="${check(n===v)}"${off(v==null)}>${fmt(n)}</button>`).join('')}</div>`;
 const booleans=[['sync','Motion Sync','Синхронизация данных сенсора и USB.'],['angle','Выпрямление линий','Коррекция небольших отклонений траектории.'],['ripple','Сглаживание','Подавление дрожания при высоком DPI.']];
 return `${configTop()}<div class="split"><div class="stack"><section class="panel stack">
 <div class="between">${heading('sensor','Уровни DPI')}<div class="row mini">${btn('removeStage','','min','outline',d.length<=1||!st)}${btn('addStage','','plus','outline',d.length>=6||!st)}</div></div>
 <div class="options stage">${d.length?d.map((v,i)=>`<button class="${check(st===i+1)}" data-a="stage:${i+1}"${off(!st)}><small>${val('dpiColors')?`<i class="swatch" style="--sw:${hexColor(val('dpiColors')[i])}"></i>`:''} 0${i+1}</small><span id="s${i+1}">${v}</span></button>`).join(''):'<span class="muted">Уровни не считаны</span>'}</div>
 <div class="between"><div><h3>Активный уровень ${fmt(st)}</h3><small>Шаг 50 DPI · от 50 до 42 000</small></div><input id="dpiNumber" type="number" step="50" min="50" max="42000" value="${d[stagePos]??''}" aria-label="Значение DPI"${off(!st)}></div>
 <input id="dpiSlider" type="range" min="50" max="42000" step="50" value="${d[stagePos]||50}" aria-label="Регулировка DPI"${off(!st)}>
 ${axisControls()}
 ${palette()}
 <div class="between wrap dpiGuard"><span>${d.length===1?'Одна ступень DPI':'Защита от смены DPI'}</span>${btn('gear:fixed',d.length===1?'Активна':'Оставить '+(fmt(d[stagePos]))+' DPI','lock','link',d.length<=1||!st||edits())}</div>
 </section>
 <section class="panel stack"><div class="between">${heading('diag','Частота опроса')}<b class="lime">${fmt(hz)} Гц</b></div>${options('hz',rateList(),hz)}
 <p>${dev.wired?'По USB доступны частоты до 1000 Гц.':'Чем выше частота, тем больше расход заряда и нагрузка на процессор.'}</p></section></div>
 <section class="panel"><div class="between wrap">${heading('chip','Параметры сенсора')}${goBtn('calibrate','Калибровка','calibrate')}</div>
 ${setting('Высота отрыва, мм','',options('lod',dev.lod07?[.7,1,2]:[1,2],val('lod')))}
 ${setting('Фильтр дребезга','Задержка повторного нажатия.',select('debounce',Object.fromEntries(Array.from({length:16},(_,i)=>[i,i+' мс'])),val('debounce'),dev.debounce==null))}
 ${setting('Переход в сон','',select('sleep',sleepers,sl,sl==null))}
 <div id="trackingMode" aria-live="polite">${trackingPanel()}</div>
 ${booleans.map(([k,t,d])=>setting(t,d,sw('toggle:'+k,val(k),t,dev[k]==null))).join('')}
 ${setting('Индикатор приёмника',dev.wired?'Доступен через приёмник 2,4 ГГц.':val('receiverLed')==null?'Нет ответа приёмника.':'Настройка для этого профиля.',sw('toggle:receiverLed',val('receiverLed'),'Индикатор приёмника',val('receiverLed')==null||dev.wired))}</section></div>${footer()}`;
}

const mapNames40={...btnNames,left:'ЛКМ',right:'ПКМ',middle:'Нажатие колеса',forward:'Передняя',back:'Задняя'};
const mapLabel40=k=>Object.keys(btnNames).indexOf(k)+1;
function fullAction40(v){
 if(!v?.startsWith('macro:'))return labelKey(v);
 const [,,mode,count]=v.split(':');
 return labelKey(v)+' · '+({1:'циклы × '+count,2:'удержание',3:'переключатель'}[mode]||'другой режим');
}
function diff40(patch,hs=null){
 const row=(k,pre,post)=>`<div class="diffRow40" role="row"><span role="rowheader">${esc(k)}</span><span role="cell">${pre}</span><b role="cell">${post}</b></div>`,rows=[];
 for(const [k,v] of Object.entries(patch)){
  if(k==='buttons'||k==='fnButtons'){
   for(const [key,value] of Object.entries(v))if(dev[k]?.[key]!==value)rows.push(row((k==='fnButtons'?'Fn + ':'')+mapNames40[key],esc(fullAction40(dev[k]?.[key])),hs&&value==='fn'?'Fn':esc(fullAction40(value))));
  }else if(!same(dev[k],v)){
   const unit=({hz:' Гц',debounce:' мс',sleep:' с',lod:' мм'})[k]||'';
   const format=value=>value==null?'—':k==='sleep'&&value===65535?'Не засыпать':showValue(k,value)+unit;
   rows.push(row(fields[k],format(dev[k]),format(v)));
  }
 }
 return `<div class="diff40" role="table" aria-label="Сравнение настроек"><div class="diffRow40 diffHead40" role="row"><span role="columnheader">Настройка</span><span role="columnheader">Сейчас</span><b role="columnheader">После записи</b></div>${rows.join('')}</div>`;
}
const presets40={
 fnLatch:['Пара профилей','Переход между профилями','fnPair52'],
 universalFn:['Универсальная Fn','Повторы, звук и профили','profiles'],
 smartWheel:['Smart Wheel','Fn + прокрутка для звука','sound'],
 smartDpi:['Smart DPI','Точность при удержании','crosshair']
};
function presetReason40(key){
 if(!connected())return 'Сначала подключите мышь.';
 if(driver)return driverMsg;
 if(busy||sideTask||macroTask||recSession)return 'Дождитесь окончания обмена с мышью.';
 if(edits()||sideWait()||macroDirty())return 'Завершите текущие правки.';
 if(key==='smartDpi')return dpiKeys40().length?'':'Нет свободной кнопки. Верните одной из кнопок стандартное действие.';
 if(!fnReady())return 'Слой Fn недоступен. Обновите показания.';
 if(key==='fnLatch')return latchReason52();
 return planFn40(key).error||'';
}
function presetBar40(){
 return `<div class="presetBar40">${Object.entries(presets40).map(([k,[t,info,icon]])=>`<div class="presetBox40"><button data-a="${k}">${I(icon,21)}<span><b>${t}</b><small>${info}</small></span>${I('chev',16,'arrow')}</button></div>`).join('')}</div>`;
}
function pro40Status(){
 for(const box of $$('.presetBox40')){
  const b=box.querySelector('button'),k=b.dataset.a,hint=presetReason40(k);
  b.disabled=!!hint;
  b.setAttribute('aria-description',hint||presets40[k][1]);
  box.title=hint||presets40[k][1];
  b.querySelector('small').textContent=hint||presets40[k][1];
 }
}
function macroLink40(str){
 const match=/^macro:([1-9]|1\d|2\d):([123]):([1-9]\d{0,2})$/.exec(str);
 return match&&+match[3]<=(match[2]==='1'?255:1)?+match[1]:0;
}
function planFn40(k){
 const universal=k==='universalFn',base=dev.buttons,fn=dev.fnButtons;
 if(!base||!fnReady())return {error:'Считайте оба слоя кнопок.'};
 const source=changeable.filter(key=>base[key]==='fn');
 if(universal&&source.some(s=>s!=='dpi'))return {error:'Кнопка Fn уже назначена. Освободите её на основном слое.'};
 const patch={},add=(field,key,value)=>{
  if(dev[field][key]!==value)(patch[field]??={})[key]=value;
 };
 if(!source.length){
  if(base.dpi!=='dpiUp'||fn.dpi!=='dpiUp')return {error:'На кнопке DPI есть другое назначение.'};
  add('buttons','dpi','fn');
 }
 for(const [key,action] of Object.entries({wheelUp:'volUp',wheelDown:'volDown'})){
  if(base[key]!==defaultClick[key]||![defaultClick[key],action].includes(fn[key]))return {error:'У прокрутки уже есть другое действие.'};
  add('fnButtons',key,action);
 }
 if(universal){
  if(base.middle!=='middle'||!['middle','profileNext'].includes(fn.middle))return {error:'На нажатие колеса уже назначено другое действие.'};
  add('fnButtons','middle','profileNext');
  const ids=new Set();
  for(const key of sideKeys){
   const ref=base[key]===key?fn[key]:fn[key]===key?base[key]:null;
   const id=macroLink40(ref);
   if(!id)return {error:`${sideName[key]} боковая требует макроса на одном слое и штатного действия на другом.`};
   if(ids.has(id))return {error:'У боковых кнопок совпадают номера макросов.'};
   if(bank?.profile===num()&&Array.isArray(bank.items)&&!bank.items.some(item=>item.id===id))return {error:`Макрос №${id} не найден в памяти. Обновите список.`};
   ids.add(id);
   add('buttons',key,key);
   add('fnButtons',key,ref);
  }
 }
 return Object.keys(patch).length?{patch}:{error:'Уже настроено в этом профиле.'};
}
const presetState40=()=>JSON.stringify([num(),dev.wired,dev.buttons,dev.fnButtons]);
function draft40(k,stamp,patch,layer,key){
 if(page!=='buttons'||stamp!==presetState40()||presetReason40(k))return toast('Данные изменились. Обновите показания и проверьте настройки.',true);
 for(const [field,map] of Object.entries(patch))for(const [button,value] of Object.entries(map))setBinding(button,value,Number(field==='fnButtons'));
 setLayer(layer,key);
}
function presetFn40(k){
 const {patch,error}=planFn40(k),stamp=presetState40();
 if(error)return toast(error,true);
 const hold=fnSources().length?fnSources().map(key=>mapNames40[key]).join(' или '):mapNames40.dpi;
 const universal=k==='universalFn';
 ask(presets40[k][0],`<p>Профиль ${num()} · Удерживайте «${esc(hold)}» и прокручивайте колесо для изменения громкости. Без Fn прокрутка останется обычной.</p>
 ${universal?'<p>Fn + боковые запускают текущие макросы с прежними номерами и режимами. Fn + нажатие колеса выбирает следующий профиль. Для полного цикла назначьте переход во всех профилях.</p>':''}
 ${diff40(patch)}${patch.buttons?.dpi?'<p class="amber">Fn заменит переключение DPI.</p>':''}<p>Сначала проверьте черновик. Для записи нажмите «Сохранить в мышь».</p>`,'В черновик',()=>draft40(k,stamp,patch,1,universal?'forward':'wheelUp'));
}
function dpiKeys40(){
 return changeable.filter(k=>physical(k)&&(dev.buttons?.[k]===defaultClick[k]||dev.buttons?.[k]?.startsWith('lock:')));
}
function smartDpi40(){
 const targets=dpiKeys40(),stamp=presetState40();
 let key=targets.find(k=>dev.buttons[k].startsWith('lock:'))||targets[0],value=400;
 if(!key)return;
 ask('Smart DPI',`<p>Удерживайте кнопку для временной смены DPI. При отпускании вернётся выбранный уровень.</p>
 <label class="stack mini"><b>Кнопка на основном слое</b>
 <select id="smartTarget" aria-label="Кнопка Smart DPI">${targets.map(k=>`<option value="${k}"${k===key?' selected':''}>${mapNames40[k]}</option>`).join('')}</select></label>
 <div class="stack mini"><label class="between"><b>DPI при удержании</b><input type="number" step="50" min="50" max="42000" id="smartNumber" aria-label="DPI при удержании"></label>
 <input type="range" min="50" step="50" max="42000" id="smartSlider" aria-label="Ползунок Smart DPI">
 <div class="dpiQuick40">${[200,400,800,1200,1600].map(n=>`<button class="outline" type="button" data-precision="${n}">${n}</button>`).join('')}</div>
 <small>От 50 до 42 000 DPI с шагом 50. Кнопки Fn и макросов исключены.</small></div>
 <div id="smartDiff" aria-live="polite"></div><p class="amber">Обычное нажатие выбранной кнопки будет заменено. Прокрутка не изменится.</p>`,'В черновик',()=>draft40('smartDpi',stamp,{buttons:{[key]:'lock:'+value}},0,key));
 const field=$('#smartNumber'),slider=$('#smartSlider'),confirm=$('#modal [data-a=confirm]');
 const preview=n=>{
  value=Number(n);
  const valid=Number.isInteger(value)&&value>=50&&value<=42000&&value%50===0,unchanged=dev.buttons[key]==='lock:'+value;
  if(valid)slider.value=value;
  $('#smartDiff').innerHTML=!valid?'<p class="amber">Введите число от 50 до 42 000, кратное 50.</p>':unchanged?'<p>Уже настроено в этом профиле.</p>':diff40({buttons:{[key]:'lock:'+value}});
  confirm.disabled=!valid||unchanged;
  for(const b of $$('.dpiQuick40 button'))b.setAttribute('aria-pressed',String(+b.dataset.precision===value));
 };
 const choose=n=>{field.value=n;preview(n)};
 const load=()=>choose(dev.buttons[key].startsWith('lock:')?dev.buttons[key].split(':')[1]:400);
 $('#smartTarget').onchange=e=>{key=e.target.value;load()};
 field.oninput=e=>preview(e.target.value);
 slider.oninput=e=>choose(e.target.value);
 for(const b of $$('.dpiQuick40 button'))b.onclick=()=>choose(b.dataset.precision);
 load();
}
document.addEventListener('click',e=>{
 const k=e.target.closest('button[data-a]')?.dataset.a;
 if(page!=='buttons'||!Object.hasOwn(presets40,k)||confirmFn)return;
 const error=presetReason40(k);
 if(error)return toast(error,true);
 if(k==='fnLatch'){if(deviceAccess571())startLatch52();}else if(k==='smartDpi')smartDpi40();else presetFn40(k);
});

function buttonMap40(){
 // Coordinates refer to the supplied 153 x 251 photo. DPI is on the underside.
 const layout=[
  ['left',0,0,43.2,19],['right',1,0,56.8,19],['middle',1,2,50,22.5],
  ['back',0,2,37.4,53],['forward',0,1,37.4,40],['dpi',0,3,50,84],
  ['wheelUp',1,1,50,13],['wheelDown',1,3,50,32]
 ];
 const shortNames={...mapNames40,middle:'Клик колеса',wheelUp:'Прокрутка ↑',wheelDown:'Прокрутка ↓'};
 return `<div class="mapCanvas40"><div class="mapStage40">${mouse51('mapLit57',liveCharge51()!=null)}
 ${layout.map(([k,right,row,x,y])=>{
  const i=mapLabel40(k),v=binding(k),fn=binding(k,0)==='fn',draft=drawer[bankField()]?.[k]!=null;
  const hs=fn&&binding(k,1)==='off';
  const full=hs?'Fn + Отключить':fn&&buttonLayer?'Удержание Fn':fullAction40(v);
  const title=mapNames40[k]+(k==='dpi'?' · снизу':'')+' · '+full+(i<3?' · защищена':'')+(draft?' · черновик':'');
  const label=hs?'Fn + Отключить':fn&&buttonLayer?'Удержание Fn':({left:'Левый клик',right:'Правый клик',middle:'Средний клик',scrollUp:'Вверх',scrollDown:'Вниз',profileNext:'Профиль +',profilePrev:'Профиль −'})[v]||labelKey(v);
  const startX=right?705:295,startY=12.5+25*row,mid=(right?[690,606,602,600]:[310,314,317,334])[row];
  const line=`M${startX} ${startY*3}H${mid}L${mid+(right?(row?-81:-42):42)} ${y*3}H${x*10}`;
  const props=`data-a="key:${k}" aria-label="${esc(title)}" aria-pressed="${k===editButton}" title="${esc(title)}"${off(i<3||!v)}`;
  return `<div class="mapUnit${check(k===editButton)}${fn?' modifier40':''}${draft?' changed40':''}" style="--row:${startY}%;--x:${x}%;--y:${y}%">
    <svg viewBox="0 0 1000 300" preserveAspectRatio="none" aria-hidden="true"><path vector-effect="non-scaling-stroke" d="${line}"/></svg>
    <button class="mapCall40 ${right?'right40':'left40'}" ${props}><span>${shortNames[k]}${draft?'<i class="draftDot"></i>':i<3?I('lock',11):''}</span><b>${esc(label)}</b></button>
    <button class="mapPin40" tabindex="-1" ${props}>${fn?'Fn':i}</button>
   </div>`;
 }).join('')}</div></div>`;
}
function activeKey40(key){
 const now=dev[bankField()]?.[key],current=binding(key);
 return `<div class="activeKey40"><span class="keyIndex40">${String(mapLabel40(key)).padStart(2,'0')}</span><div class="grow">
 <strong>${buttonLayer?'Fn + ':''}${mapNames40[key]}</strong><small>${now===current?'На мыши · ':'Было · '}${esc(hsPair572(key)?'Fn + Отключить':fullAction40(now))}</small>
 ${now!==current?`<small class="draft40">Будет · ${esc(fullAction40(current))}</small>`:''}</div></div>`;
}
document.addEventListener('click',e=>{
 if(e.target.closest('[data-a="showSpeeds"]')&&page==='buttons'){
  const panel=$('.sidePanel');
  panel?.scrollIntoView({block:'start',behavior:window.proMotion?.full()?'smooth':'instant'});
  panel?.querySelector('button:not(:disabled)')?.focus({preventScroll:true});
 }
});

function buttons(){
 const key=editButton,v=binding(key),isMacro=v?.startsWith('macro:'),lock=v?.startsWith('lock:'),combo=v?.startsWith('key:'),[,mod,code]=combo?v.split(':'):['','1','6'],custom=dev[bankField()]?.[key]==='custom';
 let allowed={...actions},choices={},hasFn=fnReady(),locked=buttonLayer&&binding(key,0)==='fn';
 for(const name of Object.keys(layerActions))delete allowed[name];
 if(!physical(key)){if(!combo)delete allowed.key}
 else {
  if(hasFn)choices={...(!buttonLayer?{fn:binding(key,1)==='off'?'Fn':actions.fn}:{}),...fnSwitches};
  choices.macro='Макрос из памяти…';
 }
 const pick=pickingSlot||isMacro;
 const tagged=hasFn&&binding(key,0)==='fn'&&binding(key,1)==='off';
 const intro=physical(key)&&hasFn?(tagged?'Назначено Fn + Отключить. Переключение доступно только с HS1 или HS2.':v==='fn'?'Кнопка включает слой Fn на время удержания. Её обычный клик будет заменён.':
     v==='profileNext'||v==='profilePrev'?'Кнопка переключает профиль по кругу. Для перехода между двумя профилями откройте «Пара профилей». '+(prefs.auto?'Автопереключение по EXE может сменить профиль.':''):
     v==='rateNext'?'Цикл частот от 125 до 8000 Гц рассчитан на приёмник 2,4 ГГц. Поведение зависит от подключения.':''):'';
 const note=hasFn?'Fn и циклы профилей и частот проверены в эмуляторе. Проверьте срабатывание на мыши после записи.':'ЛКМ и ПКМ защищены. Слой Fn доступен на прошивке 00.00.12.00 при успешном чтении.';
 const toggle=dev.buttons?.middle?.startsWith('lock:');
 const speeds=speedPanel();
 return `${configTop()}${hsPanel572()}${presetBar40()}<div class="cols" id="assignmentGrid" data-layer="${buttonLayer}">
 <section class="panel mapPanel"><div class="between wrap">${heading('buttons','Карта кнопок')}<div class="row mini">${speeds?btn('showSpeeds','Скорость','bolt','link'):''}<span class="layerTag">${layerLabel()}</span></div></div>
 ${buttonMap40()}
 <p class="mapLegend40">${I('lock',13)} ЛКМ и ПКМ защищены. Кнопка DPI показана условно.</p>
 ${layerIntro()}</section>
 <section class="panel stack mapEditor">
 <div class="between wrap">${heading('edit','Назначения')}${hasFn?btn('flipLayer',buttonLayer?'Основной слой':'Слой Fn','next','link',!!sideTask||sideWait()):''}</div>
 ${activeKey40(key)}
 ${locked?tagged?'<p>Назначено Fn + Отключить. Для возврата к удержанию на HS1 или HS2 откройте «Hypershift одним нажатием».</p>':`<p>Эта кнопка включает Fn. Удерживайте её и нажимайте другие кнопки. Чтобы заменить саму Fn, откройте основной слой.</p>`:`
 <label class="control"><b>Действие</b>${select('bind',{...(!v?{none:'Нет данных'}:custom?{custom:'Оставить как есть'}:{}),...choices,...allowed},pick?'macro':lock?'lock':combo?'key':v,!v||!!macroTask)}</label>
 ${pick?layerMacro(v):''}
 ${lock?`<label class="row between">Фиксированный DPI<input aria-label="Фиксация DPI" id="lockDpi" min="50" max="42000" step="50" type="number" value="${v.split(':')[1]}"></label>`:''}
 ${physical(key)&&!pickingSlot?`<div class="between wrap">${!isMacro?btn('slotPick','Выбрать макрос','chip','outline',!!busy||!!sideTask):''}${!buttonLayer?btn('editMacro',isMacro?'Открыть '+labelKey(v).toLowerCase():'Редактор','macros','link',edits()):''}${v!==defaultClick[key]?btn('normalClick','Стандартное','','link'):''}</div>`:''}
 ${!physical(key)?'<p class="amber">Для возврата обычной прокрутки выберите соответствующее направление.</p>':''}
 ${combo?`<div class="row">${select('modifier',mods,mod)}<span>+</span>${select('usage',keys[code]?keys:{...keys,[code]:'HID '+code},code)}</div>`:''}
 ${custom?`<p class="amber">У кнопки нестандартное действие. После замены его нельзя восстановить из копии PRO.</p>`:''}
 ${intro?`<p class="amber">${intro}</p>`:''}`}
 <small class="note40">${note}</small>
 </section></div>${speeds}
 ${!buttonLayer?`<section class="panel between wrap aimRow"><div class="grow">${heading('crosshair','Режим точности')}<p>${toggle?'При удержании колеса установлено '+esc(dev.buttons.middle.split(':')[1])+' DPI.':'Удержание колеса для 400 DPI заменит действие «'+esc(labelKey(dev.buttons?.middle))+'».'} Прокрутка сохранится.</p></div>${btn(toggle?'gear:wheel':'gear:aim',toggle?'Вернуть средний щелчок':'На удержание колеса','buttons','outline',!connected()||busy||edits()||sideWait())}</section>`:''}
 ${footer()}`;
}
function profiles(){
 const opts=Object.fromEntries(prefs.names.map((n,i)=>[i+1,`${i+1} · ${n}`]));
 return `${!connected()?banner(esc(dev.error||'Устройство не подключено. Локальные правила можно настраивать.'),true):driver?banner(driverMsg,true,btn('refresh','Проверить','refresh','outline',busy)):''}
 <div class="thirds">${prefs.names.map((n,i)=>`<div class="panel pCard${check(connected()&&num()===i+1)}">
 <div class="between"><div class="eyebrow">ПРОФИЛЬ 0${i+1}</div>${i+1===num()&&connected()?I('check',19,'lime'):''}</div>
 <input aria-label="Название профиля ${i+1}" data-name="${i}" maxlength="24" class="setname" value="${esc(n)}">
 <div class="apps">${prefs.apps[i].map((s,j)=>`<div class="chip"><span class="truncate" title="${esc(s)}">${esc(s)}</span>${btn(`unmap:${i}:${j}`,'','close','quiet')}</div>`).join('')}
 ${btn('pick:'+i,'Добавить EXE','plus','chip plus')}</div>
 ${btn('profile:'+(i+1),connected()&&num()===i+1?'Активен':'Активировать','',connected()&&num()===i+1?'quiet lime':'outline',!connected()||num()===i+1||busy)}</div>`).join('')}</div>
 ${syncPanel()}
 ${gear()}
 <div class="split"><section class="panel">${heading('profiles','Автопереключение')}
 ${setting('По активному окну','Привяжите игры к профилям. Переход займёт около трёх секунд.',sw('pref:auto',prefs.auto,'Автопереключение'))}
 ${setting('Остальные приложения','',select('fallback',opts,prefs.fallback))}
 <div class="line"></div><div class="between">${heading('leaf','Экономия заряда')}${btn('eco','500 Гц','bolt','outline',!connected()||busy)}</div>
 <p>${prefs.eco?'Настроено для профиля '+prefs.fallback+'. ':''}Сделать текущий профиль основным для рабочего стола и снизить его частоту до 500 Гц. Игровые профили сохранят свою частоту.</p>
 </section>
 <section class="panel stack">${heading('export','Резервная копия')}<p>Сохраните считанные параметры активного профиля и поддерживаемые назначения кнопок в файл JSON. Для каждого профиля нужен отдельный файл.</p>
 <div class="row wrap">${btn('backup','Экспорт','export','outline',!connected())}${btn('restore','Импорт','import','outline',!connected()||busy)}</div>
 <p>JSON содержит обычные назначения обоих слоёв без ссылок на макросы. Для трёх профилей вместе с макросами выберите полную копию.</p>${goBtn('storage','Полная копия','storage')}</section></div>`;
}
function backup(){
 if(!connected())return toast('Мышь не подключена.',true);
 let obj={};for(const k of Object.keys(fields))if(k!=='buttons'&&k!=='fnButtons'&&dev[k]!=null)obj[k]=dev[k];
 for(const field of ['buttons','fnButtons']){
   if(!dev[field])continue;
   obj[field]={};
   for(const k of changeable)if(dev[field][k]&&dev[field][k]!=='custom'&&!dev[field][k].startsWith('macro:'))obj[field][k]=dev[field][k];
 }
 post("backup",obj);
}
function restore(obj){
 const valid=x=>{if(!x)throw Error('Проверьте совместимость копии с мышью и типом подключения.')};
 let patch={},lines=[];
 try{
 valid(obj&&typeof obj==='object'&&connected());
 if(obj.dpi&&dev.dpiY&&!obj.dpiY)obj={...obj,dpiY:obj.dpi};
 if(obj.dpiY)valid(obj.dpi&&obj.dpi.length===obj.dpiY.length);
 for(const [k,v] of Object.entries(obj)){
   valid(Object.hasOwn(fields,k)&&v!=null);
   if(k==='buttons'||k==='fnButtons'){
    valid(dev[k]&&typeof v==='object'&&!Array.isArray(v));
    for(const [b,z] of Object.entries(v)){
     valid(changeable.includes(b)&&typeof z==='string'&&!(b.startsWith('wheel')&&z.startsWith('key:'))&&((Object.hasOwn(actions,z)&&!['key','lock'].includes(z)||/^lock:\d{2,5}$/.test(z)&&+z.slice(5)>=50&&+z.slice(5)<=42000&&+z.slice(5)%50===0)||/^key:[01248]:([4-9]|[1-9]\d|10[01])$/.test(z)));
     if(Object.hasOwn(layerActions,z))valid(fnReady()&&physical(b)&&(k==='buttons'||z!=='fn'));
     if(dev[k][b]!==z){valid(dev[k][b]!=null);(patch[k]??={})[b]=z;lines.push(`${k==='fnButtons'?'Fn + ':''}${btnNames[b]} · ${esc(labelKey(dev[k][b]))} → ${esc(labelKey(z))}`)}
    }
    continue;
   }
   valid(dev[k]!=null);
   if(k==='dpi'||k==='dpiY')valid(Array.isArray(v)&&v.length>=1&&v.length<=6&&v.every(n=>Number.isInteger(n)&&n>=50&&n<=42000&&n%50===0));
   if(k==='dpiColors')valid(Array.isArray(v)&&v.length===6&&v.every(n=>Number.isInteger(n)&&n>=0&&n<=0xffffff));
   if(k==='receiverLed')valid(!dev.wired&&typeof v==='boolean');
   if(k==='stage')valid(Number.isInteger(v)&&v>=1&&v<=(obj.dpi||dev.dpi).length);
   if(k==='hz')valid(rateList().includes(v));
   if(k==='debounce')valid(Number.isInteger(v)&&v>=0&&v<=15);
   if(k==='sleep')valid(Number.isInteger(v)&&(v===65535||v>=15&&v<=1800));
   if(k==='lod')valid((dev.lod07?[.7,1,2]:[1,2]).includes(v));
   if(['sync','angle','ripple'].includes(k))valid(typeof v==='boolean');
   if(!same(dev[k],v)){patch[k]=v;lines.push(`${fields[k]} → ${showValue(k,v)}`)}
 }
 if(!lines.length)return toast('Настройки совпадают с текущими.');
 if(patch.dpi||patch.dpiY){
   patch.dpi=obj.dpi;if(obj.dpiY)patch.dpiY=obj.dpiY;
   patch.stage=obj.stage??Math.min(dev.stage,patch.dpi.length);
 }
 let id=num();ask('Импорт в профиль '+id,`<p>${lines.join('<br>')}</p><p>Загрузить в редактор вместо текущих правок? Для записи потребуется нажать «Применить».</p>`,'В редактор',()=>{if(num()!==id||!connected())return toast('Обновите данные.',true);slot=id;drawer=patch;stagePos=Math.max(0,(patch.stage??dev.stage)-1);navigate('sensor')});
 }catch(e){toast(e.message,true)}
}
function editDpi(input){
 if(!val('stage'))return;
 const value=Math.max(50,Math.min(42000,Math.round(Number(input.value)/50)*50)),arr=val('dpi').slice();
 const split=axisSplit();
 arr[stagePos]=value;setField('dpi',arr);
 if(!split&&dev.dpiY)setField('dpiY',arr.slice());
 $('#dpiSlider').value=value;$('#dpiNumber').value=value;$('#s'+(stagePos+1)).textContent=value;updateBar();
}
function guard(){
 if(!deviceAccess571())return false;
 if(!connected()||driver||busy){toast(!connected()?'Подключите R5 Ultra.':driver?driverMsg:'Дождитесь завершения обмена.',true);return false}
 return true;
}
function write(patch,id=num()){
 if(!guard())return;
 if(id!==dev.profile)return toast('Профиль сменился. Обновите показания.',true);
 if(patch.buttons)patch.previous=Object.fromEntries(Object.keys(patch.buttons).map(k=>[k,dev.buttons[k]]));
 if(patch.fnButtons){
    if(!fnReady())return toast('Слой Fn недоступен. Обновите показания.',true);
    patch.previousFn=Object.fromEntries(Object.keys(patch.fnButtons).map(k=>[k,dev.fnButtons[k]]));
 }
 post('apply',{...patch,guard:id});
}
function apply(hs=null){
 if(hs){const reason=hsReason572(hs);if(reason)return toast(reason,true)}
 else if(!edits())return;
 if(!guard())return;
 let id=hs?hs.id:slot,patch=clone(hs?hs.patch:drawer);
 if([patch.buttons,patch.fnButtons].some(items=>items&&Object.entries(items).some(([k,v])=>k.startsWith('wheel')&&v.startsWith('key:'))))return toast('Для прокрутки выберите действие без сочетания клавиш.',true);
 if(patch.dpi||patch.dpiY){
   patch.dpi=val('dpi');if(dev.dpiY)patch.dpiY=val('dpiY');
   patch.stage=val('stage');
 }
 const maps=['buttons','fnButtons'];
 const risk=maps.some(f=>Object.keys(patch[f]||{}).some(k=>dev[f]?.[k]==='custom'));
 const hints=[];
 const pending=Object.values(patch.buttons||{}).concat(Object.values(patch.fnButtons||{}));
 const justFn=Object.keys(patch.buttons||{}).filter(k=>patch.buttons[k]==='fn');
 if(hs)hints.push((hsPair572(hs.key)?'Возврат к удержанию Fn. ':'Подготовлено Fn + Отключить. ')+'Настраивается только «'+mapNames40[hs.key]+'». PRO не устанавливает и не проверяет HS1 или HS2.');
 if(!hs&&justFn.length)hints.push('Fn заменит обычное нажатие '+justFn.map(k=>'«'+mapNames40[k]+'»').join(', ')+'.');
 if(!hs&&!fnSources().length&&(patch.fnButtons||Object.keys(patch.buttons||{}).some(k=>dev.buttons[k]==='fn')))hints.push('Без назначенной кнопки Fn второй слой недоступен.');
 if(pending.some(v=>v==='profileNext'||v==='profilePrev'))hints.push('Для полного цикла назначьте кнопку во всех трёх профилях.'+(prefs.auto?' Правила по EXE могут сменить профиль.':''));
 if(pending.some(v=>v.startsWith('macro:')))hints.push('Используются сохранённые номера без дублирования шагов.');
 if(patch.fnButtons||pending.some(v=>Object.hasOwn(layerActions,v)))hints.push('Проверьте срабатывание без программы. При потере связи возможна частичная запись.');
 const current=()=>JSON.stringify([dev.wired,...Object.keys(patch).map(k=>dev[k])]);
 const snapshot=current();
 
 if(patch.buttons?.wheelUp||patch.buttons?.wheelDown)hints.push('Изменение назначения колеса на основном слое может заменить обычную прокрутку.');
 ask('Записать в профиль '+id+'?',`<p>Будут изменены только выбранные настройки. После записи приложение сверит их с ответом мыши.</p>${diff40(patch,hs)}${patch.dpiY&&!same(patch.dpi,patch.dpiY)?'<p class="amber">Раздельные оси работают в экспериментальном режиме. После записи проверьте обе оси по линейке. Для возврата свяжите X и Y.</p>':''}${hints.map(h=>`<p class="amber">${h}</p>`).join('')}${risk?'<p class="amber">Будет заменено нестандартное назначение, которое нельзя восстановить из копии.</p>':''}`,'Записать',()=>{
  if(hs){const reason=hsReason572(hs);if(reason)return toast(reason,true)}
  if(snapshot!==current())return toast('Настройки изменились. Обновите показания и проверьте черновик.',true);
  write(patch,id);
 });
}
function setSlot(n){
 if(!connected())return navigate('profiles');
 if(n===dev.profile)return navigate('sensor');
 if(!guard())return;
 const id=num();
 if(macroDirty())return toast('Сохраните или очистите черновик макроса перед сменой профиля.',true);
 if(edits())ask('Перейти на профиль '+n+'?','<p>Несохранённые изменения будут сброшены.</p>','Переключить',()=>{discard();write({profile:n},id)});
 else write({profile:n},id);
}
function eco(){
 if(!guard())return;
 const id=num();
 if(edits())return toast('Сначала примените или отмените правки.',true);
 if(!prefs.apps.some((a,i)=>i!==id-1&&a.length))return toast('Добавьте EXE игры в другой профиль.',true);
 if(dev.hz==null||dev.hz<500)return toast('У текущего профиля частота ниже 500 Гц или недоступна.',true);
 ask('Экономия вне игр',`<p>Для профиля ${id} будет установлено 500 Гц. Он станет профилем для приложений вне списка. Автопереключение включится.</p><p>При отключении автоматики частота профиля сохранится. Её можно вернуть в разделе «Сенсор».</p>`,'Настроить',()=>{if(!guard()||id!==num())return;afterEco=id;write({hz:500},id)});
}
