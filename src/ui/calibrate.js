"use strict";
// This screen only starts/stops the foreground Raw Input reader. All persistent
// changes go through the ordinary profile editor and its explicit confirmation.
icons.calibrate='M3 6h18v12H3z M7 6v5m5-5v7m5-7v5';
const calTabs={dpi:['calibrate','DPI по линейке'],click:['buttons','Дребезг'],lod:['sensor','Высота отрыва'],rate:['diag','Стабильность']};
const calInit=()=>({x:[],y:[],axis:'x',history:[],lod:null,stability:null,graph:[],error:'',tab:'dpi'});
let cal=calInit(),calIdentity='',calRun=null;
const calY=()=>dev.dpiY?.[dev.stage-1]??rawDpi();
const calSeparate=()=>Array.isArray(dev.dpiY)&&!same(dev.dpiY,dev.dpi);
const calTarget=axis=>axis==='x'?rawDpi():calY();
const calNumber=v=>v==null?'—':fmt(Math.round(v*10)/10);
const calUs=v=>v==null?'—':fmt(v/1000);
const calBlocked=()=>!connected()||!!busy||driver||!!calRun||test.active||edits()||sideDirty()||macroDirty();
const calAllowed=()=>cal.tab==='dpi'?!!(rawDpi()&&calY()):cal.tab==='click'?dev.debounce!=null:cal.tab==='rate'?rateList().includes(dev.hz):dev.lod!=null;
// A and B are session-only. They survive a refresh, a reconnect, or a manual
// change of report rate. The native reader is shared with the single measurement.
const calPair={A:null,B:null,view:false},calSpan=6000;
function calOpenStability(){
 if(calRun||confirmFn)return;
 cal.tab='rate';cal.error='';
 calPair.view=!!calPair.A;
 navigate('calibrate');
}
function calSample(d){
 const r=d.intervals,rate=dev.hz;
 const gap=r.gaps?.[r.rates?.indexOf(rate)];
 if(!Number.isInteger(r.count)||r.count<50||!Number.isFinite(r.spanMs)||r.spanMs<calSpan||
    ![r.p50,r.p99,gap,r.pauses].every(v=>Number.isInteger(v)&&v>=0)||r.p99<r.p50||gap>r.count)return null;
 return {
   rate,wired:!!dev.wired,x:rawDpi(),y:calY(),profile:num(),count:r.count,span:r.spanMs,
   signature:JSON.stringify([dev.wired,dev.mouseFw,dev.receiverFw,num(),dev.stage,rawDpi(),calY(),dev.angle,dev.sync,dev.ripple,dev.lod]),
   speed:(d.travelX+d.travelY)/r.spanMs,
   p50:r.p50/1000,p99:r.p99/1000,pauses:r.pauses,gaps:gap,
   events:r.count*1000/r.spanMs,late:gap*1000/r.count
 };
}
function calFinishPair(slot,d){
 const next=calSample(d);
 if(d.clicks.some(Boolean)||d.wheelUp||d.wheelDown||d.held.some(Boolean))
   return 'Повторите без щелчков и прокрутки. Отсчёт завершится автоматически.';
 if(!next)return 'Недостаточно данных. Повторите замер непрерывным движением в течение шести секунд.';
 calPair[slot]=next;
 if(slot==='A')calPair.B=null;
 calPair.view=true;
 return '';
}
function calAssessment(a,b){
 if(!b)return 'Повторите те же круги в том же темпе. Между замерами меняйте только расположение приёмника или только частоту опроса.';
 if(a.signature!==b.signature)return 'Различаются подключение, профиль или настройки сенсора. Для сравнения повторите серию при одинаковых условиях.';
 if(!a.speed||!b.speed||Math.max(a.speed,b.speed)>Math.min(a.speed,b.speed)*1.2)
   return 'Темп движения различается или не определён. Повторите B, сохраняя скорость и размер кругов.';
 if(a.pauses||b.pauses)return 'Есть паузы дольше 20 мс. Они исключены из частоты и процентилей. Повторите круги без остановок и проверьте, повторяются ли паузы.';
 if(a.rate!==b.rate)
   return 'Частоты опроса разные. Сравните долю интервалов длиннее двух периодов на тысячу. Меньшее значение означает меньше таких интервалов в этом замере.';
 const diff=+(b.p99-a.p99).toFixed(3);
 if(!diff)return 'P99 совпадает. Сравните число длинных интервалов на тысячу и повторите замеры в обратном порядке.';
 return 'В B значение P99 '+(diff<0?'меньше':'больше')+' на '+fmt(Math.abs(diff))+' мс. Меньший P99 означает более короткие интервалы на границе 99 %. Повторите в обратном порядке.';
}
const calDigits=(v,n=3)=>fmt(+v.toFixed(n));
function calRows(){
 return [['events','Событий/с',1],['p50','Медиана, мс',3],['p99','P99, мс',3],['pauses','Пауз > 20 мс',0],['late','> 2 периодов / 1000',2]];
}
function calSummaryText(){
 const {A:a,B:b}=calPair;
 if(!a)return '';
 const columns=b?[a,b]:[a];
 const row=(name,read)=>[name,...columns.map(read)].join('\t');
 return ['R5 · Windows Raw Input',b?'Показатель\tA\tB':'Показатель\tA',
  row('Подключение',x=>x.wired?'USB':'2,4 ГГц'),row('Опрос, Гц',x=>x.rate),
  row('DPI X / Y',x=>x.x+' / '+x.y),row('Интервалов',x=>x.count),row('Время движения, мс',x=>calDigits(x.span)),
  ...calRows().map(([k,label,n])=>row(label,x=>calDigits(x[k],n))),
  row('Длинных интервалов',x=>x.gaps),
  'Паузы > 20 мс исключены из времени движения, частоты событий и процентилей.'
 ].join('\n');
}
async function calCopySummary(){
 const text=calSummaryText();if(!text)return;
 try{await navigator.clipboard.writeText(text);toast('Сводка скопирована.')}
 catch{
    if(page!=='calibrate'||calRun||confirmFn)return;
    ask('Скопируйте сводку','<p>Выделенный текст можно скопировать через Ctrl+C.</p><textarea id="calText" rows="10" readonly>'+esc(text)+'</textarea>','Готово',()=>{});
    $('#calText').select();
 }
}
function calComparison(){
 const {A:a,B:b}=calPair;
 const column=(k,x)=>`<div class="calColumn"><b>${k}</b> ${x?`${x.rate} Гц<small>${x.wired?'USB':'2,4 ГГц'} · ${calDigits(x.span/1000,2)} с</small>`:'—'}</div>`;
 const rows=calRows().map(([k,label,n])=>{
   const high=Math.max(a[k],b?.[k]||0);
   const item=x=>!x?'<div>—</div>':`<div>${calDigits(x[k],n)}<i aria-hidden="true"><em style="width:${high?x[k]*100/high:0}%"></em></i></div>`;
   return `<div class="calPairRow"><span>${label}</span>${item(a)}${item(b)}</div>`;
 }).join('');
 return `<div class="calPairTable"><div class="calPairRow"><span>Опрос</span>${column('A',a)}${column('B',b)}</div>${rows}</div>
 <p class="calAdvice">${calAssessment(a,b)}</p>
 <div class="between calPairFooter">${btn('cal-copy','Скопировать','copy','link')}${btn('cal-clear','Очистить','trash','link')}</div>`;
}
function calPairGuide(){
 const blocked=calBlocked()||!calAllowed();
 if(calRun?.slot)return `<div class="calInstructions"><b class="lime">${calRun.slot==='A'?'Эталон A':'Замер B'} · 6 с</b><span>Продолжайте движение до автоматической остановки.</span></div>`;
 return `<div class="calInstructions"><div class="between wrap"><b>Сравнение A/B · по 6 с</b><div class="row mini">${btn('cal-pair:A','Эталон A','','outline',blocked)}${btn('cal-pair:B','Замер B','','outline',blocked||!calPair.A)}</div></div>
 <span>Повторяйте одинаковые круги без кликов. Меняйте только положение приёмника или частоту между замерами. Отсчёт остановится сам.${calPair.B?' Новый эталон заменит пару.':''}</span></div>`;
}

