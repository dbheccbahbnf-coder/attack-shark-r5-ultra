"use strict";
// Side drafts never contain raw steps. A detached slot has a short-lived native
// revision allowing its exact previous action to be restored in the same view.
const sideKeys=['forward','back'],sideName={forward:'Передняя',back:'Задняя'};
let sideRows=null,sideDraft={},sideTask='',sideError='',sideSaved=false,sidePrevious={},sideExtras={};
const sideDirty=()=>Object.keys(sideDraft).length!==0;
const sideView=()=>page==='buttons'||(page==='macros'&&mcSpeedView);
const sideRow=k=>sideRows?.find(r=>r.button===k);
const sideShared=r=>r?.sharedCount>1;
const sideHere=x=>x.profile===num()&&x.layer===buttonLayer;
function sideLinksValid(r){
 // Old single-assignment responses have neither field. Never accept a partial list.
 if(r.sharedCount===undefined&&r.links===undefined)return true;
 const a=r.links;
 if(!Array.isArray(a)||r.sharedCount!==(a.length>1?a.length:0))return false;
 if(!r.mode)return !a.length;
 return a.every(x=>x&&[1,2,3].includes(x.profile)&&[0,1].includes(x.layer)&&
    physical(x.button)&&typeof x.binding==='string'&&x.binding.startsWith('macro:'+r.id+':'))&&
    new Set(a.map(x=>[x.profile,x.layer,x.button].join('/'))).size===a.length&&
    a.some(x=>sideHere(x)&&x.button===r.button&&x.binding===r.binding);
}
const sideTwin=r=>sideShared(r)&&sideRows?.find(x=>x.id===r.id&&x.button!==r.button&&!x.reason);
const sideLocal=(r,x)=>sideHere(x)&&sideRow(x.button)?.id===r.id;
function sideLinksAfter(r){
 return r.links.map(x=>sideLocal(r,x)&&sideDraft[x.button]?
    {...x,binding:sideBind(x.button,r.id,sideDraft[x.button])}:x);
}
const sideEnabled=r=>!!(r&&!r.reason&&r.token&&['click','space'].includes(r.kind)&&
 [0,1,2,3].includes(r.mode)&&Number.isInteger(r.repeat)&&r.repeat>=1&&r.repeat<=(r.mode===1?255:1)&&
 (r.turbo===true?r.period===0&&r.hold===0:r.turbo===false&&Number.isInteger(r.period)&&r.period>=2&&r.period<=200&&
   Number.isInteger(r.hold)&&r.hold>0&&r.hold<r.period));
const sideValues=({period,hold,mode,repeat})=>({period,hold,mode,repeat});
function sideCurrent(r){
 if(sideDraft[r.button])return sideDraft[r.button];
 const other=sideDraft[sideTwin(r)?.button];
 return other?{...sideValues(r),period:other.period,hold:other.hold}:sideValues(r);
}
const sidePeriod=r=>sideCurrent(r).period;
const sideLabel=r=>r.kind==='click'?'Клики ЛКМ':'Пробел';
const sideTicks=[200,80,55,25,10,2],sideMeasured=new Set([80,10,2,0]);
const sideScale=[...new Set([...Array.from({length:31},(_,i)=>Math.round(1000/(5+i/2))),
 ...Array.from({length:48},(_,i)=>49-i),...sideTicks])].sort((a,b)=>b-a);
const sideNormal=r=>sidePeriod(r)?sideCurrent(r):sidePrevious[r.button]||(r.period?r:{period:80,hold:40});
const sidePeriods=r=>[...new Set([...sideScale,r.period,...(sideExtras[r.button]||[])])].filter(Boolean).sort((a,b)=>b-a);
const sideCalibrated=()=>dev.wired===false&&dev.mouseFw==='00.00.12.00'&&dev.receiverFw==='00.00.12.00';
const sideSample=(ms,hold=ms/2,mode=2)=>sideCalibrated()&&mode===2&&hold===ms/2&&sideMeasured.has(ms);
const sideRate=ms=>ms===0?80:Math.round(100000/(ms+25))/100;
const sideNumber=(ms,hold,mode)=>(sideSample(ms,hold,mode)?'':'≈ ')+fmt(sideRate(ms));
const sideTiming=(ms,hold,mode)=>(sideSample(ms,hold,mode)?'Замер':'Оценка')+' · '+(ms?ms+25:'10 / 15')+' мс';
const sideLocked=()=>!!(!connected()||driver||busy==='write'||sideTask||sideBlocked());
const sideWait=()=>sideDirty()||sideTask==='sideSave';
const sideBlocked=()=>edits()?'Сначала примените или отмените правки кнопок и сенсора.':macroDirty()?'Завершите правки в разделе «Макросы».':'';
const sideBind=(k,id,v)=>v.mode?'macro:'+id+':'+v.mode+':'+v.repeat:k;

