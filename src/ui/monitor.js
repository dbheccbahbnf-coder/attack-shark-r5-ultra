
function chart(points,maxY,msg){
 if(!points.length)return `<div class="empty">${msg}</div>`;
 const pt=points.map(([x,v])=>[+(x*880).toFixed(1),+(155-Math.min(1,v/maxY)*151).toFixed(1)]);
 const last=pt.at(-1),d=pt.map(p=>p.join(',')).join(' ');
 return `<svg viewBox="0 0 880 160" preserveAspectRatio="none"><defs><linearGradient id="shade" x2="0" y2="1"><stop stop-color="#c0fa48" stop-opacity=".25"/><stop offset="1" stop-color="#c0fa48" stop-opacity="0"/></linearGradient></defs><polygon fill="url(#shade)" points="${pt[0][0]},160 ${d} ${last[0]},160"/><polyline points="${d}" fill="none" stroke="#bcf548" vector-effect="non-scaling-stroke" stroke-linecap="round" stroke-linejoin="round" stroke-width="2"/><circle cx="${last[0]}" cy="${last[1]}" r="3" fill="#c0fa48"/></svg>`;
}
let range=1;
function battery(){
 let h=historyData,now=Date.now(),duration=range*86400000,list=h.points.filter(p=>p.time>=now-duration&&p.time<=now),t=h.remainingMinutes;
 const stamp=ms=>new Date(ms).toLocaleString('ru-RU',{day:'2-digit',month:'2-digit',hour:'2-digit',minute:'2-digit'});
 let from=now-duration,stamp0=stamp(from),label=t==null?'—':`${Math.floor(t/60)} ч ${Math.round(t%60)} мин`;
 return `${powerStage51()}<div class="cols"><section class="panel stack chargeCard51"><div class="between">${heading('battery','Уровень заряда')}<span class="muted">${powerLabel54()}</span></div>
 <div class="bigNumber">${fmt(liveCharge51())}<span class="unit">${liveCharge51()==null?'':'%'}</span></div><div class="level">${Array.from({length:20},(_,i)=>`<i class="${i*5<(liveCharge51()||0)?'on':''}"></i>`).join('')}</div>
 ${setting('Уведомления','Предупреждать при 20% и 10%.',sw('pref:alerts',prefs.alerts,'Уведомления'))}</section>
 <section class="panel stack">${heading('clock','Осталось примерно')}<div class="bigNumber">${label}</div><p>${t==null?'Для прогноза нужно не менее 30 минут непрерывной работы без зарядки и трёх снижений уровня. При нестабильном расходе время не рассчитывается.':'Оценка по расходу за текущий сеанс. Частота опроса и интенсивность движения влияют на время работы.'}</p>${goBtn('profiles','Экономия заряда')}</section></div>
 <section class="panel"><div class="between">${heading('diag','История заряда')}<div class="options">${[1,7,30].map(n=>`<button data-a="range:${n}" class="${check(n===range)}">${n===1?'24 ч':n+' дней'}</button>`).join('')}</div></div>
 <div class="chart history57">${chart(list.map(p=>[(p.time-from)/duration,p.battery]),100,'За этот период данных нет.')}</div>
 <div class="between axis"><span>${stamp0}</span><span>${list.length?`Последнее показание · ${stamp(list.at(-1).time)} · ${list.at(-1).battery}%`:'Сейчас'}</span></div><p>Показания хранятся на этом компьютере до 30 дней. Для накопления истории оставляйте приложение работающим в трее.</p></section>`;
}
function diag(){
 return `<section class="panel"><div class="between">${heading('diag','События движения')}<div class="row mini">${btn('reset','Сбросить','refresh','quiet')}${btn('start','Начать тест','play','primary',busy)}</div></div>
 <div class="row wrap" style="margin-top:14px;gap:24px"><div class="value"><span id="rate">—</span><span class="unit">Гц</span></div><span class="muted">Пик　<b id="peak">—</b></span><span class="muted">Событий　<b id="moves">0</b></span><span class="muted">Время　<b id="elapsed">0 с</b></span><span class="small" id="source"></span></div>
 <div id="chart" class="chart"></div><div class="between axis"><span id="scale"></span><span id="spread"></span><span>Последние 12 с · окно 500 мс</span></div><p id="diagNote"></p></section>
 <section class="panel"><div class="between">${heading('buttons','Кнопки и колесо')}<span class="muted" id="wheel"></span></div>
 <table><thead><tr><th>Кнопка</th><th>Нажатия</th><th>Повторы ≤ 250 мс</th><th>Из них ≤ 40 мс</th></tr></thead><tbody id="counts"></tbody></table>
 <p>Очень быстрые повторы могут указывать на дребезг. Для проверки делайте одиночные щелчки с паузами.</p></section>`;
}
let prevGen=null;
function paintTest(){
 if(page!=='diag')return;
 let d=test,max=Math.max(1000,Math.ceil((d.peak||0)/1000)*1000),s=$('#main [data-a=start],#main [data-a=stop]');
 if(!s)return;
 if((s.dataset.a==='start')===!!d.active)s.outerHTML=btn(d.active?'stop':'start',d.active?'Остановить':'Начать тест',d.active?'stop':'play',d.active?'outline':'primary',!d.active&&busy);
 else s.disabled=!!busy&&!d.active;
 $('#source').textContent=d.source||'';
 $('#diagNote').textContent=d.error||(d.active&&!d.foreground?'Верните фокус окну для продолжения.':'Быстро двигайте мышью по кругу. Частота событий Windows может отличаться от выбранной частоты опроса.');
 $('#scale').textContent='0 – '+max+' Гц';
 let series=graph.filter(n=>n>0).sort((a,b)=>a-b);
 const quantile=q=>series[Math.floor((series.length-1)*q)];
 $('#spread').textContent=series.length>=12?'При движении · медиана '+quantile(.5)+' Гц · P10–P90 '+quantile(.1)+'–'+quantile(.9)+' Гц':'';
 $('#spread').title='Диапазон центральных 80% отсчётов, без нулей. Для сравнения поддерживайте равномерное движение.';
 $('#rate').textContent=fmt(d.hz);$('#peak').textContent=fmt(d.peak)+' Гц';$('#elapsed').textContent=Math.floor(d.elapsed||0)+' с';$('#moves').textContent=d.moves||0;
 $('#chart').innerHTML=chart(graph.flatMap((v,i)=>v==null?[]:[[(96-graph.length+i)/95,v]]),max,d.active?'Двигайте мышью в активном окне':'Нажмите «Начать тест» и двигайте мышью');
 $('#counts').innerHTML=['Левая','Правая','Колесо','Назад','Вперёд'].map((l,i)=>`<tr class="${d.held?.[i]?'held':''}"><td>${l}</td><td>${d.clicks?.[i]||0}</td><td>${d.rapid?.[i]||0}</td><td class="${d.bounce?.[i]?'amber':''}">${d.bounce?.[i]||0}</td></tr>`).join('');
 $('#wheel').textContent='Прокрутка　↑ '+(d.wheelUp||0)+'　 ↓ '+(d.wheelDown||0);
}
function command(a){
 if(a==='tapFn')return hsSetup572();
 if(a==='ledUnlock'){deviceAccess571();return}
 if(['storeList','storeOpen','storeCreate','backup','restore','refresh'].includes(a)&&!deviceAccess571())return;
 if(a==='onboard50'&&page==='storage'&&!busy){onboardOpen=!onboardOpen;render();if(onboardOpen){const panel=$('.onboard50');panel?.scrollIntoView({block:'start'});if(panel&&window.proMotion?.full())panel.animate([{opacity:.55,transform:'translateY(7px)'},{opacity:1,transform:'none'}],{duration:225,easing:'ease-out'})}return}
 if(a.startsWith('rx-'))return receiverAction(a);
 if(a.startsWith('cal-'))return calibrateAction(a);
 if(a.startsWith('lab-'))return labAction(a);
 if(a.startsWith('side-'))return sideAction(a);
 if(a.startsWith('mc-'))return macroAction(a);
 if(a==='editMacro')return openForButton();
 if(recSession)return;
 if(macroTask&&!['min','max','close'].includes(a))return toast('Дождитесь ответа мыши.');
 let [op,k,arg]=a.split(':');
 if(['min','max','close','quit','refresh','start','stop','reset','restore'].includes(op)){post(op);return}
 switch(op){
 case 'trackingRead':requestTracking();break;
 case 'trackingToggle':toggleTracking();break;
 case 'cancel':cancel();break;
 case 'confirm':{const fn=confirmFn;storePreview='';cancel();fn?.();break}
 case 'gear':fastPreset(k);break;
 case 'storeList':case 'storeOpen':case 'storeCreate':if(!busy&&connected())post(op);break;
 case 'paletteReset':setField('dpiColors',dev.dpiColors);render();break;
 case 'openButtons':navigate('buttons');break;
 case 'discard':discard();render();break;
 case 'apply':apply();break;
 case 'backup':backup();break;
 case 'profile':setSlot(+k);break;
 case 'key':pickingSlot=false;editButton=k;render();break;
 case 'layer':setLayer(+k);break;
 case 'flipLayer':setLayer(1-buttonLayer);break;
 case 'shiftSides':shiftSides();break;
 case 'returnSides':shiftSides(true);break;
 case 'fnSetup':setLayer(0,'dpi');$('[data-select=bind]')?.focus();break;
 case 'slotPick':slotPick();break;
 case 'slotRead':if(!busy&&!sideTask&&issueMemory('macroList'))render();break;
 case 'slotCancel':pickingSlot=false;render();break;
 case 'normalClick':pickingSlot=false;setBinding(editButton,defaultClick[editButton]);render();break;
 case 'range':range=+k;render();break;
 case 'field':setField(k,+arg);render();break;
 case 'toggle':setField(k,!val(k));render();break;
 case 'stage':setField('stage',+k);render();break;
 case 'addStage':changeLevels(true);break
 case 'removeStage':changeLevels(false);break
 case 'pick':pickedProfile=+k;post('select');break;
 case 'unmap':prefs.apps[+k].splice(+arg,1);if(!prefs.apps.flat().length)prefs.auto=prefs.eco=false;save();render();break;
 case 'pref':{
   if(k==='auto'&&!prefs.auto){
     if(!prefs.apps.flat().length)return toast('Сначала добавьте EXE хотя бы в один профиль.',true);
     if(!guard())return;
     ask('Включить автопереключение?',`<p>Приложение будет менять активный профиль мыши по имени EXE. Для всех остальных программ выбран профиль ${prefs.fallback}. Переключение работает, пока R5 Ultra Pro запущена.</p>`,'Включить',()=>{prefs.auto=true;save();render()});return;
   }
   prefs[k]=!prefs[k];if(k==='auto')prefs.eco=false;save();render();break;
 }
 case 'eco':eco();break;
 }
}
document.addEventListener('click',e=>{
 const b=e.target.closest('button');
 if(!b||b.disabled)return;
 if(b.dataset.page){
    if(b.dataset.page==='buttons'&&b.dataset.layer!=null&&!sideWait()&&!sideTask&&!macroTask){
       buttonLayer=b.dataset.layer==='1'&&fnReady()?1:0;pickingSlot=false;
    }
    navigate(b.dataset.page);
 }
 else if(b.dataset.a)command(b.dataset.a);
});
document.addEventListener('change',e=>{
 const t=e.target,k=t.dataset.select,n=t.dataset.name;
 if(t.id==='dpiNumber')editDpi(t);
 if(t.id==='dpiNumberY'){editY(t);return}
 if(t.id==='lockDpi'){setBinding(editButton,'lock:'+Math.max(50,Math.min(42000,Math.round(Number(t.value)/50)*50)));render();return}
 if(k?.startsWith('mc-')){macroSelect(k,t.value);return}
 if(n!=null){prefs.names[+n]=t.value.trim()||'Профиль '+(+n+1);t.value=prefs.names[+n];save();let o=$('[data-select=fallback]')?.options[+n];if(o)o.textContent=(+n+1)+' · '+t.value;}
 if(t.id==='slotCount'){slotChange('slotCount',t.value);return}
 if(!k||k==='syncSource'||k==='syncOnly')return;
 if(k==='slotMode'||k==='slotNumber'){slotChange(k,t.value);return}
 if(k==='corner'||k==='fallback'){prefs[k]=k==='corner'?t.value:+t.value;if(k==='fallback')prefs.eco=false;save();render();return}
 if(k==='bind'){if(t.value==='macro'){slotPick();return}pickingSlot=false;setBinding(editButton,t.value==='key'?'key:1:6':t.value==='lock'?'lock:800':t.value);render();return}
 if(k==='modifier'||k==='usage'){setBinding(editButton,'key:'+ $('[data-select=modifier]').value+':'+$('[data-select=usage]').value);render();return}
 setField(k,+t.value);updateBar();
});
document.addEventListener('input',e=>{if(e.target.id==='dpiSlider')editDpi(e.target);if(e.target.id==='dpiSliderY')editY(e.target)});
document.addEventListener('mousedown',e=>{
 if(e.button!==0||e.target.closest('button'))return;
 if(e.target.closest('#grip'))post('resize');
 else if(e.target.closest('.drag'))post(e.detail===2?'max':'drag');
});
window.addEventListener('keydown',e=>{
 if(e.key==='Escape'){if(confirmFn)cancel();else if(test.active)post('stop')}
 if(e.key==='Enter'&&e.target.matches('input'))e.target.blur();
 if(e.key==='Tab'&&confirmFn){e.preventDefault();const targets=[...$$('#modal select:enabled,#modal input:enabled,#modal button:enabled')],index=targets.indexOf(document.activeElement);targets[(index+(e.shiftKey?-1:1)+targets.length)%targets.length]?.focus()}
});
function receive({op,data:d}){
 if(op==='pulse')return pulseData(d);
 switch(op){
 case 'trackResult':trackingReply(d);break;
 case 'showBattery':navigate('battery');break;
 case 'hsPreview':hsReply573(d);break;
 case 'lamp':lampMessage55(d);break;
 case 'lampReading':lampReading55(d);break;
 case 'showReceiver':navigate('receiver');break;
 case 'receiver':receiverData(d);break;
 case 'firmwareFiles':receiverFiles(d);break;
 case 'showLab':navigate('lab');break;
 case 'showButtons':navigate('buttons');break;
 case 'sideResult':sideResponse(d);break;
 case 'storeProgress':storeStart(d);break;
 case 'storeResult':storeResult(d);break;
 case 'macroResult':if(d.action==='macroPut'||d.action==='macroDelete')storageData=null;macroResponse(d);break;
 case 'macroFile':loadFileSteps(d);break;
 case 'prefs':{
   const changed=!same(prefs,d);prefs=d;window.proMotion?.restore(prefs.motion||'full');
   if(changed)render();else chromeUI();break;
 }
 case 'device':{
   let old=dev;dev=d.state;receiverDevice(old,d.write);
   trackingValue=null;trackingDue=page==='sensor';
   if(trackingDue&&!busy)queueMicrotask(checkTracking);
   if(!connected()||!fnReady()||old.wired!==dev.wired||old.profile!==dev.profile){
     if(buttonLayer){buttonLayer=0;clearSides()}pickingSlot=false;
     if(drawer.fnButtons&&!fnReady()){discard();toast('Слой Fn недоступен. Черновик сброшен.',true)}
   }
   if(d.write){bank=null;bankError='';if(mcRead)staleMacro()}
   calibrateDevice();labDevice(old);lastSeen=Date.now();sideDevice(old,d.write);
   if(d.write||!connected()||old.wired!==dev.wired||old.profile!==dev.profile){storageData=null;storeMessage=''}
   if(storageData&&storageData.active===dev.profile)storageData.rows[dev.profile-1]=dev;
   if(old.wired!==dev.wired||old.profile!==dev.profile||!connected()){invalidateBank();}
   if(page==='macros'&&(recSession||macroTask)){chromeUI();break}
   if(d.write&&dev.ok){
      if(page==='macros'&&mcRead?.id&&!macroDirty()){mcPendingOpen=mcRead.id}
      discard();if(!d.automatic)toast("Настройки подтверждены мышью.");
      if(afterEco&&afterEco===dev.profile&&dev.hz===500){prefs.auto=true;prefs.eco=true;prefs.fallback=afterEco;save()}
      else if(prefs.eco&&dev.profile===prefs.fallback&&dev.hz!==500){prefs.eco=false;save()}
   }
   if(d.write){afterEco=null;if(!dev.ok)toast(dev.error||'Изменения не подтверждены.',true)}
   if(edits()&&(!connected()||slot!==dev.profile||old.wired!==dev.wired)){discard();toast('Подключение или профиль изменились. Несохранённые правки сброшены.',true)}
   if(!d.write&&dev.connected&&old.profile===dev.profile&&old.wired===dev.wired&&document.activeElement.matches('input,select')&&!['home','battery'].includes(page)){chromeUI();updateBar();break}
   if(page!=='diag'||!test.active)render();
   break;
 }
 case 'busy':
   const reread571=!d&&ledRefresh571;
   if(reread571)ledRefresh571=false;
   busy=d;chromeUI();paintLamp55();updateBar();sideStatus();receiverBusy();
   if(reread571&&page==='storage'&&!ledOwnsDevice571()&&connected()&&!storageData)post('storeList');
   if(page==='diag')paintTest();
   if(!busy&&['storage','profiles','buttons','sensor','lab','calibrate'].includes(page)&&!document.activeElement.matches('input,select')&&!confirmFn)render();
   for(const a of ['refresh','restore','eco'])for(const el of $$('main [data-a='+a+']'))el.disabled=!!busy||(a!=='refresh'&&!connected());
   if(!busy&&page==='buttons'&&!sideRows&&!sideError&&!sideTask&&connected())render();
   if(!busy&&page==='macros'&&!latchWait52&&!macroTask&&!recSession){if((mcPendingOpen||!bank&&!bankError)&&connected())requestBank();else updateMacroStatus()}
   if(!busy)for(const el of $$('main .pCard [data-a^="profile:"]'))el.disabled=!connected()||+el.dataset.a.split(':')[1]===num();
   if(!busy&&page==='sensor')checkTracking();
   if(busy==='write'&&!hs573)toast('Запись и проверка настроек…');
   break;
 case 'driver':driver=d;if(!recSession){if(page==='receiver')receiverBusy();else render()}break;
 case 'history':historyData=d;if(page==='battery')render();break;
 case 'picked':
   if(prefs.apps.flat().some(s=>s.toLowerCase()===d.toLowerCase()))return toast('Этот EXE уже привязан к профилю.',true);
   if(prefs.apps[pickedProfile].length>=30)return toast('В профиле уже 30 привязок.',true);
   prefs.apps[pickedProfile].push(d);save();render();break;
 case 'diag':
   if(prevGen!==d.generation){graph=[];prevGen=d.generation}
   if(d.active&&d.foreground){graph.push(d.hz);if(graph.length>96)graph.shift()}
   const activeChanged=test.active!==d.active;test=d;calibrateReading(d);labReading(d);paintTest();if(activeChanged){chromeUI();if(!test.active)receiverBusy()}break;
 case 'import':restore(d);break;
 case 'notice':toast(d);break;
 case 'error':if(latchWait52){latchWait52=null;pro40Status()}if(rxWaiting){rxWaiting=false;receiverBusy()}labPending='';calibrateError(d);afterEco=null;toast(d,true);break;
 }
}
if(native)native.addEventListener('message',e=>receive(e.data));
render();if(native)post('init');