function calibrateDevice(){
 const id=connected()?JSON.stringify([dev.profile,dev.wired,dev.mouseFw,dev.receiverFw,dev.stage,dev.dpi,dev.dpiY,dev.hz,dev.lod,dev.angle,dev.ripple,dev.sync,dev.buttons]):'';
 if(id!==calIdentity){
   const tab=cal.tab;
   if(calRun)calibrateLeave();
   cal={...calInit(),tab};calIdentity=id;
 }
}
function calibrateLeave(){
 if(calRun){calRun=null;post('stop')}
}
function calFail(message){
 if(calRun&&test.active)post('stop');
 calRun=null;cal.error=message;
 if(page==='calibrate')render();
}
function calibrateError(message){if(calRun)calFail(message)}
function calStart(slot=null){
 if(slot&&(cal.tab!=='rate'||!['A','B'].includes(slot)||slot==='B'&&!calPair.A))return;
 if(calBlocked()||!calAllowed()||cal.tab==='lod')return;
 if(cal.tab==='dpi'&&cal[cal.axis].length===3)return;
 cal.error='';
 if(cal.tab==='rate'&&!slot)calPair.view=false;
 calRun={slot,phase:'starting',gen:null,snap:null,graph:[]};
 render();post('start');
}
function calEnd(){
 if(calRun?.phase!=='live'||calRun.slot&&!(calRun.snap?.intervals?.spanMs>=calSpan))return;
 calRun.phase='stopping';post('stop');
}
function calibrateReading(d){
 if(page!=='calibrate')return;
 // A cancelled or failed run may still be awaiting the native stop reply.
 if(!calRun){if(!d.active&&!confirmFn)render();return}
 if(d.error)return calFail(d.error);
 if(!d.active&&calRun.phase!=='stopping')return calFail('Замер прерван. Запустите его ещё раз.');
 if(!d.r5||d.r5Count!==1||d.rawWired!==dev.wired)return calFail('Для замера нужна одна R5 на выбранном подключении. Проверьте кабель или приёмник.');
 if(d.absolute)return calFail('Источник передаёт абсолютные координаты. Нужны относительные данные R5.');
 if((d.active&&!d.foreground)||d.sessions!==1)return calFail('Окно потеряло фокус. Повторите замер в активном окне.');
 if(calRun.gen!=null&&calRun.gen!==d.generation)return calFail('Устройство изменилось. Начните замер заново.');
 if(d.elapsed>60)return calFail('Прошла минута. Для нового замера нажмите «Начать».');
 calRun.gen=d.generation;calRun.snap=d;
 if(d.active){
   if(calRun.phase==='starting'){calRun.phase='live';render()}
   if(cal.tab==='rate'&&d.hz!=null){calRun.graph.push(d.hz);if(calRun.graph.length>96)calRun.graph.shift()}
   const live=$('#calLive');if(live)live.innerHTML=calReadout();
   if(cal.tab==='rate'&&$('#calResults'))$('#calResults').innerHTML=calResults();
   if(calRun.slot&&d.intervals?.spanMs>=calSpan)calEnd();
   return;
 }
 const run=calRun;calRun=null;
 if(!d.selectedR5)return calFail('Нет событий от R5. Повторите замер.');
 if(cal.tab==='dpi')calRuler(d);
 if(cal.tab==='click')calClicks(d);
 if(cal.tab==='rate'){
   if(!d.intervals||d.intervals.count<50||d.intervals.spanMs<3000)cal.error='Недостаточно движения. Быстро двигайте мышью по кругу не менее пяти секунд.';
   else {
     if(run.slot)cal.error=calFinishPair(run.slot,d);
     if(!cal.error){cal.stability=d.intervals;cal.graph=run.graph}
   }
 }
 render();
}
function calRuler(d){
 const axis=cal.axis,along=Math.abs(axis==='x'?d.dx:d.dy),cross=Math.abs(axis==='x'?d.dy:d.dx);
 const path=axis==='x'?d.travelX:d.travelY,target=calTarget(axis),value=along*2.54/20;
 if(d.clicks.some(Boolean)||d.wheelUp||d.wheelDown)cal.error='Во время прохода двигайте мышь без нажатий и прокрутки.';
 else if(d.moves<15||!Number.isFinite(value)||value<target*.7||value>target*1.3)cal.error='Проверьте длину прохода и активную ступень DPI. Повторите замер ровно на 20 см.';
 else if(cross>along*.10||path>along*1.1)cal.error='Замечено отклонение от оси или обратное движение. Повторите проход по прямой.';
 else if(cal[axis].length<3){
   cal[axis].push(value);
   if(cal[axis].length===3&&cal[axis==='x'?'y':'x'].length<3)cal.axis=axis==='x'?'y':'x';
 }
}
function calClickInfo(d,i){
 const n=d.clicks[i],rapid=d.rapid[i],bounce=d.bounce[i];
 return {n,bounce,clusters:n-rapid,fast:rapid-bounce};
}
function calClicks(d){
 const i=d.clicks[0]?0:1,record=calClickInfo(d,i);
 if(d.clicks.some((n,k)=>k!==i&&n)||d.wheelUp||d.wheelDown||d.held.some(Boolean)||d.releases?.[i]!==record.n)cal.error='Используйте только одну основную кнопку и отпустите её перед завершением.';
 else if(record.fast>0||record.bounce>record.clusters*.25)cal.error='Слишком частые повторы. Отключите TURBO и выдерживайте паузу в полсекунды между одиночными щелчками.';
 else if(record.clusters<20)cal.error='Сделайте не менее 20 отдельных щелчков одной кнопкой с паузами по полсекунды.';
 else {
   cal.history.unshift({...record,i,ms:dev.debounce});
   cal.history.length=Math.min(12,cal.history.length);
 }
}
function calMedian(axis){
 if(cal[axis].length!==3)return null;
 return [...cal[axis]].sort((a,b)=>a-b)[1];
}
function calDpiPlan(){
 const mx=calMedian('x'),my=calMedian('y'),split=calSeparate();
 if((!mx&&!my)||(!split&&(!mx||!my)))return {msg:'Для каждой оси нужны три прохода по 20 см. Расчёт использует медиану.'};
 if(['x','y'].some(k=>calMedian(k)&&(Math.max(...cal[k])-Math.min(...cal[k]))/calMedian(k)>.05))
   return {msg:'Разброс превышает 5 %. Повторите нестабильную серию по линейке.'};
 if(!split&&Math.abs(mx-my)/((mx+my)/2)>.05)
   return {msg:'Оси различаются более чем на 5 %. Проверьте направление и повторите замеры.'};
 const index=dev.stage-1,dpi=dev.dpi.slice(),dpiY=split?dev.dpiY.slice():dpi;
 const correct=(nominal,actual)=>Math.round(nominal*nominal/actual/50)*50;
 if(split){
   if(mx)dpi[index]=correct(rawDpi(),mx);
   if(my)dpiY[index]=correct(calY(),my);
 }else dpi[index]=correct(rawDpi(),(mx+my)/2);
 if([dpi[index],dpiY[index]].some(v=>v<50||v>42000||!Number.isFinite(v)))return {msg:'Расчётное значение выходит за диапазон 50–42 000 DPI.'};
 if(dpi[index]===rawDpi()&&dpiY[index]===calY())return {msg:'При шаге 50 DPI изменение не требуется.'};
 const target=split?'X '+dpi[index]+' · Y '+dpiY[index]:dpi[index];
 return {msg:'Поправка для ступени '+dev.stage+' · '+target+' DPI. После записи проверьте результат повторным замером.',patch:{dpi,...(split?{dpiY}:{}),stage:dev.stage}};
}
function calClickPlan(){
 const ms=dev.debounce,samples=[0,1].map(i=>cal.history.find(r=>r.ms===ms&&r.i===i));
 if(samples.some(r=>r?.bounce)){
   if(ms===15)return {msg:'При 15 мс повторы сохранились. Повторите тест вручную и проверьте переключатель.'};
   return {msg:'Есть повторные события. Попробуйте '+(ms+1)+' мс и проверьте обе кнопки ещё раз.',patch:{debounce:ms+1}};
 }
 if(samples.some(r=>!r))return {msg:'Проверьте обе кнопки отдельными сериями. Фильтр у профиля общий.'};
 if(!ms||cal.history.some(r=>r.ms===ms-1&&r.bounce))return {msg:'Обе серии без быстрых повторов. Оставьте '+ms+' мс.'};
 return {msg:'Обе серии без быстрых повторов. Можно проверить '+(ms-1)+' мс. После записи повторите тест.',patch:{debounce:ms-1}};
}
function calLodPlan(){
 const choices=dev.lod07?[.7,1,2]:[1,2],i=choices.indexOf(dev.lod);
 if(i===-1||!cal.lod)return {msg:'Отметьте, как ведёт себя курсор на вашем коврике.'};
 if(cal.lod==='ok')return {msg:'Если при движении по коврику нет обрывов, а при подъёме курсор останавливается, оставьте текущую высоту.'};
 const next=choices[i+(cal.lod==='skip'?1:-1)];
 if(next==null)return {msg:'Достигнут предел настройки. Проверьте чистоту сенсора и поверхность коврика.'};
 return {msg:'Проверьте высоту '+fmt(next)+' мм. После записи повторите движения на том же коврике.',patch:{lod:next}};
}
function calPlan(){
 if(!connected()||!calAllowed())return {msg:'После чтения профиля здесь появятся подсказки.'};
 return cal.tab==='dpi'?calDpiPlan():cal.tab==='click'?calClickPlan():cal.tab==='lod'?calLodPlan():null;
}
function calibrateAction(a){
 if(page!=='calibrate'||confirmFn)return;
 if(a==='cal-end')return calEnd();
 if(a==='cal-cancel'){calibrateLeave();render();return}
 if(calRun)return;
 const [op,key]=a.split(':');
 if(op==='cal-start')return calStart();
 if(cal.tab==='rate'){
   if(op==='cal-pair')return calStart(key);
   if(op==='cal-copy')return calCopySummary();
   if(op==='cal-clear'){
      calPair.A=calPair.B=null;calPair.view=false;
      cal.stability=null;cal.graph=[];
   }
   if(op==='cal-view'&&calPair.A)calPair.view=key==='pair';
 }
 if(op==='cal-stage'){
   if(calBlocked())return;
   const patch=calPlan()?.patch;
   if(patch)restore(patch);
   return;
 }
 cal.error='';
 if(op==='cal-tab'&&Object.hasOwn(calTabs,key))cal.tab=key;
 if(op==='cal-axis'&&['x','y'].includes(key))cal.axis=key;
 if(op==='cal-lod'&&['skip','lift','ok'].includes(key))cal.lod=key;
 if(op==='cal-reset'){
   if(cal.tab==='dpi')cal[cal.axis]=[];
   if(cal.tab==='click')cal.history=[];
   if(cal.tab==='rate'){cal.stability=null;cal.graph=[]}
   if(cal.tab==='lod')cal.lod=null;
 }
 render();
}
window.addEventListener('keydown',e=>{
 if(page!=='calibrate'||confirmFn||e.altKey||e.ctrlKey||e.metaKey||e.shiftKey)return;
 if(e.key==='Escape'&&calRun){e.preventDefault();e.stopImmediatePropagation();calibrateAction('cal-cancel');return}
 if(e.key!=='Enter'||cal.tab==='lod'||e.target.matches('input,select,button:not([data-a="cal-start"]):not([data-a="cal-end"])'))return;
 e.preventDefault();if(!e.repeat)calRun?calEnd():calStart();
},true);
function calReadout(){
 const d=calRun?.snap,axis=cal.axis,mid=calMedian(axis);
 if(cal.tab==='dpi'){
   const v=d?Math.abs(axis==='x'?d.dx:d.dy)*2.54/20:null;
   return `<div class="calRuler"><div class="calMeasure">${I(axis==='x'?'next':'arrowUp',22)}<b>20</b> см · ${axis.toUpperCase()}</div><div class="calMarks"></div><div class="between small">${[0,5,10,15,20].map(v=>`<span>${v}</span>`).join('')}</div></div>
   <div class="between calRead"><span>${d?'При ходе на 20 см':mid?'Медиана':'Последний проход'}</span><b>${calNumber(d?v:mid??cal[axis].at(-1))} DPI</b></div>`;
 }
 if(cal.tab==='click'){
   return `<div class="calCounter">${['ЛКМ','ПКМ'].map((l,i)=>{const r=d?calClickInfo(d,i):cal.history.find(r=>r.ms===dev.debounce&&r.i===i);return `<div><span>${l}</span><b>${r?.clusters??'—'} <small>/ 20</small></b><small>Повторы ≤ 40 мс · ${r?.bounce??'—'}</small></div>`}).join('')}</div>`;
 }
 const ap=d?calRun.graph:cal.graph,max=Math.max(dev.hz||1000,...ap);
 const pending=calRun?.slot,ms=Math.min(calSpan,d?.intervals?.spanMs||0);
 const timer=pending?`<div class="calTimer between"><span>Движение · ${calRun.slot}</span><progress max="${calSpan}" value="${ms}"></progress><b>${calDigits((calSpan-ms)/1000,1)} с</b></div>`:'';
 return `${timer}<div class="chart">${chart(ap.map((v,i)=>[i/95,v]),max,'События движения · до 12 секунд')}</div>
 <div class="between calRead"><span>${d?'Окно 500 мс':'Пик на графике'}</span><b>${fmt(d?d.hz:ap.length?Math.max(...ap):null)} Гц</b></div>`;
}
function calResults(){
 if(cal.tab==='dpi'){
   return `<table class="calTable"><thead><tr><th>Проход</th><th>X · DPI</th><th>Y · DPI</th></tr></thead><tbody>
   ${[0,1,2].map(n=>`<tr><td>0${n+1}</td><td>${calNumber(cal.x[n])}</td><td>${calNumber(cal.y[n])}</td></tr>`).join('')}
   <tr class="lime"><td>Медиана</td><td>${calNumber(calMedian('x'))}</td><td>${calNumber(calMedian('y'))}</td></tr>
   <tr><td>Установлено</td><td>${fmt(rawDpi())}</td><td>${fmt(calY())}</td></tr></tbody></table>`;
 }
 if(cal.tab==='click'){
   return `<table class="calTable"><thead><tr><th>Фильтр</th><th>Кнопка</th><th>Щелчки</th><th>≤ 40 мс</th></tr></thead>
   <tbody>${cal.history.slice(0,5).map(r=>`<tr><td>${r.ms} мс</td><td>${r.i?'ПКМ':'ЛКМ'}</td><td>${r.clusters}</td><td class="${r.bounce?'amber':'lime'}">${r.bounce}</td></tr>`).join('')||'<tr><td colspan="4">Серий пока нет</td></tr>'}</tbody></table>
   <p>Лишние нажатия с интервалом до 40 мс могут указывать на дребезг. Сравните результаты двух серий.</p>`;
 }
 if(cal.tab==='lod'){
   return `<div class="calLod"><span>Текущая высота</span><strong>${fmt(dev.lod)} <small>мм</small></strong></div><p>Доступно · ${(dev.lod07?[.7,1,2]:[1,2]).map(fmt).join(' / ')} мм</p><p>Рекомендация основана на вашем наблюдении. Измерить высоту подъёма через Raw Input нельзя.</p>`;
 }
 if(!calRun&&calPair.view&&calPair.A)return calComparison();
 const r=calRun?calRun.snap?.intervals:cal.stability;
 const gap=r?.gaps?.[r.rates?.indexOf(dev.hz)],limit=dev.hz?calUs(2000000/dev.hz):'—';
 const entries=[['Событий/с',r?.spanMs?calDigits(r.count*1000/r.spanMs,1):'—'],['Интервалы',fmt(r?.count)],['P10 / P50',calUs(r?.p10)+' / '+calUs(r?.p50)+' мс'],['P90 / P99',calUs(r?.p90)+' / '+calUs(r?.p99)+' мс'],['Дольше '+limit+' мс',fmt(gap)],['Паузы > 20 мс',fmt(r?.pauses)]];
 return `<div class="calStats">${entries.map(([k,v])=>`<div class="between"><span>${k}</span><b>${v}</b></div>`).join('')}</div><p>Порог равен двум периодам опроса. Паузы свыше 20 мс считаются отдельно. Длинные интервалы могут возникать при замедлении движения или обработке данных Windows.</p>`;
}
function calibratePage(){
 const tab=cal.tab,locked=!!calRun,allowed=calAllowed(),plan=calPlan(),axis=cal.axis;
 const view=tab==='rate'&&calPair.A&&!locked?
 `<div class="options calViews">${btn('cal-view:single','Последний замер','',check(!calPair.view))}${btn('cal-view:pair','Сравнение A/B','',check(calPair.view))}</div>`:'';
 const content={
  dpi:['Калибровка по линейке','На каждой оси сделайте три прохода. Поставьте мышь у отметки 0 на линейке и нажмите Enter. Когда появится «Замер», пройдите ровно 20 см без поворота и снова нажмите Enter.','Замеры по осям'],
  click:['Одиночные щелчки','Отпустите боковые кнопки и выключите TURBO. Нажмите Enter и сделайте 20 одиночных щелчков ЛКМ или ПКМ на счётчике с паузой в полсекунды. Завершите через Enter.','История серий'],
  lod:['Подбор под коврик','Проведите мышью по коврику, затем приподнимите и переставьте её. Повторите три раза и выберите наблюдение.','Высота отрыва'],
  rate:['Равномерность движения','Для одиночного замера нажмите Enter, быстро двигайте мышью по кругу 5–10 секунд и снова нажмите Enter.','Интервалы Windows']
 }[tab];
 const hint=!connected()?esc(dev.error||'Подключите R5 по USB или через приёмник 2,4 ГГц.'):driver?driverMsg:!allowed?'Параметр не считан. Обновите показания мыши.':edits()||sideDirty()||macroDirty()?'Завершите или отмените правки перед замером.':'';
 const tabs=Object.entries(calTabs).map(([k,[ic,t]])=>`<button data-a="cal-tab:${k}" aria-pressed="${tab===k}" class="${check(tab===k)}"${off(locked)}>${I(ic,17)} ${t}</button>`).join('');
 const options=tab==='dpi'?`<div class="options calAxis">${['x','y'].map((k,i)=>btn('cal-axis:'+k,(i?'Y · Вертикаль':'X · Горизонталь')+'　'+cal[k].length+'/3','',check(k===axis),locked)).join('')}</div>`:'';
 const manual=`<div class="calChoices">${[['skip','Курсор замирает на коврике'],['lift','Курсор движется при подъёме'],['ok','Всё работает стабильно']].map(([k,t])=>btn('cal-lod:'+k,t,cal.lod===k?'check':'',check(cal.lod===k),!!hint)).join('')}</div>`;
 const actions=locked?btn('cal-cancel','Отменить','','quiet')+(calRun.slot?'':btn('cal-end','Завершить · Enter','stop','primary',calRun.phase!=='live')):
 btn('cal-reset',tab==='dpi'?'Сбросить '+axis.toUpperCase():'Сбросить','refresh','quiet')+btn('cal-start','Начать · Enter','play','primary',calBlocked()||!allowed||tab==='dpi'&&cal[axis].length===3);
 return `<div class="options calTabs">${tabs}</div>
 ${hint?banner(hint,true):`<div class="between calHead"><span>Профиль ${num()} · ${activeName()}</span><span>${dev.wired?'USB':'2,4 ГГц'}　·　${fmt(dev.hz)} Гц　·　Фильтр ${fmt(dev.debounce)} мс</span></div>`}
 <div class="calGrid">
 <section class="panel calGuide">${heading(calTabs[tab][0],content[0])}${calRun?.slot?'':'<p>'+content[1]+'</p>'}
 ${tab==='rate'?calPairGuide():''}
 ${tab==='lod'?manual:`${options}<div id="calLive" class="${locked?'recording':''}">${calReadout()}</div>
 <div class="between wrap calControls"><span class="small ${locked?'lime':''}">${locked?'● Замер · Esc для отмены':'Raw Input · R5'}</span><div class="row mini">${actions}</div></div>`}
 ${cal.error?`<p role="status" class="amber">${esc(cal.error)}</p>`:''}</section>
 <section class="panel calSummary">${heading('diag',content[2])}${view}<div id="calResults">${calResults()}</div>
 ${plan?`<div class="calPlan"><p>${plan.msg}</p>${plan.patch?btn('cal-stage','В редактор сенсора','next','outline',calBlocked()):''}</div>`:''}</section>
 </div>
 <div class="calFoot">${I('chip',16)}${tab==='rate'?'P50 — медиана. 99 % интервалов укладываются в P99. Паузы свыше 20 мс учитываются отдельно. По событиям Windows нельзя определить уровень сигнала или потерю радиопакетов.':'Результаты остаются в текущем сеансе. Для записи параметра в мышь откройте редактор и нажмите «Применить».'}</div>`;
}