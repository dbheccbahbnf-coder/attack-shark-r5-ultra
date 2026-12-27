"use strict";
icons.storage='M3 5.5C3 1 21 1 21 5.5S3 10 3 5.5M3 5.5v13c0 4.5 18 4.5 18 0v-13M3 12c0 4.5 18 4.5 18 0';
icons.sun='M12 7a5 5 0 1 0 .01 0M12 2v2m0 16v2M2 12h2m16 0h2M4.93 4.93l1.42 1.42m11.3 11.3 1.42 1.42M4.93 19.07l1.42-1.42m11.3-11.3 1.42-1.42';
icons.crosshair='M12 4a8 8 0 1 0 .01 0M12 1v6m0 10v6M1 12h6m10 0h6M12 11v2';
fields.dpiColors='Цвета DPI';fields.receiverLed='Индикатор приёмника';
let storageData=null,storeMessage='',storeFailure=false,storeProgress='',storePreview='',storeLast=0;
function hexColor(rgb){return '#'+Number(rgb).toString(16).padStart(6,'0').toUpperCase()}
function showValue(k,v){
 if(typeof v==='boolean')return v?'Вкл.':'Выкл.';
 if(k==='dpiColors')return v.map(c=>`<i class="swatch" title="${hexColor(c)}" style="--sw:${hexColor(c)}"></i>`).join('');
 if(k==='dpi'||k==='dpiY')return v.join(' · ');
 return esc(fmt(v));
}
// The indicator is a six-entry DPI palette, not a persistent RGB preset.
const colorOptions40=[['Зелёный',0x00ff00],['Красный',0xff0000],['Синий',0x0000ff],['Голубой',0x00ffff],['Фиолетовый',0xd342ff],['Янтарный',0xffaa00]];
const dpiModes40={one800:[800],one1600:[1600],pair800:[800,1600],pair1600:[1600,3200]};
const deviceProfiles40={
 fps:{title:'FPS',dpi:[800,1600],hz:4000,debounce:1,lod:0.7,sleep:300,color:0x00ff00},
 performance:{title:'Производительность',dpi:[1600,3200],hz:8000,debounce:0,lod:0.7,sleep:600,color:0xff0000},
 eco:{title:'Экономия',dpi:[1600],hz:500,debounce:3,lod:1,sleep:60,color:0x0000ff}
};
function deviceProfile40(k){
 const {dpi,hz,debounce,lod,sleep,color}=deviceProfiles40[k];
 const settings={dpi:dpi.slice(),stage:1,hz:dev.wired?Math.min(hz,1000):hz,debounce,lod:dev.lod07?lod:1,sleep};
 if(dev.dpiY)settings.dpiY=dpi.slice();
 if(dev.dpiColors?.length===6)settings.dpiColors=Array(6).fill(color);
 return settings;
}
function palette(){
 const colors=val('dpiColors'),ok=Array.isArray(colors)&&colors.length===6;
 const block=!!disabled();
 return `<div class="lights">
 <div class="between"><p>Цвета ступеней DPI</p>${ok?btn('paletteReset','Отменить правку','','link',!drawer.dpiColors):''}</div>
 ${ok?`<div class="palette">${colors.map((c,i)=>`<label class="picker${check(i===stagePos)}" title="Уровень ${i+1} · ${hexColor(c)}"><input type="color" aria-label="Цвет DPI ${i+1}" data-rgb="${i}" value="${hexColor(c)}"><span>0${i+1}</span></label>`).join('')}</div>
 <div class="profileColor40"><b>Цвет профиля</b><div class="colorButtons40">
 ${colorOptions40.map(([name,c])=>`<button data-a="gear:rgb${c}" style="--chip:${hexColor(c)}" aria-label="Все ступени · ${name}" title="${name}" aria-pressed="${colors.every(v=>v===c)}"${off(block)}></button>`).join('')}
 <label title="Свой цвет всех ступеней"><input type="color" id="allColor40" aria-label="Свой цвет всех ступеней" value="${hexColor(colors[stagePos]??colors[0])}"${off(block)}><span>+</span></label>
 </div></div><small>Один цвет для всех шести ступеней. Индикатор мигает при смене DPI.</small>`:'<p>Палитра не считана. Обновите показания.</p>'}
 <div class="quickDpi40"><b>DPI PRO</b><div>${Object.entries(dpiModes40).map(([k,arr])=>btn('gear:'+k,arr.join(' / '),'','outline'+check(same(arr,val('dpi'))&&(!dev.dpiY||same(arr,val('dpiY')))),block||!dev.dpi||!dev.stage||edits())).join('')}</div></div>
 <small>Готовый набор из одной или двух ступеней для обеих осей.</small></div>`;
}
function fastPreset(k){
 if(!connected()||busy)return;
 if(k.startsWith('rgb')){
    const rgb=Number(k.slice(3));
    if(!disabled()&&val('dpiColors')?.length===6&&colorOptions40.some(([,c])=>c===rgb)){setField('dpiColors',Array(6).fill(rgb));render()}
    return;
 }
 if(edits())return toast('Завершите текущие правки или отмените их.',true);
 let patch;
 if(Object.hasOwn(deviceProfiles40,k))patch=deviceProfile40(k);
 else if(Object.hasOwn(dpiModes40,k)){
    patch={dpi:dpiModes40[k].slice(),stage:1};
    if(dev.dpiY)patch.dpiY=patch.dpi.slice();
 }
 else switch(k){
 case 'aim':patch={buttons:{middle:'lock:400'}};break;
 case 'wheel':patch={buttons:{middle:'middle'}};break;
 case 'fixed':if(rawDpi()==null)return;patch={dpi:[rawDpi()],stage:1};if(dev.dpiY)patch.dpiY=[dev.dpiY[dev.stage-1]];break;
 case 'legacyFps':patch={dpi:[3200],stage:1,hz:dev.wired?1000:2000,sleep:180,lod:1,angle:false,ripple:false};break;
 case 'work':patch={hz:500,sleep:60,buttons:{forward:'key:1:6',back:'key:1:25'}};break;
 case 'legacyEco':patch={hz:500,sleep:60};break;
 default:return;
 }
 restore(patch);
}
function gear(){
 const dis=busy||!connected()||edits()||driver;
 const note=[dev.wired?'По USB максимум 1000 Гц.':'',!dev.lod07?'Отрыв 0,7 мм не подтверждён, выбран 1 мм.':'',dev.dpiColors?.length!==6?'Палитра не считана и останется прежней.':''].filter(Boolean).join(' ');
 return `<section class="panel stack gear"><div class="between wrap">${heading('bolt','Готовые настройки')}<span class="small">${connected()?'Для профиля '+num():'Подключите мышь'}</span></div>
 <div class="thirds">${Object.entries(deviceProfiles40).map(([k,item])=>{
   const p=deviceProfile40(k);
   return `<button class="gearCard tuning40" data-a="gear:${k}" style="--tint:${hexColor(item.color)}"${off(dis)}>
     <span class="name40"><i></i>${item.title}</span><strong>${p.dpi.join(' / ')} DPI</strong>
     <b>${p.hz} Гц · ${p.debounce} мс</b>
     <small>Отрыв ${fmt(p.lod)} мм · сон ${p.sleep/60} мин</small>
   </button>`;
 }).join('')}</div>
 <p class="small">Выберите профиль выше, затем шаблон. Сверьте изменения и нажмите «Применить». Кнопки и макросы сохранятся. Цвет виден при смене DPI.${connected()&&note?' '+note:''}</p>
 <div class="classic40"><b>Другие варианты</b>
 ${btn('gear:legacyFps','3200 DPI','crosshair','quiet',dis)}
 ${btn('gear:legacyEco','500 Гц и сон 1 мин','leaf','quiet',dis)}
 ${btn('gear:work','Работа · замена боковых на Ctrl+C / V','kbd','quiet',dis)}</div></section>`;
}
function profileSummary(r,i){
 const n=i+1,active=connected()&&num()===n,d=r?.dpi?.[r.stage-1],items=r?.buttons;
 const props=[['DPI',fmt(d)+(r?.dpiY&&r.dpiY[r.stage-1]!==d?' × '+fmt(r.dpiY[r.stage-1]):'')],['Частота',r?.hz?r.hz+' Гц':'—'],['Отрыв',r?.lod?fmt(r.lod)+' мм':'—'],['Передняя',items?labelKey(items.forward):'—'],['Задняя',items?labelKey(items.back):'—'],['Колесо',items?labelKey(items.middle):'—']];
 if(r?.fnButtons){
    const src=changeable.filter(k=>r.buttons?.[k]==='fn').map(k=>btnNames[k]);
    props.push(['Кнопка Fn',src.join(', ')||'Не назначена'],['Fn + передняя',labelKey(r.fnButtons.forward)],['Fn + задняя',labelKey(r.fnButtons.back)],['Fn + колесо',labelKey(r.fnButtons.middle)]);
 }
 return `<section class="panel slotCard${check(active)}"><div class="between"><span class="eyebrow">ПРОФИЛЬ 0${n}</span>${active?'<span class="liveTag">Активен</span>':I('chip',16,'muted')}</div><h2 class="truncate">${esc(prefs.names[i])}</h2>
 ${props.map(([t,v])=>`<div class="between keyStat"><span>${t}</span><b class="truncate" title="${esc(v)}">${esc(v)}</b></div>`).join('')}
 <div class="slotPalette">${r?.dpiColors?showValue('dpiColors',r.dpiColors):'—'}</div></section>`;
}
const recover40={profile:0,layer:'buttons',button:'forward'};
const keyNames40={forward:'Передняя боковая',back:'Задняя боковая',middle:'Нажатие колеса',dpi:'Кнопка DPI',wheelUp:'Прокрутка вверх',wheelDown:'Прокрутка вниз'};
function keyRecovery40(available){
 const ready=available&&fnReady()&&!driver;
 const options=(name,title,entries,choice)=>`<label><small>${title}</small><select aria-label="${title}" data-recover="${name}"${off(!ready)}>${Object.entries(entries).map(([k,v])=>`<option value="${k}"${String(choice)===k?' selected':''}>${esc(v)}</option>`).join('')}</select></label>`;
 return `<section class="panel recover40">${heading('buttons','Восстановить одну кнопку')}
 <div class="recoverFields40">
 ${options('profile','Профиль',Object.fromEntries(prefs.names.map((n,i)=>[i+1,(i+1)+' · '+n])),recover40.profile||num())}
 ${options('layer','Слой',{buttons:'Основной',fnButtons:'Fn'},recover40.layer)}
 ${options('button','Кнопка',keyNames40,recover40.button)}
 ${btn('storeKey','Выбрать копию','import','outline',!ready)}</div>
 <small>${!fnReady()?'Дождитесь чтения обоих слоёв. ':''}Из файла .r5backup будет взято одно назначение в том же профиле. Макросы должны уже быть в памяти под теми же номерами.</small>
 </section>`;
}
document.addEventListener('change',e=>{
 const field=e.target.dataset.recover;
 if(field&&Object.hasOwn(recover40,field))recover40[field]=field==='profile'?+e.target.value:e.target.value;
 if(e.target.id==='allColor40'&&!disabled()&&val('dpiColors')?.length===6){
   setField('dpiColors',Array(6).fill(parseInt(e.target.value.slice(1),16)));render();
 }
});
document.addEventListener('click',e=>{
 const b=e.target.closest('button[data-a=storeKey]');
 if(!b||b.disabled||page!=='storage'||!fnReady()||edits()||macroDirty()||!guard())return;
 const selected=f=>document.querySelector('[data-recover="'+f+'"]').value;
 post('storeKey',{guard:num(),profile:+selected('profile'),layer:selected('layer'),button:selected('button')});
});
function archiveBind40(v){
 if(!v?.startsWith('macro:'))return labelKey(v);
 const [,id,mode,count]=v.split(':');
 return '№'+id+' · '+(mode==='1'?'циклов '+count:mode==='2'?'удержание':'вкл. / выкл.');
}

