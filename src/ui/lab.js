"use strict";
icons.lab='M9 3h6m-5 0v7L4 19a1.5 1.5 0 0 0 1.3 2.2h13.4A1.5 1.5 0 0 0 20 19l-6-9V3M7 15h10m-6 3h.5m2-5h.1';
let axisOpen=false;
const axisSplit=()=>axisOpen||!!(val('dpiY')&&!same(val('dpi'),val('dpiY')));
function axisControls(){
 if(!dev.dpiY||!val('stage'))return '';
 const separate=axisSplit(),y=val('dpiY')[stagePos];
 return `<div class="xyBox">
   <div class="between"><div class="row mini"><h3>Раздельные оси X / Y</h3><small class="xyTag">Тест</small></div>${sw('lab-axes',separate,'Раздельные оси X и Y',disabled())}</div>
   ${separate?`<div class="between"><div><h3>По вертикали · Y</h3><small>Верхняя шкала меняет X</small></div>
   <input id="dpiNumberY" aria-label="Значение DPI по вертикали" type="number" min="50" max="42000" step="50" value="${y}"></div>
   <input id="dpiSliderY" aria-label="Регулировка DPI по вертикали" type="range" min="50" max="42000" step="50" value="${y}">
   <p>Поддержка отдельных осей зависит от прошивки. После записи измерьте движение по X и Y. Выключение приравняет Y к X на всех ступенях.</p>`:''}</div>`;
}
function editY(input){
 if(!dev.dpiY||!axisSplit()||!connected())return;
 const y=val('dpiY').slice(),v=Math.max(50,Math.min(42000,Math.round(Number(input.value)/50)*50));
 if(!Number.isFinite(v))return;
 y[stagePos]=v;axisOpen=true;setField('dpiY',y);
 $('#dpiSliderY').value=v;$('#dpiNumberY').value=v;updateBar();
}
function changeLevels(add){
 const xs=val('dpi')?.slice(),ys=val('dpiY')?.slice();
 if(!xs||!val('stage')||(add?xs.length>=6:xs.length<=1))return;
 for(const list of [xs,ys].filter(Boolean)){
   if(add)list.push(Math.min(42000,list.at(-1)+400));else list.splice(stagePos,1);
 }
 setField('dpi',xs);if(ys)setField('dpiY',ys);
 setField('stage',add?xs.length:Math.min(stagePos+1,xs.length));render();
}
const syncGroups={levels:'DPI и ступень',poll:'Частота',surface:'Сенсор и отрыв',click:'Дребезг',idle:'Сон',palette:'Цвета DPI',baseKeys:'Основной слой',fnKeys:'Слой Fn'};
let syncOnly='';
const isSyncKey=k=>['baseKeys','fnKeys'].includes(k);
let syncSource=0,syncTargets=[],syncChoices=['levels','poll','surface','click'],syncStandard=false;
function syncPanel(){
 const src=syncSource||num(),lock=!connected()||busy||driver||edits()||macroDirty();
 const to=[1,2,3].filter(n=>n!==src);
 const opts=Object.fromEntries(prefs.names.map((name,i)=>[i+1,(i+1)+' · '+name]));
 return `<section class="panel syncPanel">
 <div class="between wrap">${heading('profiles','Перенос настроек')}${btn('lab-sync','Проверить изменения','next','outline',lock||!syncTargets.length||(!syncChoices.length&&!syncStandard))}</div>
 <div class="syncRow"><div class="syncFrom"><small>Из профиля</small>${select('syncSource',opts,src,!connected()||busy)}</div>${I('next',19,'muted')}
 <div class="syncTo"><small>В профили</small><div class="syncBtns">${to.map(n=>`<button data-a="lab-target:${n}" aria-pressed="${syncTargets.includes(n)}"${off(!connected()||busy)}>${I('check',15)}<span class="truncate">${esc(opts[n])}</span></button>`).join('')}</div></div></div>
 <div class="syncBtns syncGroups">${Object.entries(syncGroups).map(([k,v])=>`<button data-a="lab-group:${k}" aria-pressed="${syncChoices.includes(k)}"${off(!connected()||busy||k==='fnKeys'&&!fnReady())}>${v}</button>`).join('')}</div>
 ${syncChoices.some(isSyncKey)?`<div class="syncOnly"><b>Перенести назначения</b>${select('syncOnly',{'':'Все кнопки',middle:'Колесо',forward:'Передняя боковая',back:'Задняя боковая',dpi:'Кнопка DPI'},syncOnly,!connected()||busy)}
 <p>Для смены профиля по кругу выберите одну кнопку и перенесите её назначение в остальные профили. Макросы сохранят исходные номера. Для слоя Fn нужен модификатор на основном слое.</p></div>`:''}
 ${setting('Стандартные кнопки без макросов',syncStandard?'Сбросятся кнопки и прокрутка на обоих слоях. Все номера макросов останутся в памяти.':syncChoices.some(isSyncKey)?'Выбраны назначения для переноса. Сброс отменит их выбор.':'Выключено · назначения в выбранных профилях сохранятся.',sw('lab-standard',syncStandard,'Стандартные кнопки без макросов',!connected()||busy))}
 </section>`;
}
document.addEventListener('change',e=>{
 if(e.target.dataset.select==='syncOnly'){syncOnly=e.target.value;if(syncOnly)syncChoices=syncChoices.filter(isSyncKey);render();return}
 if(e.target.dataset.select!=='syncSource')return;
 syncSource=+e.target.value;syncTargets=[];syncStandard=false;render();
},true);
let labTab='memory',labMark=null,labCheck=null,labLost=false,labBack=false,labPending='',labFailed='',labChord=null;
const labPairDefs=[['ЛКМ + передняя',0,4,'forward'],['ПКМ + задняя',1,3,'back']];
function labDevice(old){
 if(!connected()||old.profile!==dev.profile||old.wired!==dev.wired){
   axisOpen=false;syncSource=0;syncTargets=[];syncStandard=false;syncOnly='';syncChoices=syncChoices.filter(k=>!isSyncKey(k));
   if(labMark&&(!connected()||dev.wired!==labMark.wired))labLost=true;
 }
 if(labMark&&labLost&&connected()&&labMark.wired===dev.wired)labBack=true;
}
function labResult(d){
 if(!labPending&&!d.kind?.startsWith('lab'))return false;
 if(d.kind==='error'){labFailed=d.error;labPending='';if(page==='lab')render();else toast(d.error,true);return true}
 if(!d.kind?.startsWith('lab'))return false;
 labFailed='';labPending='';
 if(d.kind==='labMark'){labMark={...d,time:new Date().toLocaleTimeString('ru-RU')};labLost=labBack=false;labCheck=null}
 if(d.kind==='labClear'){labMark=null;labLost=labBack=false;labCheck=null}
 if(d.kind==='labCompare')labCheck={...d.info,time:new Date().toLocaleTimeString('ru-RU'),reconnected:labBack};
 if(page==='lab')render();
 return true;
}
function labAction(action){
 const [op,k]=action.split(':');
 if(op==='lab-axes'){
   if(!dev.dpiY||!guard())return;
   if(axisSplit()){axisOpen=false;setField('dpiY',val('dpi').slice())}else axisOpen=true;
   render();return;
 }
 if(op==='lab-sync'){
   const source=syncSource||num(),targets=syncTargets.filter(n=>n!==source);
   if(!guard()||edits()||macroDirty()||!targets.length||(!syncChoices.length&&!syncStandard))return;
   post('storeSync',{guard:num(),source,targets,groups:syncChoices.slice(),standard:syncStandard,...(syncOnly&&syncChoices.some(isSyncKey)?{onlyKey:syncOnly}:{})});return;
 }
 if(op==='lab-standard'){syncStandard=!syncStandard;if(syncStandard){syncChoices=syncChoices.filter(k=>!isSyncKey(k));syncOnly=''}}
 if(op==='lab-target')syncTargets=syncTargets.includes(+k)?syncTargets.filter(x=>x!==+k):[...syncTargets,+k];
 if(op==='lab-group'){
    if(isSyncKey(k)){syncStandard=false;if(!syncChoices.some(isSyncKey))syncChoices=[]}
    syncChoices=syncChoices.includes(k)?syncChoices.filter(x=>x!==k):[...syncChoices,k];
    if(!syncChoices.some(isSyncKey))syncOnly='';
 }
 if(op==='lab-tab'){
   if(test.active)post('stop');
   labTab=k;
 }
 if(op==='lab-read'){
   if(!deviceAccess571())return;
   if(labPending||busy||test.active)return;
   if(k!=='labClear'&&(!connected()||edits()||macroDirty()||driver))return;
   labPending=k;labFailed='';if(k==='labCompare')labCheck=null;post(k);return;
 }
 if(op==='lab-chord'){
   if(!test.active&&!deviceAccess571())return;
   if(test.active)post('stop');
   else if(connected()&&!busy){
     labChord={seen:[false,false],stage:dev.stage,profile:num(),wired:dev.wired,r5:false};
     post('start');
   }return;
 }
 render();
}
function labReading(d){
 if(page!=='lab'||labTab!=='pairs'||!labChord)return;
 const end=labChord.active&&!d.active,refresh=labChord.active!==d.active||labChord.r5!==d.r5;
 labChord.active=d.active;labChord.r5=d.r5;
 let changed=false;
 if(d.active&&d.foreground&&d.r5)labPairDefs.forEach(([,a,b],i)=>{
   if(d.held?.[a]&&d.held?.[b]&&!labChord.seen[i]){labChord.seen[i]=true;changed=true}
 });
 if(refresh||changed)render();
 if(end&&connected()&&!busy&&!ledOwnsDevice571())post('refresh');
}
function labReport(){
 const r=labCheck;
 if(!r)return '';
 const detail=r.differences.map((list,i)=>list.length?'Профиль '+(i+1)+' · '+list.map(k=>fields[k]||k).join(', '):'').filter(Boolean);
 if(r.ids.length)detail.push('Изменились макросы № '+r.ids.join(', '));
 if(r.active!==r.was)detail.push('Активный профиль · '+r.was+' → '+r.active);
 if(r.firmware)detail.push('Изменилась версия прошивки');
 return `<div class="labReport"><div class="row mini ${detail.length?'amber':'lime'}">${I(detail.length?'alert':'check',18)}<b>${detail.length?'Есть различия':'Три профиля и все макросы совпадают'}</b></div>
 <p>${r.time} · ${r.reconnected?'Связь прерывалась':'Сравнение двух чтений'} · макросов ${r.count}</p>${detail.length?`<p>${detail.map(esc).join('<br>')}</p>`:''}</div>`;
}
function labMemory(){
 const lock=disabled()||edits()||macroDirty()||test.active||labPending;
 return `<div class="labGrid"><section class="panel stack">${heading('storage','Проверка после переподключения')}
 <p>Сравните три профиля, назначения кнопок${fnReady()?' обоих слоёв':''} и содержимое каждого номера макроса. Проверка только читает память.</p>
 <div class="labStep"><b>01</b><div><h3>Считайте настройки</h3><p>${labMark?'Снимок в '+labMark.time+' · профиль '+labMark.active+' · макросов '+labMark.count:'Контрольные данные останутся в оперативной памяти до выхода из PRO.'}</p>
 <div class="row mini wrap">${btn('lab-read:labMark',labMark?'Считать заново':'Запомнить состояние','storage',labMark?'outline':'primary',lock)}${labMark?btn('lab-read:labClear','Очистить','','quiet',busy):''}</div></div></div>
 <div class="labStep"><b>02</b><div><h3>Переподключите мышь</h3><p>${labBack?'Связь восстановлена. Можно сравнить настройки.':'Дождитесь окончания чтения, выключите мышь и включите её с тем же подключением. Подвигайте мышью.'}</p></div></div>
 <div class="labStep"><b>03</b><div><h3>Сравните показания</h3><p>${labMark&&connected()&&labMark.wired!==dev.wired?'Верните исходное подключение.':'Можно сравнить и без выключения. Прерывание связи само по себе не доказывает перезапуск.'}</p>
 ${btn('lab-read:labCompare','Сравнить с мышью','refresh','primary',lock||!labMark||labMark.wired!==dev.wired)}</div></div>
 ${labReport()}</section>
 <section class="panel stack">${heading('bolt','Измеренная скорость')}
 <p>Обе боковые кнопки · приёмник 2,4 ГГц · версии 00.00.12.00. Результаты предыдущих замеров без PRO.</p>
 <div class="labRates">${[['40 + 40 мс','9,52'],['5 + 5 мс','28,57'],['1 + 1 мс','37,04'],['TURBO MAX','80']].map(([label,v],i)=>`<div><div class="between"><span>${label}</span><b>${v} /с</b></div><div class="labTrack"><i style="width:${[11.9,35.71,46.3,100][i]}%"></i></div></div>`).join('')}</div>
 <p>В TURBO MAX за один цикл проходят два нажатия. Интервалы чередуются примерно через 10 и 15 мс.</p>
 ${goBtn('buttons','Настроить повторы','next','outline')}</section></div>`;
}
function labPairs(){
 const has=labChord?.profile===num()&&labChord?.wired===dev.wired;
 return `<section class="panel stack"><div class="between wrap">${heading('buttons','Одновременное удержание')}
 ${btn('lab-chord',test.active?'Остановить':'Начать проверку',test.active?'stop':'play',test.active?'outline':'primary',!test.active&&(!connected()||busy||edits()||macroDirty()))}</div>
 <p>Используйте профиль со стандартными боковыми кнопками. Удерживайте по две кнопки над полем ниже. Проверка показывает, видит ли Windows обе кнопки R5 одновременно. Для запуска действия через Fn сначала удерживайте назначенную кнопку Fn. Этот тест рассчитан на стандартные назначения.</p>
 <div class="pairArea">${I('buttons',34)}<b>${test.active?test.r5?'Держите курсор здесь':'Ожидание событий R5':'Область проверки'}</b></div>
 ${labPairDefs.map(([name,,,side],i)=>setting(name,dev.buttons?.[side]===side?'Штатное назначение':'Назначение изменено или не считано',`<b class="${has&&labChord.seen[i]?'lime':'muted'}">${has&&labChord.seen[i]?'Обе видны':'Нет замера'}</b>`)).join('')}
 <p>По данным производителя, ПКМ и задняя боковая через 3 секунды могут переключить DPI. Для короткой проверки достаточно секунды.${has?' Ступень до теста · '+fmt(labChord.stage)+', сейчас · '+fmt(dev.stage)+'.':''}</p></section>`;
}
function labPage(){
 return `<section class="panel labHeader"><div class="row"><div class="labIcon">${I('lab',29)}</div><div><h2>R5 ULTRA · Прошивка</h2><p>${connected()?dev.wired?'Кабель USB-C':'Приёмник 2,4 ГГц':'Подключите мышь или разбудите её движением'}</p></div></div>
 <div><small>Мышь</small><b>${esc(dev.mouseFw||'—')}</b></div><div><small>Приёмник</small><b>${esc(dev.receiverFw||'—')}</b></div></section>
 <div class="options labTabs">${[['memory','Память'],['pairs','Сочетания'],['features','Возможности']].map(([key,title])=>`<button data-a="lab-tab:${key}" class="${check(key===labTab)}" aria-pressed="${labTab===key}">${title}</button>`).join('')}</div>
 ${driver?banner(driverMsg,true):labFailed?banner(esc(labFailed),true):edits()||macroDirty()?banner('Завершите правки перед проверкой.',true):''}
 ${labTab==='memory'?labMemory():labTab==='pairs'?labPairs():`<section class="panel">${heading('chip','Что хранится в R5')}
 ${setting('Кнопки, повторы и серии','Запуск одной кнопкой или через Fn. Режим хранится в назначении, а шаги в общей памяти мыши.',goBtn('buttons','Кнопки'))}
 ${setting('Параметры сенсора','DPI, фильтр, частота, высота отрыва. Для раздельных осей нужна физическая проверка.',goBtn('calibrate','Калибровка'))}
 ${setting('Три профиля','FPS, производительность и экономия меняют параметры выбранного профиля. Его цвет виден при переключении DPI.',goBtn('profiles','Профили'))}
 ${setting('HYPER SHIFT · второй слой',fnReady()?'Оба слоя активного профиля прочитаны. Нажмите и удерживайте Fn, затем нужную кнопку. Все кнопки Fn открывают один слой.':'Нужна R5 Ultra с прошивкой 00.00.12.00 и успешное чтение второго слоя.',goBtn('buttons','Кнопки'))}
 ${setting('Переход между профилями и частотами','Эти циклы и удержание Fn проверены в эмуляторе прошивки. Для перехода по профилям настройте одну кнопку во всех трёх. Проверьте срабатывание без PRO.',goBtn('profiles','Профили'))}
 ${setting('Smart Wheel и Smart DPI','Во втором слое прокрутке можно назначить громкость. Временный DPI действует, пока удерживается назначенная кнопка. Проверьте срабатывание без PRO.',goBtn('buttons','Кнопки'))}
 ${setting('Удержание, двойное нажатие и сочетания','Отдельные действия по длительности или двойному нажатию и независимые модификаторы не найдены. Все кнопки Fn открывают один слой.','')}
 ${setting('Заряд цветом, снижение частоты по заряду, отдельный дребезг','В эмуляторе при 15% и ниже индикатор мигает красным. Запрос заряда кнопкой, смена частоты по заряду и Rapid Trigger на R5 не подтверждены. Задержка дребезга общая для профиля.','')}
 <p>PRO меняет настройки устройства. Обновление прошивки не выполняется. Для правил по EXE, уведомлений и оверлея нужен запущенный PRO.</p></section>`}`;
}