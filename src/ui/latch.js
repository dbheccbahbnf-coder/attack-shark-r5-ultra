// One physical switch, two onboard profiles. No input hooks or macro writes.
icons.fnPair52='M4 8h16l-4-4m4 12H4l4 4';
let latchWait52=null;
const latchSensor52=['dpi','dpiY','stage','hz','lod','sync','angle','ripple','debounce'];
const latchKeys52=['middle','forward','back','dpi'];
const latchReason52=()=>latchWait52||storeProgress?'Дождитесь завершения обмена.':dev.mouseFw!=='00.00.12.00'?'Нужна прошивка 00.00.12.00.':'';
const latchValid52=x=>x&&page===x.origin&&!confirmFn&&x.stamp===presetState40()&&!presetReason40('fnLatch')&&!ledOwnsDevice571();
function latchRoute52(x){
 const slot=(id,label)=>`<div><strong>0${id}</strong><span><small>${label}</small><b>${esc(prefs.names[id-1])}</b></span></div>`;
 return `<div class="route52">${slot(x.guard,'Исходный')}<span>${I('fnPair52',27)}</span>${slot(x.target,'Действия Fn')}</div>`;
}
function startLatch52(){
 const x={origin:page,guard:num(),target:num()%3+1,button:'middle',match:false,stamp:presetState40()};
 const pick=(id,label,keys,name,val)=>`<label>${label}<select id="${id}">${keys.map(k=>`<option value="${k}"${k===val?' selected':''}>${esc(name(k))}</option>`).join('')}</select></label>`;
 ask('Пара профилей',`<div class="latch52">
 <div id="latchRoute"></div>
 <p>Эта настройка переключает два профиля целиком. Для переключения слоёв в одном профиле откройте «Hypershift одним нажатием».</p>
 <div class="picks52">
 ${pick('latchTarget','Второй профиль',[1,2,3].filter(i=>i!==x.guard),i=>i+' · '+prefs.names[i-1],x.target)}
 ${pick('latchButton','Кнопка переключения',latchKeys52,k=>keyNames40[k],x.button)}
 </div>
 <div id="latchActions" class="actions52"></div>
 <label class="match52"><input type="checkbox" id="latchMatch"><span><b>Выровнять сенсор</b><small id="latchSensorHint"></small></span></label>
 <p class="warn52" id="latchWarning"></p>
 ${prefs.auto?'<p class="warn52">Автопрофили EXE могут переключить профиль, пока PRO открыта.</p>':''}
 </div>`,'Сверить',()=>{
   if(!latchValid52(x))return toast('Данные изменились. Откройте настройку заново.',true);
   const {stamp,origin,...request}=x;
   latchWait52=x;pro40Status();post('storeLatch',request);
 });
 function refresh(){
   x.button=$('#latchButton').value;x.target=+$('#latchTarget').value;x.match=$('#latchMatch').checked;
   $('#latchRoute').innerHTML=latchRoute52(x);
   $('#latchActions').innerHTML=`<b>Из слоя Fn №${x.guard} в основной слой №${x.target}</b>`+
     Object.keys(keyNames40).filter(k=>k!==x.button).map(k=>`<div><span>${keyNames40[k]}</span><b>${esc(fullAction40(dev.fnButtons[k]))}</b></div>`).join('');
   $('#latchSensorHint').textContent=x.match?'Скопировать DPI по обеим осям, ступень, частоту, LOD, фильтры и дребезг.':'Сенсор останется своим в каждом профиле. Скорость может измениться.';
   $('#latchWarning').textContent=`${keyNames40[x.button]} заменит действие «${fullAction40(dev.buttons[x.button])}» в №${x.guard}. В №${x.target} будут заменены основные назначения, кроме ЛКМ и ПКМ. Сверка ничего не записывает.`;
 }
 for(const el of $$('.latch52 select,.latch52 input'))el.addEventListener('change',refresh);
 refresh();
}
function latchPlanOK52(d,x){
 const a=x.guard-1,b=x.target-1,k=x.button,next=x.target===x.guard%3+1;
 if(!d.id||d.active!==x.guard||!Array.isArray(d.added)||d.added.length||d.relocated||![d.changes,d.previous,d.rows].every(r=>Array.isArray(r)&&r.length===3))return false;
 const from=d.previous[a],dest=d.rows[b]?.buttons;
 if(!from?.fnButtons||!dest||!latchKeys52.includes(k)||!d.rows[a]?.buttons)return false;
 if(d.rows[a].buttons[k]!== (next?'profileNext':'profilePrev')||dest[k]!== (next?'profilePrev':'profileNext'))return false;
 if(!Object.keys(btnNames).every(t=>from.buttons?.[t]===dev.buttons[t]&&from.fnButtons[t]===dev.fnButtons[t]))return false;
 const copied=Object.keys(keyNames40);
 if(!copied.every(t=>t===k||dest[t]===from.fnButtons[t]))return false;
 for(const [i,row] of d.rows.entries()){
   const old=d.previous[i];
   if(!old?.buttons||!row?.buttons||!old.fnButtons||!row.fnButtons)return false;
   if(!['dpiColors','sleep','receiverLed'].every(f=>same(row[f],old[f])))return false;
   if(!Object.keys(btnNames).every(t=>row.fnButtons[t]===old.fnButtons[t]&&
      ((i===a&&t===k)||(i===b&&(t===k||copied.includes(t)))||row.buttons[t]===old.buttons[t])))return false;
   if((i!==b||!x.match)&&!latchSensor52.every(f=>same(row[f],old[f])))return false;
   if(i===b&&x.match&&!latchSensor52.every(f=>same(row[f],from[f])))return false;
 }
 const allowed=[...copied,k].map(t=>'buttons.'+t).concat(x.match?latchSensor52:[]);
 return d.changes.every((list,i)=>Array.isArray(list)&&list.every(f=>i===a?f==='buttons.'+k:i===b&&allowed.includes(f)));
}
function latchResult52(d){
 const x=latchWait52;latchWait52=null;pro40Status();
 if(d.kind==='error'||d.kind==='restored'){
   storageData=null;invalidateBank();clearSides();
   if(page==='buttons'||page==='macros')render();
   if(page==='macros'&&d.kind==='restored')requestBank();
   return toast(d.kind==='error'?d.error:'Пара профилей записана и проверена. Активен профиль '+d.active+'.',d.kind==='error');
 }
 if(d.kind==='equal')return toast('Пара уже настроена. Запись не требуется.');
 const stop=()=>{post('storeCancel');toast('Данные изменились. Сверьте профили ещё раз.',true)};
 if(d.kind!=='preview'||!latchValid52(x)||!latchPlanOK52(d,x))return stop();
 const a=x.guard-1,b=x.target-1;
 const diff=latchSensor52.filter(k=>!same(d.previous[a][k],d.rows[b][k]));
 const shared=Object.keys(keyNames40).filter(k=>k!==x.button&&d.rows[b].buttons[k].startsWith('macro:')).length;
 const lostFn=[a,b].filter(i=>Object.values(d.previous[i].buttons).includes('fn')&&!Object.values(d.rows[i].buttons).includes('fn')).map(i=>'№'+(i+1));
 storePreview=d.id;
 ask('Записать пару профилей?',`<div class="latch52">${latchRoute52(x)}
 <p><b>${keyNames40[x.button]}</b> переключает профили в обе стороны. Повторите перенос после правок слоя Fn. ${shared?'Привязок к существующим макросам в новом наборе — '+shared+'. ':''}Новых макросов не будет.</p>
 ${diff.length?`<p class="warn52">В профилях различаются настройки сенсора (${diff.map(k=>esc(fields[k]||k)).join(', ')}).</p>`:''}
 ${lostFn.length?`<p class="warn52">В ${lostFn.join(' и ')} исчезнет кнопка удержания Fn. Сам слой сохранится.</p>`:''}
 <p class="warn52">Перед переключением профилей выключите LED по заряду или выйдите из PRO. Подсветка привязана к одному профилю.</p>
 ${storeChanges(d)}
 <p>Остановите повторы и отпустите кнопки. PRO сохранит копию в %LocalAppData%&#92;R5UltraPro&#92;Backups, подготовит возврат и вернёт профиль №${x.guard}. При обрыве связи возможна частичная запись.</p>
 </div>`,'Записать в мышь',()=>{
   if(!latchValid52(x))return stop();
   latchWait52=x;pro40Status();post('storeApply',d.id);
 });
}

