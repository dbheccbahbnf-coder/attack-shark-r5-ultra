"use strict";
// This view is shared by PRO and the standalone, read-only R5 Meter.
let pulseLast=null,pulseExpected=0,pulsePending=false,pulseWait=false;
const pulseStandalone=!!document.getElementById('meterRoot');
function pulseEsc(v){return String(v??'').replace(/[<>&"']/g,x=>({'<':'&lt;','>':'&gt;','&':'&amp;','"':'&quot;',"'":'&#39;'}[x]))}
function pulseNum(n){return Number(n).toLocaleString('ru-RU',{maximumFractionDigits:2})}
function pulseGraph(row,i){
 const dt=(row.dt||[]).slice(-80);
 if(!dt.length)return '<div class="pEmpty">После двух нажатий появится график</div>';
 const hi=Math.max(10,...dt)*1.13;
 const xy=dt.map((ms,j)=>[dt.length===1?150:j/(dt.length-1)*300,85-ms/hi*80]);
 const points=xy.map(([x,y])=>x.toFixed(2)+','+y.toFixed(2)).join(' ');
 const band=85-row.p50/hi*80;
 return `<svg viewBox="0 0 300 92" preserveAspectRatio="none" aria-label="Интервалы в миллисекундах">
 <defs><linearGradient id="pGrad${i}" x1="0" x2="0" y1="0" y2="1"><stop stop-color="currentColor" stop-opacity=".28"/><stop offset="1" stop-color="currentColor" stop-opacity=".01"/></linearGradient></defs>
 <path d="M0 22H300 M0 45H300 M0 68H300" stroke="#39404a" stroke-dasharray="2 3" fill="none"/>
 <path d="M0 ${band}H300" stroke="currentColor" opacity=".55" stroke-dasharray="4 4"/>
 <polygon points="0,91 ${points} 300,91" fill="url(#pGrad${i})"/><polyline points="${points}" fill="none" vector-effect="non-scaling-stroke" stroke="currentColor" stroke-width="2"/>
 <circle cx="${xy.at(-1)[0]}" cy="${xy.at(-1)[1]}" r="2.6" fill="currentColor"/></svg>`;
}
function pulseBody(){
 const d=pulseLast||{},on=d.active;
 const summary=[0,1].map(i=>{
   const r=d.rows?.[i]||{},valid=r.n>1&&r.span>0,avail=i?d.keyboard:d.mouse;
   const mismatch=pulseExpected-(r.n||0);
   let check=pulseExpected&&r.n&&!(r.live&&on)?(mismatch>0?'Меньше на '+mismatch:mismatch<0?'Больше на '+(-mismatch):'Серия совпала'):'';
   const status=d.error?'Прервано':avail===false?'Нет источника':on&&r.live?'Идёт серия':r.n?'Серия '+r.run:'Ожидание';
   const warning=r.orphans||r.repeats||r.held&&!on||d.error;
   const grade=valid&&r.dt.length>=5?pulseNum(r.p90-r.p10)+' мс':'—';
   const stats=[['Полных нажатий',r.n||0],['Длительность¹',valid?pulseNum(r.span/1000)+' с':'—'],['Медиана',valid?pulseNum(r.p50)+' мс':'—'],['Разброс P90−P10',grade]];
   return `<section class="pCard40"><div class="pRow"><h3>${i?'Пробел':'Левая кнопка'}</h3><span class="pTag">${status}</span></div>
    <div class="pMetric">${valid?pulseNum(r.rate):'—'} <small>${i?'наж./с':'кликов/с'}</small></div>
    <div class="pStats">${stats.map(([a,b])=>`<div><small>${a}</small><b>${b}</b></div>`).join('')}</div>
    <div class="pRow pGraphLabel"><span>Интервал · мс</span><span>${valid?'Макс. '+pulseNum(r.longest)+' мс':''}</span></div>
    <div class="pPlot">${pulseGraph(r,i)}</div>
    <div class="pFoot ${warning||check&&mismatch?'pWarn':''}">${warning?'Замер неполный · проверьте серию':check||(r.live&&on?'Остановите повтор для сверки':r.n?'Полные циклы нажатия и отпускания':'Считаются события только от R5')}</div>
    ${r.orphans||r.repeats||r.held&&!on?`<small>Повторных нажатий без отпускания · ${r.repeats}. Отпусканий без пары · ${r.orphans}. ${r.held&&!on?'Кнопка не отпущена.':''}</small>`:''}
   </section>`;
 }).join('');
 return `<div class="pPair">${summary}</div>
 <div class="pSub">¹ От первого до последнего нажатия. График показывает до 80 последних интервалов, разброс — до 160. Сравнение серии показывает разницу со введённым числом. По нему нельзя установить причину потерь.</div>`;
}
function pulsePage(){
 return `<section class="pView40"><div class="pTop"><div><div class="pKicker">R5 ULTRA &nbsp; / &nbsp; RAW INPUT</div><h2>Скорость и стабильность повторов</h2>
 <p>Проверяйте кнопки по очереди. Пауза 0,8 с отделяет одну серию от следующей.</p></div>
 <div class="pControls"><label>Ожидается в серии<input type="number" inputmode="numeric" id="pulseExpected" min="1" max="510" step="1" placeholder="Без цели" value="${pulseExpected||''}"></label>
 <button type="button" class="pStart" data-pulse="start">${pulseLast?'Новый замер':'Начать замер'}</button></div></div>
 <div class="pAlert" role="status">${pulseEsc(pulseLast?.error||'')}</div><div id="pulseResult">${pulseBody()}</div>
 <p class="pTip">${pulseStandalone?'Этот счётчик работает отдельно от PRO. Он не меняет настройки и не запускает макросы.':'Для проверки при закрытой PRO запустите «R5 Meter.exe» из той же папки.'} Перед выходом остановите TOGGLE повторным нажатием. Завершите замер клавишей Esc.</p></section>`;
}
function pulseLeave(){
 if(pulseLast?.active||pulsePending)post('pulseStop');
 pulsePending=false;document.getElementById('pulseCover')?.remove();
}
function pulseData(data){
 pulsePending=false;pulseLast=data;
 if(!pulseStandalone&&page!=='pulse'){if(data.active)post('pulseStop');return}
 let cover=document.getElementById('pulseCover');
 if(data.active){
    if(!cover){
       cover=document.createElement('div');cover.id='pulseCover';cover.tabIndex=-1;
       cover.setAttribute('role','dialog');cover.setAttribute('aria-modal','true');
       cover.innerHTML='<section class="pView40"><div class="pRow pRun"><div><div class="pKicker" id="pulseSource"></div><h2 id="pulseState"></h2></div><b>Esc · завершить</b></div><p class="pAlert" role="status"></p><div id="pulseLive"></div><p class="pTip">Держите указатель в центре. Не нажимайте ЛКМ вручную. Для остановки TOGGLE повторите исходное нажатие или сочетание. Esc останавливает только измерение.</p></section>';
       document.body.append(cover);cover.focus({preventScroll:true});
       for(const name of ['click','auxclick','contextmenu','mousedown','mouseup','dblclick'])cover.addEventListener(name,e=>{e.preventDefault();e.stopPropagation()});
    }
    cover.querySelector('#pulseState').textContent=!data.ready?'Приготовьтесь…':data.rows?.some(r=>r.live)?'Идёт замер':'Можно нажимать боковые кнопки';
    cover.querySelector('#pulseSource').textContent='R5 ULTRA  /  '+data.source+(pulseExpected?'   ·   ожидается '+pulseExpected:'');
    if(!data.rows?.some(r=>r.live))pulseWait=false;
    cover.querySelector('.pAlert').textContent=data.error||(pulseWait?'Остановите повтор и подождите 0,8 с. Затем нажмите Esc ещё раз.':'');
    cover.querySelector('#pulseLive').innerHTML=pulseBody();
 }else{
    cover?.remove();
    if(pulseStandalone)document.getElementById('meterRoot').innerHTML=pulsePage();else render();
 }
}
document.addEventListener('keydown',e=>{
 if(!document.getElementById('pulseCover'))return;
 if(['Space','Enter','Tab','Escape'].includes(e.code)){e.preventDefault();e.stopImmediatePropagation()}
 if(e.code==='Escape'&&!e.repeat){
    if(pulseLast?.rows?.some(r=>r.live)){
       pulseWait=true;
       const note=document.querySelector('#pulseCover .pAlert');
       if(note)note.textContent='Остановите повтор и подождите 0,8 с. Затем нажмите Esc ещё раз.';
       if(!pulseLast.rows.some(r=>r.held&&r.stuck))return;
    }
    post('pulseStop');
 }
},true);
document.addEventListener('change',e=>{
 if(e.target.id!=='pulseExpected')return;
 pulseExpected=e.target.checkValidity()?+e.target.value||0:0;
 const dest=document.getElementById('pulseResult');if(dest)dest.innerHTML=pulseBody();
});
document.addEventListener('click',e=>{
 if(!e.target.closest('[data-pulse="start"]')||pulsePending||pulseLast?.active)return;
 const field=document.getElementById('pulseExpected');
 if(!field.reportValidity())return;
 if(!pulseStandalone&&(busy||macroTask||sideTask||test.active||confirmFn||recSession))return toast('Дождитесь окончания операции.',true);
 pulseExpected=+field.value||0;pulseWait=false;pulsePending=true;
 document.activeElement?.blur();post('pulseStart');
});
if(pulseStandalone){
 document.getElementById('meterRoot').innerHTML=pulsePage();
 window.chrome.webview.addEventListener('message',e=>pulseData(e.data));
}