function clearSides(){
 sideRows=null;sideDraft={};sidePrevious={};sideExtras={};sideError='';sideSaved=false;
}
function sideDevice(old,write){
 if(!connected()||old.wired!==dev.wired||old.profile!==dev.profile||write||
    sideKeys.some(k=>old[bankField()]?.[k]!==dev[bankField()]?.[k])){
   if(sideDirty())toast('Изменилось подключение или назначение. Считайте настройки заново.',true);
   clearSides();notifyEdit();
 }
}
function readSides(){
 if(ledOwnsDevice571()||!sideView()||busy||!connected()||sideRows||sideError||sideTask||sideDirty()||test.active)return;
 if(!sideKeys.some(k=>dev[bankField()]?.[k]?.startsWith('macro:'))){
   sideRows=sideKeys.map(button=>({button,reason:'На кнопке нет макроса.'}));return;
 }
 sideTask='sideRead';
 post('sideRead',buttonLayer?{layer:1}:null);
}
function sideResponse({action,info}){
 if(sideTask!==action)return;
 const save=action==='sideSave';
 sideTask='';
 if(save){
   storageData=null;
   if(mcRead&&sideRows?.some(r=>r.id===mcRead.id&&sideDraft[r.button])&&!macroDirty())resetEditor();
   bank=null;bankError='';
 }
 const rows=info?.rows;
 const ok=info?.ok&&connected()&&dev[bankField()]&&(info.layer??0)===buttonLayer&&info.profile===num()&&Array.isArray(rows)&&rows.length===2&&
   sideKeys.every(k=>rows.some(r=>{
     if(r.button!==k||(r.layer??0)!==buttonLayer)return false;
     const old=sideRow(k);
     const change=save&&(sideDraft[k]||sideDraft[sideTwin(old)?.button])&&sideCurrent(old);
     if(r.reason)return !change;
     if(!sideEnabled(r)||r.binding!==sideBind(k,r.id,r)||!sideLinksValid(r))return false;
     if(!change)return true;
     if(sideShared(old)&&(!sideShared(r)||!same(mcSignatures(sideLinksAfter(old)),mcSignatures(r.links))))return false;
     return old?.kind===r.kind&&old.id===r.id&&same(sideValues(r),change)&&
        (r.mode!==0||r.priorMode===old.mode&&r.priorRepeat===old.repeat);
   }));
 const previous=sidePrevious,priorRows=sideRows;
 clearSides();
 if(ok){
   sideRows=rows.map(r=>{
     const k=r.button;
     if(r.binding)dev[bankField()][k]=r.binding;
     if(save&&r.turbo&&previous[k]){
       sidePrevious[k]=previous[k];sideExtras[k]=[previous[k].period];
     }
     // Retain a quick-return option when saving the other side. The device
     // rechecks the ID, mode, trigger, profile and contents before restoring.
     const old=priorRows?.find(x=>x.button===k);
     return save&&r.reason&&r.binding===k&&sideEnabled(old)&&old.mode===0?old:r;
   });
   sideSaved=save;
   if(save)toast('Настройки сохранены и проверены на мыши.');
 }else{
   sideError=info?.error||'Данные изменились. Обновите настройки мыши.';
   if(save)toast(sideError,true);
 }
 notifyEdit();
 if(sideView())render();
 else if(page==='macros'){render();requestBank()}
}
function sideEdit(r,patch){
 const k=r.button,v=sideValues({...sideCurrent(r),...patch});
 if(same(sideValues(r),v))delete sideDraft[k];else sideDraft[k]=v;
 if(sideSaved){sideSaved=false;$('.speedNote')?.remove()}
}
function sideSpeed(r,period,hold=Math.floor(period/2)){
 const v=sideCurrent(r);
 let repeat=v.repeat;
 if(v.mode===1&&(!period)!==(!v.period)){
   // The device counts cycles. Keep the requested physical count fixed.
   repeat=v.repeat*(v.period?1:2)/(period?1:2);
   if(!Number.isInteger(repeat))return toast('TURBO MAX выполняет два нажатия за цикл. Сначала выберите чётную длину серии.',true);
   if(repeat>255)return toast('Обычный режим допускает до 255 нажатий. Сначала уменьшите серию.',true);
 }
 // The sequence belongs to the number. Only the selected trigger owns its mode and count.
 const twin=sideTwin(r);
 for(const row of twin?[r,twin]:[r]){
   const key=row.button;
   if(period===0&&v.period)sidePrevious[key]=sideCurrent(row);
   if(period&&!sideScale.includes(period))sideExtras[key]=[...new Set([...(sideExtras[key]||[]),period])];
 }
 if(twin&&sideDraft[twin.button])sideEdit(twin,{period,hold});
 sideEdit(r,{period,hold,repeat});
}
// Time fields and exact series count are staged locally, then committed with
// the same explicit button as the two sliders. Never round odd TURBO counts.
function sideDialog(r,series){
 const k=r.button,v=sideCurrent(r),factor=v.period?1:2;
 const input=(key,title,val,max,step=1)=>`<label class="between">${title}<input type="number" id="side-${key}" min="${step}" max="${max}" step="${step}" value="${val}"></label>`;
 const title=series?'Длина серии':'Нажатие и пауза';
 const body=series?input('total','Нажатий за серию',v.repeat*factor,255*factor,factor):
    input('hold','Нажатие, мс',v.hold,199)+input('gap','Пауза, мс',v.period-v.hold,199);
 const note=series?(factor===2?'TURBO MAX выполняет два нажатия за цикл. Допустимы чётные значения от 2 до 510.':'От 1 до 255 нажатий за один запуск.'):
    'От 1 мс на каждое действие, в сумме до 200 мс. Ползунок и числа под ним выравнивают паузы.';
 let patch;
 ask(title+' · '+sideName[k].toLowerCase(),`<div class="stack sideFields">${body}<p>${note}</p><b role="status"></b></div>`,'В черновик',()=>{
   if(!patch||r!==sideRow(k)||sideLocked()||!sideView())return;
   if(series)sideEdit(r,patch);else sideSpeed(r,patch.period,patch.hold);
   render();
 });
 const fields=$$('.sideFields input'),status=$('.sideFields [role=status]'),apply=$('#modal [data-a=confirm]');
 const update=()=>{
    const [n,b]=fields.map(e=>Number(e.value));
    const valid=fields.every(e=>e.value&&e.validity.valid)&&(series||n+b<=200);
    patch=!valid?null:series?{repeat:n/factor}:{period:n+b,hold:n};
    apply.disabled=!valid;
    status.className=valid?'lime':'amber';
    status.textContent=!valid?'Проверьте значения.':series?(n/factor)+' × '+factor+' = '+n+' наж.':
       sideNumber(n+b,n,v.mode)+' наж./с · '+(n+b)+' мс пауз';
 };
 for(const el of fields)el.addEventListener('input',update);
 update();fields[0].select();
}
// The standard confirmation dialog only cycles its two actions. Include the
// editable timing inputs in keyboard traversal, scoped to this dialog.
window.addEventListener('keydown',e=>{
 if(e.key!=='Tab'||!confirmFn||!$('.sideFields'))return;
 const el=$$('#modal .sideFields input,#modal button:enabled');
 if(!el.length)return;
 e.preventDefault();e.stopImmediatePropagation();
 el[(el.indexOf(document.activeElement)+(e.shiftKey?-1:1)+el.length)%el.length].focus();
},true);
function sideAddress(x){
 return 'Профиль '+x.profile+' · '+(x.layer?'Fn':'Основной')+' · '+mapNames40[x.button];
}
function sideSharedHint(r){
 if(!sideShared(r))return '';
 const other=r.links.find(x=>!sideHere(x)||x.button!==r.button);
 return `<p class="sideWarning">Общая скорость · ${esc(sideAddress(other))}${r.links.length>2?' и ещё '+(r.links.length-2):''}</p>`;
}
function sideLaunch(binding,turbo){
 const [,,mode,count]=binding.split(':');
 return mode==='1'?'серия × '+(+count*(turbo?2:1)):mode==='2'?'удержание':mode==='3'?'вкл. / выкл.':'снять';
}
function sideSummary(r){
 const v=sideCurrent(r),turbo=!v.period;
 const speed=turbo?'TURBO MAX':v.hold+' + '+(v.period-v.hold)+' мс';
 const line=v.period===r.period&&v.hold===r.hold?'скорость без изменений':
    speed+' · '+sideNumber(v.period,v.hold,v.mode)+' /с';
 const before=r.links?.length?r.links:[{profile:num(),layer:buttonLayer,button:r.button,binding:r.binding}];
 const after=sideShared(r)?sideLinksAfter(r):[{...before[0],binding:sideBind(r.button,r.id,v)}];
 const list=before.map((x,i)=>{
   const from=sideLaunch(x.binding,r.turbo),to=sideLaunch(after[i].binding,turbo);
   return `<div>${esc(sideAddress(x))} · ${from}${from===to?'':' → <b class="lime">'+to+'</b>'}</div>`;
 }).join('');
 const burst=turbo!==r.turbo&&after.some(x=>x.binding.split(':')[2]==='1');
 return `<section><b>№${r.id} · ${sideLabel(r)}</b> · ${line}<div class="mcLinks">${list}</div>
 ${burst?'<small class="amber">Один цикл теперь даёт '+(turbo?'два нажатия':'одно нажатие')+'. Проверьте длину серий.</small>':''}</section>`;
}
function saveSideDraft(){
 if(!sideDirty()||sideBlocked()||!guard())return;
 const rows=sideRows,profile=num(),layer=buttonLayer,origin=page,draft=clone(sideDraft);
 const edited=rows.filter(r=>draft[r.button]);
 const changes=edited.map(r=>{
    const {button,id,kind,token,sharedCount}=r,v=draft[button];
    return {button,id,kind,token,...v,turbo:v.period===0,...(r.mode===0?{resume:true}:{}),
        ...(sharedCount!==undefined?{sharedCount}:{})};
 });
 const commit=()=>{
   if(!sideView()||origin!==page||profile!==num()||layer!==buttonLayer||rows!==sideRows||
      !same(draft,sideDraft)||sideTask||sideBlocked())return toast('Назначения изменились. Проверьте настройки заново.',true);
   if(!guard())return;
   sideTask='sideSave';sideSaved=false;
   render();post('sideSave',{guard:profile,changes,...(layer?{layer}:{})});
 };
 if(!edited.some(sideShared))return commit();
 const unique=edited.filter((r,i)=>edited.findIndex(x=>x.id===r.id)===i);
 ask('Сохранить общие макросы?',`<p>Скорость общая для всех назначений одного номера. Режим запуска меняется только у выбранных кнопок.</p>
 ${unique.map(sideSummary).join('')}`,'Записать без копий',commit);
}
function sideAction(a){
 if(sideTask||!sideView()||confirmFn)return;
 if(a==='side-undo'){sideDraft={};render();return}
 if(a==='side-read'&&!sideDirty()&&!busy&&connected()&&deviceAccess571()){clearSides();render();return}
 if(a==='side-save')return saveSideDraft();
 const [act,k,arg]=a.split(':'),r=sideRow(k),n=Number(arg);
 if(act==='side-pick'&&sideKeys.includes(k)&&!sideDirty()&&!busy&&!sideBlocked()){
   editButton=k;
   if(fnReady()){
    if(buttonLayer&&binding(k,0)==='fn')return toast('Эта кнопка включает Fn. Назначьте макрос на другую кнопку.',true);
    if(page==='macros'){pickingSlot=true;navigate('buttons')}
    else slotPick();
    $('.mapEditor .control')?.scrollIntoView({block:'center'});
   }else openForButton();
   return;
 }
 if(!sideEnabled(r)||sideLocked())return;
 const v=sideCurrent(r);
 if(r.mode===0){
   if(act!=='side-resume')return;
   sideEdit(r,v.mode?sideValues(r):{mode:r.priorMode,repeat:r.priorRepeat});
 }else if(act==='side-mode'){
   if(![0,1,2,3].includes(n)||n===v.mode)return;
   if(!n&&sideShared(r))return;
   if(n===0)sideEdit(r,{...sideValues(r),mode:0,repeat:1});
   else sideEdit(r,{mode:n,repeat:n===1?(r.mode===1?r.repeat:v.period?4:2):1});
 }else if(v.mode!==0){
   switch(act){
   case 'side-set':if(!sideTicks.includes(n))return;sideSpeed(r,n);break;
   case 'side-turbo':{
     const normal=sideNormal(r);
     if(v.period)sideSpeed(r,0);else sideSpeed(r,normal.period,normal.hold);
     break;
   }
   case 'side-count':if(v.mode!==1||!burstSizes(v).includes(n))return;sideEdit(r,{repeat:n/(v.period?1:2)});break;
   case 'side-custom':if(v.mode===1)sideDialog(r,true);return;
   case 'side-times':if(v.period)sideDialog(r,false);return;
   default:return;
   }
 }
 render();
 if(act==='side-mode'||act==='side-turbo'||act==='side-count'){
   const panel=$('.sidePanel');
   if(panel&&((act==='side-mode'&&n===1)||panel.getBoundingClientRect().bottom>innerHeight-8))panel.scrollIntoView({block:'center'});
 }
 $('[data-a="'+a+'"]')?.focus({preventScroll:true});
}
function sideModes(k,v,title){
 const shared=sideShared(sideRow(k));
 return `<div class="sideModes" role="group" aria-label="Запуск · ${title}">
 ${[[2,'Удержание'],[1,'Серия'],[3,'Вкл. / выкл.'],[0,'Снять']].map(([n,label])=>
  `<button data-a="side-mode:${k}:${n}" aria-pressed="${v.mode===n}"${!n&&shared?' disabled data-shared-lock':''} title="${!n&&shared?'Здесь нельзя снять общий макрос':['Вернуть обычную боковую кнопку без удаления макроса','Выполнить серию заданной длины','Пока кнопка нажата','Остановить повтор вторым нажатием'][n]}">${label}</button>`).join('')}</div>`;
}
function burstSizes(v){return v.period?[2,3,4,5,6,10,15,20,30,50,100,255]:[2,4,6,8,10,16,20,30,50,100,254,510]}
function sideCount(k,v){
 if(v.mode===3)return '<p class="sideWarning">Для остановки '+(buttonLayer?'повторите сочетание с Fn.':'нажмите кнопку ещё раз.')+'</p>';
 if(v.mode!==1)return '';
 const factor=v.period?1:2,total=v.repeat*factor,choices=burstSizes(v);
 return `<div class="pBurstHead"><span>BURST PRO</span><strong>${total} наж.</strong><button data-a="side-custom:${k}" aria-label="Длина серии · ${total} нажатий" title="Выбрать точное количество">Своё число ${I('edit',12)}</button></div>
 <div class="sideBurst burst40">${choices.map(n=>`<button data-a="side-count:${k}:${n}" aria-pressed="${total===n}">${n}</button>`).join('')}</div>
 <p class="sideBurstNote">${factor===2?v.repeat+' × 2 = '+total+' наж. · только чётные серии':'От 1 до 255 нажатий за одно срабатывание'}</p>`;
}
function sideCard(k){
 const r=sideRow(k),number=k==='forward'?5:4;
 if(!sideEnabled(r))return `<div class="speedCard unavailable"><h3>${sideName[k]} боковая</h3><p>${esc(r?.reason||'Читаем назначение…')}</p>${btn('side-pick:'+k,'Выбрать макрос','next','link',sideDirty()||busy||sideBlocked())}</div>`;
 const v=sideCurrent(r),{period:ms,mode,hold}=v,turbo=ms===0,normal=sideNormal(r),scale=sidePeriods(r),pos=scale.indexOf(normal.period),max=scale.length-1;
 const title=sideLabel(r),unit=r.kind==='click'?'кликов/с':'наж./с',desc=title+' · '+sideName[k]+' боковая';
 const detached=mode===0||r.mode===0;
 const standard=k==='forward'?'Вперёд':'Назад';
 const head=`<div class="row"><span class="sideGlyph">${I(r.kind==='click'?'buttons':'kbd',22)}</span>
  <div><label${detached?'':` for="speed-${k}"`}>${!mode?'«'+standard+'»':title}</label><small>${sideName[k]} · Кнопка ${number} · Макрос №${r.id}</small></div></div>`;
 if(detached)return `<div class="speedCard" data-card="${k}">${head}
    ${!r.mode?`<p class="sideMessage">${mode?'После сохранения вернётся '+title+' · '+sideNumber(ms,hold,mode)+' '+unit+'.':'Обычная кнопка. Можно вернуть прежний запуск, пока открыта вкладка.'}</p>
    ${mode===3?sideCount(k,v):''}${btn('side-resume:'+k,mode?'Отменить возврат':'Вернуть макрос №'+r.id,'undo','outline')}`:
    `${sideModes(k,v,title)}<p class="sideMessage">После сохранения кнопка снова выполняет «${standard}». Макрос №${r.id} останется в памяти без изменений.</p>`}
 </div>`;
 return `<div class="speedCard" data-card="${k}" data-turbo="${turbo}">
   <div class="between">${head}
     <div class="speedValue"><output for="speed-${k}">${sideNumber(ms,hold,mode)}</output> <span>${unit}</span><small class="sidePeriod">${sideTiming(ms,hold,mode)}</small></div></div>
   ${sideSharedHint(r)}${sideModes(k,v,title)}
   <div class="sideDetails">${sideCount(k,v)}</div>
   <input type="range" min="0" max="${max}" step="1" id="speed-${k}" data-side="${k}" value="${pos}" style="--pct:${pos/max*100}%" aria-label="${desc} · Обычный повтор" aria-valuetext="${sideNumber(normal.period,normal.hold,mode)} ${unit}"${off(turbo||sideLocked())}>
   <div class="speedScale">${sideTicks.map(n=>`<button data-a="side-set:${k}:${n}" title="${sideTiming(n,Math.floor(n/2),mode)}" aria-label="${title} · ${sideNumber(n,Math.floor(n/2),mode)} в секунду" aria-pressed="${n===ms&&hold===Math.floor(n/2)}">${fmt(sideRate(n))}</button>`).join('')}</div>
   <div class="sideActions">
   <button class="turboSwitch" title="${turbo?'Вернуть обычный повтор · '+sideNumber(normal.period,normal.hold,mode)+' /с':'Два нажатия за цикл без пауз · средняя скорость'}" data-a="side-turbo:${k}" aria-pressed="${turbo}" aria-label="TURBO MAX · ${desc} · ${sideNumber(0,0,mode)} в секунду">
     ${I('bolt',16)}<b>TURBO MAX</b><span>${sideNumber(0,0,mode)} /с</span><i aria-hidden="true"></i>
   </button>
   ${turbo?'':`<button class="sideTimes" data-a="side-times:${k}" title="Настроить нажатие и паузу отдельно" aria-label="Нажатие и пауза · ${title}">${I('clock',14)}<span>${hold} + ${ms-hold} мс</span>${I('edit',12)}</button>`}</div>
 </div>`;
}
function speedPanel(){
 if(!connected())return '';
 readSides();
 const has=sideRows?.some(sideEnabled);
 if(page==='buttons'&&!has&&!sideTask&&!sideError&&fnReady()&&!sideKeys.some(k=>dev[bankField()][k]?.startsWith('macro:')))return '';
 const note=sideError||sideBlocked()||(lamp55.running&&!sideRows?'Скорости можно считать после выключения LED.':sideTask?'':sideSaved?'Сохранено и проверено на мыши.':'');
 return `<section class="panel sidePanel" aria-label="Скорость и запуск повтора">
 <div class="between wrap speedHead"><div class="row mini">${heading('bolt',buttonLayer?'Fn + боковые':'Боковые кнопки')}
 <button class="tool" data-a="side-read" title="Считать настройки с мыши" aria-label="Считать настройки с мыши"${off(sideDirty()||busy||sideTask)}>${I('refresh',16,sideTask==='sideRead'?'spin':'')}</button></div>
 ${has&&page==='buttons'?moveControl():''}
 <div class="row mini">${has?btn('side-undo','Отменить','','quiet',!sideDirty()||sideTask)+btn('side-save',sideTask==='sideSave'?'Проверяем…':'Сохранить в мышь','check','primary',!sideDirty()||sideTask||disabled()||sideBlocked()):sideTask?'Читаем настройки…':sideError?btn('side-read','Считать заново','refresh','outline',busy):''}</div></div>
 ${sideRows?`<div class="cols speedGrid">${sideKeys.map(sideCard).join('')}</div>`:''}
 ${has?`<p class="speedHint">${sideCalibrated()?'Замеры на 2,4 ГГц · ≈ означает расчётную скорость.':dev.wired?'Для USB показана оценка по замерам на 2,4 ГГц.':'Для этой прошивки показана оценка по замерам на 2,4 ГГц.'} Сохранение без копий. Остановите повтор перед записью.</p>`:''}
 ${note?`<p role="status" class="speedNote ${sideError?'amber':sideSaved?'lime':''}">${esc(note)}</p>`:''}</section>`;
}
function sideStatus(){
 if(!sideView())return;
 if(page==='buttons')pro40Status();
 const back=$('[data-a=mc-editor]');
 if(back)back.disabled=!!(sideWait()||sideTask);
 const save=$('[data-a=side-save]'),undo=$('[data-a=side-undo]'),read=$('.speedHead .tool');
 for(const m of $$('[data-a=shiftSides],[data-a=returnSides]'))m.disabled=!!(sideWait()||sideTask||busy||driver||edits()||macroDirty());
 if(read)read.disabled=!!(sideDirty()||sideTask||busy);
 if(save)save.disabled=!!(!sideDirty()||disabled()||sideTask||sideBlocked());
 if(undo)undo.disabled=!!(!sideDirty()||sideTask);
 for(const card of $$('.speedCard[data-card]')){
   // The periodic battery poll must not interrupt a drag.
   const locked=sideLocked(),input=card.querySelector('input[data-side]');
   if(input)input.disabled=locked||card.dataset.turbo==='true';
   for(const b of card.querySelectorAll('button'))b.disabled=locked||b.hasAttribute('data-shared-lock');
 }
 for(const b of $$('.sidePanel .unavailable button'))b.disabled=!!(sideDirty()||sideTask||busy||sideBlocked());
 const editor=$('#assignmentGrid');
 if(editor)editor.inert=sideWait();
 for(const b of $$('.layerTabs button'))b.disabled=!!(sideWait()||sideTask||busy==='write'||(b.dataset.a==='layer:1'&&!fnReady()));
 for(const b of $$('.aimRow button'))b.disabled=!!(busy||sideWait()||edits()||!connected());
}
document.addEventListener('input',e=>{
 const t=e.target,k=t.dataset.side;
 if(!k||t.disabled||!sideView()||sideTask||sideBlocked()||confirmFn)return;
 const r=sideRow(k);
 if(!sideEnabled(r)||!sidePeriod(r)||sideLocked())return;
 const pos=Number(t.value),ms=sidePeriods(r)[pos];
 if(ms==null)return;
 sideSpeed(r,ms);
 const twin=sideTwin(r);
 if(twin)$('[data-card="'+twin.button+'"]').outerHTML=sideCard(twin.button);
 const card=t.closest('.speedCard'),{hold,mode}=sideCurrent(r);
 t.style.setProperty('--pct',pos/Number(t.max)*100+'%');
 card.querySelectorAll('.speedScale button').forEach((tick,i)=>tick.setAttribute('aria-pressed',String(sideTicks[i]===ms)));
 t.setAttribute('aria-valuetext',sideNumber(ms,hold,mode)+(r.kind==='click'?' кликов/с':' наж./с'));
 card.querySelector('output').textContent=sideNumber(ms,hold,mode);
 card.querySelector('.sidePeriod').textContent=sideTiming(ms,hold,mode);
 card.querySelector('.sideTimes span').textContent=hold+' + '+(ms-hold)+' мс';
 notifyEdit();sideStatus();
});