// HS1 is an optional firmware interpretation of two ordinary assignments.
// The binding alone is never evidence that HS1 is installed on the mouse.
const hsKeys572=['middle','dpi','forward','back'];
const hsPair572=k=>dev.buttons?.[k]==='fn'&&dev.fnButtons?.[k]==='off';
const hsSwitch572=k=>['profileNext','profilePrev'].includes(dev.buttons?.[k]);
const hsMacro572=k=>[dev.buttons?.[k],dev.fnButtons?.[k]].some(v=>v?.startsWith('macro:'));
function hsDefault572(){
 const keys=hsKeys572.filter(k=>!hsMacro572(k));
 return keys.find(hsPair572)||keys.find(k=>dev.buttons?.[k]==='fn')||keys.find(hsSwitch572)||keys[0]||'middle';
}
function hsPanel572(){
 if(!connected()||!fnReady())return '';
 const k=hsDefault572(),title=mapNames40[k];
 const text=hsPair572(k)?title+' · назначено Fn + Отключить.':
   hsSwitch572(k)?title+' сейчас меняет профиль.':dev.buttons?.[k]==='fn'?title+' · назначена Fn.':'Оба слоя остаются в текущем профиле.';
 return `<section class="hsPanel572">
 <div class="grow"><h3>${I('fnPair52',18)}Слои профиля ${num()}</h3>
 <p>${esc(text)} Переключение с HS1 и HS2. На штатной прошивке и Dorsal A удерживайте Fn.</p></div>
 ${btn('tapFn','Hypershift одним нажатием','fnPair52','outline')}</section>`;
}
function hsReason572(x){
 if(!hsKeys572.includes(x.key)||x.origin!==page||x.id!==num()||x.stamp!==presetState40()||
    !dev.ok||dev.activeProfile!=null&&dev.activeProfile!==x.id)
    return 'Данные мыши изменились. Откройте настройку заново.';
 if(ledOwnsDevice571())return 'Для записи выключите LED в разделе «Аккумулятор» и дождитесь обновления данных.';
 const message=presetReason40('fnLatch');
 if(message)return message;
 if(test.active||pulsePending||pulseLast?.active||rxWaiting||rxLights||storePreview)return 'Завершите текущую операцию.';
 if(!dev.buttons?.[x.key]||!dev.fnButtons?.[x.key])return 'Считайте назначения обоих слоёв.';
 if(hsMacro572(x.key))return 'На этой кнопке есть макрос. Выберите другую кнопку, чтобы сохранить его назначение.';
 if([dev.buttons[x.key],dev.fnButtons[x.key]].includes('custom'))return 'Здесь нестандартное назначение. Выберите другую кнопку.';
 return '';
}
function hsSetup572(){
 if(!['buttons','macros'].includes(page)||confirmFn||!connected()||!fnReady()||recSession)return;
 const x={id:num(),origin:page,key:hsDefault572(),stamp:presetState40()};
 ask('Hypershift одним нажатием',`<div class="hsDialog572">
 <div class="hsHead572"><div><small>Текущий профиль ${x.id}</small><b>${esc(prefs.names[x.id-1])}</b></div>
 <label>Кнопка мыши<select id="hsButton572">${hsKeys572.map(k=>`<option value="${k}"${k===x.key?' selected':''}>${esc(mapNames40[k])}</option>`).join('')}</select></label></div>
 <p>В HS1 и HS2 первое нажатие включает слой Fn, следующее возвращает основной. Профиль, остальные кнопки и макросы остаются прежними.</p>
 <div id="hsDiff572" aria-live="polite"></div>
 <p class="hsHelp572" id="hsHint572"></p>
 <div class="hsFirmware572">${I('alert',19)}<p><b>Нужна прошивка HS1 или HS2.</b> На штатной прошивке и Dorsal A удерживайте Fn. PRO не устанавливает и не распознаёт эти модификации. На HS2 включение Fn даёт две вспышки, выключение — одну.</p></div>
 <label class="hsAccept572"><input type="checkbox" id="hsAccept572">На мыши установлена HS1 или HS2</label>
 <p id="hsWarning572" role="status"></p></div>`,'Проверить назначения',()=>{
   const reason=hsReason572(x);
   if(reason||!box.checked||box.disabled)return toast(reason||'Подтвердите наличие HS1 или HS2.',true);
   const patch={};
   setBinding(x.key,'fn',0,patch);
   setBinding(x.key,hsPair572(x.key)?defaultClick[x.key]:'off',1,patch);
   if(Object.keys(patch).length)apply({...x,patch});
 });
 const box=$('#hsAccept572'),choice=$('#hsButton572'),confirm=$('#modal [data-a=confirm]');
 const refresh=()=>{
   x.key=choice.value;
   const hold=hsPair572(x.key),base=dev.buttons?.[x.key],other=dev.fnButtons?.[x.key];
   const before=v=>v==='fn'?'Fn':esc(fullAction40(v));
   const standard=labelKey(defaultClick[x.key]),blocked=hsReason572(x);
   $('#hsDiff572').innerHTML=`<small>Слой</small><small>Сейчас</small><small>После записи</small>
    <b>Основной</b><span>${before(base)}</span><strong>Fn</strong>
    <b>Fn</b><span>${before(other)}</span><strong>${hold?esc(standard):'Отключить'}</strong>`;
   const replaces=hsSwitch572(x.key)?'Эта кнопка перестанет менять профиль. ':'';
   $('#hsHint572').textContent=hold?'Уже назначено Fn + Отключить. Чтобы вернуть удержание, восстановите на слое Fn действие «'+standard+'».':
      replaces+'В HS1 и HS2 действие «Отключить» на слое Fn задаёт переключение. Чтобы вернуть удержание, откройте эту настройку ещё раз и восстановите «'+standard+'» на слое Fn.';
   $('#hsWarning572').textContent=blocked;
   box.disabled=!!blocked;
   confirm.disabled=!!blocked||!box.checked;
   confirm.textContent=hold?'Проверить возврат к удержанию':'Проверить назначения';
 };
 choice.addEventListener('change',()=>{box.checked=false;refresh()});
 box.addEventListener('change',refresh);
 refresh();
}