// Interpret the assignments already read by MemorySummary. No additional device commands.
let onboardOpen=false;
function onboardSummary(rows){
 const byId=new Map(),notes=[],fn=[],cycle=[];
 let refs=0,partial=false;
 const defaults={...Object.fromEntries(Object.keys(btnNames).map(k=>[k,k])),dpi:'dpiUp',wheelUp:'scrollUp',wheelDown:'scrollDown'};
 for(const [i,row] of rows.entries()){
   const n=i+1,source=changeable.filter(k=>row.buttons?.[k]==='fn');
   const known=Object.keys(btnNames).every(k=>typeof row.buttons?.[k]==='string');
   const second=Object.keys(btnNames).every(k=>typeof row.fnButtons?.[k]==='string');
   if(!known||!second){partial=true;notes.push('Профиль '+n+' · Не все назначения прочитаны. Повторите чтение профилей.')}
   fn.push(known?(source.map(k=>keyNames40[k]).join(' / ')||'Не назначена'):'Нет данных');
   const routes=[];
   for(const layer of ['buttons','fnButtons']){
     const special=layer==='fnButtons';
     for(const [key,value] of Object.entries(row[layer]||{})){
       if(!Object.hasOwn(btnNames,key)||typeof value!=='string')continue;
       const name=(special?'Fn + ':'')+(keyNames40[key]||btnNames[key]);
       const blocked=special&&known&&!source.some(s=>s!==key);
       if(blocked&&value!==defaults[key]&&value!=='fn'&&value!=='none'&&value!=='disabled'){
         notes.push('Профиль '+n+' · '+name+' → '+archiveBind40(value)+'. '+(source.length?'Для этого действия нужна Fn на другой кнопке.':'На основном слое нет Fn.'));
       }
       if(!blocked&&(!special||known)&&(value==='profilePrev'||value==='profileNext'))routes.push(name+(value==='profilePrev'?' ←':' →'));
       const match=/^macro:(\d+):/.exec(value);
       if(!match)continue;
       refs++;const id=Number(match[1]);
       if(!byId.has(id))byId.set(id,[]);
       byId.get(id).push({label:'П'+n+' · '+name,blocked});
     }
   }
   cycle.push(routes);
 }
 if(!partial&&cycle.some(r=>r.length))cycle.forEach((v,i)=>{if(!v.length)notes.push('Профиль '+(i+1)+' · Нет доступной кнопки перехода в другой профиль. Для возврата может потребоваться PRO.')});
 return {byId,refs,fn,cycle,notes,partial};
}
function onboardPanel(rows){
 const {byId,refs,fn,cycle,notes,partial}=onboardSummary(rows);
 const shared=[...byId.values()].filter(r=>r.length>1).length;
 return `<section class="panel onboard50">
 <div class="between wrap">${heading('chip','Работа без PRO')}<span class="${notes.length?'amber':'lime'}">${notes.length?'Проверьте назначения · '+notes.length:'Назначения считаны'}</span></div>
 <div class="onboardTotals">${[['Назначений макросов',refs],['Разных номеров',byId.size],['Общих номеров',shared]].map(([k,v])=>`<div><b>${v}</b><span>${k}</span></div>`).join('')}</div>
 <p>${partial?'Итог по доступным данным. ':''}Это ссылки на номера в мыши. Изменение общего макроса затрагивает все его кнопки. Содержимое номеров проверяется в разделе «Макросы».</p>
 ${[...byId.entries()].sort(([a],[b])=>a-b).map(([id,list])=>`<div class="onboardSlot"><b>№${id}</b><div>${list.map(s=>`<span class="${s.blocked?'amber':''}">${esc(s.label)}</span>`).join('')}</div></div>`).join('')}
 <div class="onboardRoute"><small>Профиль</small><small>Удерживать для Fn</small><small>Смена профиля</small>
 ${fn.map((s,i)=>`<b>0${i+1} · ${esc(prefs.names[i])}</b><span>${esc(s)}</span><span>${esc(cycle[i].join(' / ')||'—')}</span>`).join('')}</div>
 ${notes.length?`<div class="onboardNotes">${notes.map(s=>`<p>${esc(s)}</p>`).join('')}</div>`:''}
 <div class="between wrap"><p>Это проверка схемы кнопок. Проверьте переходы на мыши с закрытой PRO.</p>${goBtn('buttons','К кнопкам')}</div>
 </section>`
}
function storage(){
 const loaded=connected()&&storageData?.active===num();
 const available=connected()&&!busy&&!edits()&&!macroDirty(),local=dev.wired?'USB-C':'2,4 ГГц';
 return `${!connected()?banner('Для чтения подключите R5 Ultra по USB или через приёмник.',true):driver?banner(driverMsg,true):''}
 <section class="panel vault"><div class="between wrap"><div class="row"><div class="vaultMark">${I('storage',24)}</div><div><h2>Память R5 Ultra</h2><p>Три профиля · ${fnReady()?'оба слоя кнопок':'основные кнопки'} · макросы</p></div></div>
 <div class="row mini wrap">${btn('storeCreate','Создать копию','export','primary',!available)}${btn('storeOpen','Восстановить','import','outline',!available)}</div></div>
 <div class="vaultFoot row mini">${I('lock',15)}<span>Файл .r5backup защищён вашей учётной записью Windows на этом компьютере.</span></div></section>
 ${storeMessage?banner(esc(storeMessage),storeFailure):''}
 <div class="panel between wrap onboardAction"><div><h2>${I('chip',19)} Проверка назначений</h2><p>Общие макросы, доступность Fn и смена профилей</p></div>${btn('onboard50',onboardOpen&&loaded?'Свернуть':'Работа без PRO','profiles','outline',!loaded||busy)}</div>
 ${onboardOpen&&loaded?onboardPanel(storageData.rows):''}
 ${keyRecovery40(available)}
 ${edits()||macroDirty()?banner('Завершите редактирование перед созданием или восстановлением копии.',true):''}
 <div class="between wrap"><div class="row mini">${heading('profiles','На устройстве')}<small>${loaded?'Считано в '+new Date(storeLast).toLocaleTimeString('ru-RU'):''}</small></div>${btn('storeList','Считать все профили','refresh','outline',!connected()||busy)}</div>
 <div class="thirds">${prefs.names.map((n,i)=>profileSummary(loaded?storageData.rows[i]:(connected()&&i+1===num()?dev:null),i)).join('')}</div>
 <div class="panel between wrap fwRow"><div class="row mini">${I('chip',18,'lime')} Мышь <b>${esc(dev.mouseFw||'—')}</b></div><div class="row mini">${I('wifi',18,'lime')} Приёмник <b>${esc(dev.receiverFw||'—')}</b></div><span class="small">${connected()?local:'Нет связи'}</span></div>
 <p class="small">Имена профилей, выбор по EXE, оверлей и история заряда остаются в Windows. Для восстановления используйте тот же тип подключения, что и при создании копии.</p>`;
}
function storeStart(s){
 storeProgress=s;
 let el=$('#storeWait');
 if(!el){el=document.createElement('div');el.id='storeWait';el.className='dialogShade';document.body.appendChild(el)}
 el.innerHTML=`<div class="panel stack progressBox" role="status"><div class="row">${I('refresh',21,'spin lime')}<h2>${esc(s)}</h2></div><p>Не отключайте R5 Ultra до завершения операции.</p></div>`;
}
function storeChanges(d){
 return d.changes.map((list,i)=>{if(!list.length)return '';
  const row=d.rows[i];
  return `<section class="planRow"><h3>Профиль ${i+1}</h3>${list.map(k=>{
    const field=k.split('.')[0],b=['buttons','fnButtons'].includes(field)?k.split('.')[1]:null;
    const old=d.previous?.[i];
    const target=b?esc(archiveBind40(row[field]?.[b])):showValue(k,row[k]);
    const current=old?(b?esc(archiveBind40(old[field]?.[b])):showValue(k,old[k])):'';
    const value=old?`<span class="before40">${current} → </span>${target}`:target;
    return `<div class="between"><span>${esc(b?(field==='fnButtons'?'Fn + ':'')+btnNames[b]:fields[k]||k)}</span><b>${value}</b></div>`;
  }).join('')}</section>`;
 }).join('');
}
function storeResult(d){
 storeProgress='';$('#storeWait')?.remove();
 if(!d)return;
 if(d.latch){latchResult52(d);return}
 if(labResult(d))return;
 if(d.kind==='error'&&rxWaiting){rxWaiting=false;rxLights=null;rxScanQueued=page==='receiver';receiverBusy()}
 if(d.lights&&d.kind!=='error'){receiverPlan(d);return}
 storeFailure=d.kind==='error';storeMessage='';
 const legacy=d.legacy?'В этой копии нет слоя Fn. Текущие назначения Fn останутся без изменений.':'';
 if(d.kind==='list'){storageData=d.info;storeLast=Date.now()}
 if(d.kind==='saved')storeMessage='Сохранено и проверено · '+d.name+' · профилей 3 · макросов '+d.count+' · привязок '+d.links;
 if(d.kind==='equal')storeMessage=d.single?'Назначение кнопки уже совпадает. Запись не требуется.':d.sync?'Выбранные настройки уже совпадают.':'Все записи копии уже есть на мыши. Изменения не нужны.';
 if(d.kind==='restored'){syncTargets=[];syncStandard=false;syncOnly='';syncChoices=syncChoices.filter(k=>!isSyncKey(k));clearSides();storeMessage=(d.single?'Назначение одной кнопки восстановлено и проверено. Активен профиль ':'Настройки подтверждены повторным чтением. Активен профиль ')+d.active+'.';storageData=null;invalidateBank()}
 if(legacy&&['equal','restored'].includes(d.kind))storeMessage+=' '+legacy;
 if(d.kind==='error'){storageData=null;storeMessage=d.error;invalidateBank()}
 if(page==='storage')render();else{if(page==='profiles'&&d.sync)render();if(storeMessage)toast(storeMessage,storeFailure)}
 if(d.kind==='preview'){
   storePreview=d.id;
   if(d.single){
     const n=d.changes.findIndex(row=>row.length>0);
     const layers=d.rows[n],path=d.changes[n][0];
     const [layer,key]=path.split('.');
     const fn=Object.keys(layers.buttons).filter(k=>layers.buttons[k]==='fn');
     const inaccessible=layer==='fnButtons'&&!fn.some(k=>k!==key);
     const removingLast=layer==='buttons'&&!fn.length&&d.previous?.[n]?.buttons?.[key]==='fn';
     ask('Восстановить одну кнопку?',`${storeChanges(d)}
        <p>Другие назначения, настройки и содержимое макросов сохранятся. Перед записью PRO создаст контрольную копию.</p>
        ${n+1!==d.active?`<p>Для записи PRO временно переключит профиль и затем вернёт №${d.active}.</p>`:''}
        ${inaccessible?'<p class="amber">Чтобы пользоваться этим назначением, установите Fn на другую кнопку основного слоя.</p>':''}
        ${removingLast?'<p class="amber">В этом профиле не останется кнопки Fn. Действия второго слоя сохранятся, но будут недоступны до нового назначения Fn.</p>':''}`,
        'Восстановить кнопку',()=>{if(guard())post('storeApply',d.id);else post('storeCancel')});
     return;
   }
   if(d.sync){
     ask('Перенести настройки?',`<p>PRO временно переключит профили и вернёт активный №${d.active}. Содержимое макросов останется прежним.</p>
       ${storeChanges(d)}<p>Проверьте назначения. При обрыве связи возможна частичная запись. Перед записью PRO сохранит контрольный файл на компьютере.</p>`,
       'Записать в мышь',()=>{if(guard())post('storeApply',d.id);else post('storeCancel')});
     return;
   }
   ask('Восстановить настройки?',`${legacy?'<p class="amber">'+legacy+'</p>':''}<p>Активным станет профиль ${d.active}. Новых макросов · ${d.added.length}. Исходные номера макросов сохранятся.</p>
   ${storeChanges(d)}<p>Имеющиеся макросы сохранятся. Перед записью PRO создаст копию в %LocalAppData%&#92;R5UltraPro&#92;Backups. При прерывании возможна частичная запись.</p>`,'Восстановить',()=>{if(guard())post('storeApply',d.id);else post('storeCancel')});
 }
}
function storeCancel(){
 if(storePreview){post('storeCancel');storePreview=''}
}
document.addEventListener('change',e=>{
 const el=e.target;
 if(el.dataset.rgb==null||!val('dpiColors'))return;
 const colors=val('dpiColors').slice();
 colors[+el.dataset.rgb]=parseInt(el.value.slice(1),16);
 setField('dpiColors',colors);render();
});

