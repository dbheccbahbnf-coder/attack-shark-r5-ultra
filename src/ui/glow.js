"use strict";
/* The committed palette drives the dashboard. Edits and sample values stay in the preview. */
const stops53=[16,37,58,79,100],names53=['Красный','Пурпурный','Синий','Бирюзовый','Зелёный'];
const anchors53=[[63,0,0],[63,0,63],[0,0,63],[0,63,63],[0,63,0]];
const warm56=[[63,0,0],[63,24,0],[63,54,0],[32,63,0],[0,63,0]];
const warmNames56=['Красный','Оранжевый','Жёлтый','Салатовый','Зелёный'];
const asPalette56=(stops,mask,warm)=>warm?{stops,mask,warm:true}:{stops,mask};
const defaultPalette53=()=>asPalette56(stops53.slice(),31,prefs.chargePalette?.warm);
function savedPalette53(){
 const p=prefs.chargePalette,s=p?.stops;
 return Array.isArray(s)&&s.length===5&&s.every((v,i)=>Number.isInteger(v)&&v>=16&&v<=100&&(!i||v>s[i-1]))&&
 Number.isInteger(p.mask)&&p.mask>=0&&p.mask<=31?p:defaultPalette53();
}
let paletteDraft53=null;
const editingPalette53=()=>paletteDraft53||savedPalette53();
const asRGB53=pwm=>pwm.map(n=>Math.round(n*255/63));
const cssRGB53=rgb=>'rgb('+rgb.join(',')+')';
function model53(p,{stops,mask,warm}){
 const colors=warm?warm56:anchors53;
 if(!Number.isFinite(p)||p<0||p>100)return {rgb:[150,164,177],index:null};
 if(p<=15)return {rgb:[255,0,0],index:-1};
 let i=0;
 while(i<4&&p>=stops[i+1])i++;
 const muted=!(mask&(1<<i));
 let pwm=muted?[0,0,0]:colors[i];
 if(!muted&&i<4&&p>stops[i]){
   const len=stops[i+1]-stops[i],r=p-stops[i];
   // Use non-negative integer weights so a descending half step also rounds up.
   pwm=pwm.map((v,k)=>Math.round((v*(len-r)+colors[i+1][k]*r)/len));
 }
 return {index:i,muted,pwm,rgb:asRGB53(pwm)};
}
const liveCharge51=()=>connected()&&Number.isFinite(dev.battery)&&dev.battery>=0&&dev.battery<=100?dev.battery:null;
// Same piecewise curve and integer rounding as ChargePalette.BlueRed.
// Only an explicitly confirmed HS2 demo sends a sample. Battery telemetry always stays live.
// HS2 Fade is a display/test preference. It cannot change the installed firmware.
const fadeMode574=()=>prefs.blueLamp===true&&prefs.fadeHs===true;
function fadeRGB574(p){
 if(p<=5)return [255,0,0];
 const total=77+Math.floor((178*(p-6)+47)/94);
 const r=Math.min(total,Math.floor((94*(100-p)+42)/85));
 return [r,0,total-r];
}
const fadeTrack574='linear-gradient(90deg,'+Array.from({length:101},(_,p)=>cssRGB53(fadeRGB574(p))+' '+p+'%').join(',')+')';
function fadePanel574(){
 if(!prefs.blueLamp)return '';
 return `<div class="hsChoice574">
  <div class="hsType574" role="group" aria-label="Режим индикации">
   <button id="hsClassic574" type="button" aria-pressed="${!fadeMode574()}" data-hs-mode="classic">HS2</button>
   <button id="hsFade574" type="button" aria-pressed="${fadeMode574()}" data-hs-mode="fade">HS2 Fade</button>
  </div>
  <div class="hsLight574"><div><span>Яркость LED</span><strong id="hsBrightness574">—</strong></div><i aria-hidden="true"><b></b></i></div>
  <div class="hsCaption574">${fadeMode574()?'Яркость снижается со 100 до 30%. При 5% и ниже — яркие красные вспышки.':'Постоянная яркость. При 5% и ниже — красные вспышки.'} Выбор меняет экран и тест, прошивка остаётся прежней.</div>
 </div>`;
}
function fadeBrightness574(){
 const out=$('#hsBrightness574');if(!out)return;
 const stage=$('.chargeStage51'),level=stage.dataset.hsPower;
 const dark=stage.classList.contains('fadeCritical574')&&stage.classList.contains('warning53')&&document.documentElement.hasAttribute('data-dim54');
 const value=dark?'0':level;
 const label=value?value+'%':'—';
 if(out.textContent!==label)out.textContent=label;
 stage.style.setProperty('--hsIntensity574',(Number(value)||0)+'%');
}
function fadePaint574(n,m,showing){
 const stage=$('.chargeStage51');
 const fade=fadeMode574();
 stage.classList.toggle('hsFade574',fade);
 stage.classList.toggle('fadeCritical574',fade&&!showing&&n!=null&&n<=5);
 if(!$('#hsBrightness574'))return;
 const [r,g,b]=m.rgb;
 stage.dataset.hsPower=n==null?'':String(Math.round(100*Math.min(255,fade?r+b:Math.max(r,g,b))/255));
 fadeBrightness574();
}
document.addEventListener('click',e=>{
 const button=e.target.closest('[data-hs-mode]');
 if(!button||button.disabled||!prefs.blueLamp||hs573||confirmFn||busy||ledOwnsDevice571())return;
 const fade=button.dataset.hsMode==='fade';
 if(fade===fadeMode574())return;
 if($('#palStatus53')?.textContent)return toast('Сохраните или отмените правки предупреждения.');
 stopPreview51(false);hsReceipt573=null;showLegacyFade=false;
 prefs.fadeHs=fade;
 save();render();
 document.getElementById(button.id)?.focus({preventScroll:true});
});
function calibrated57(level){
 if(!Number.isFinite(level)||level<0||level>100)return [150,164,177];
 const p=Math.round(level);
 if(fadeMode574())return fadeRGB574(p);
 if(p>=95)return [0,0,255];
 if(p<=15)return [255,0,0];
 if(p>=50)return [Math.floor((128*(95-p)+22)/45),0,255];
 return [128+Math.floor((127*(50-p)+17)/35),0,Math.floor((255*(p-15)+17)/35)];
}
const hex57=rgb=>'#'+rgb.map(v=>v.toString(16).padStart(2,'0')).join('').toUpperCase();
function chargeRGB51(p){return prefs.blueLamp?calibrated57(p):model53(p,savedPalette53()).rgb}
function chargeModel57(n,live=false){
 if(!prefs.blueLamp)return model53(n,live?savedPalette53():editingPalette53());
 let rgb=calibrated57(n);
 // Respect the last colour the R5 acknowledged, including the 30 s jitter filter.
 if(live&&n!=null&&lamp55.operation==='lampOn'&&lamp55.running&&Number.isInteger(lamp55.color)){
    const c=lamp55.color;
    rgb=n<=5?[255,0,0]:c>0?[c>>16&255,c>>8&255,c&255]:rgb;
 }
 return {rgb,index:n==null?null:n<=15?-1:n<=50?1:4};
}
const calibratedTrack57='linear-gradient(90deg,#ff0000 0% 15%,#8000ff 50%,#0000ff 95% 100%)';
function shade57(n,m){
 if(n==null)return 'Нет данных';
 if(m.muted)return 'Свет выключен';
 if(!prefs.blueLamp)return m.index===-1?'Красный':(editingPalette53().warm?warmNames56:names53)[m.index];
 if(n<=5)return 'Красный';
 const [r,,b]=m.rgb;
 if(fadeMode574())return b===0?'Красный':r*4<=b?'Синий':r>2*b?'Малиновый':'Фиолетовый';
 return b===0?'Красный':r<=48?'Синий':r>205?'Малиновый':'Фиолетовый';
}
const tint51=p=>cssRGB53(chargeRGB51(p));
// The low-battery threshold belongs to the desktop UI, separate from the RGB model.
const blinkDefault54=()=>({enabled:true,at:5});
const savedBlink54=()=>({enabled:prefs.lowBlink!==false,at:Number.isInteger(prefs.lowBlinkAt)&&prefs.lowBlinkAt>=1&&prefs.lowBlinkAt<=15?prefs.lowBlinkAt:5});
let blinkDraft54=null,blinkTimer54=0,blinkPeriod574=800;
const editingBlink54=()=>blinkDraft54||savedBlink54();
const isLow54=(p,cfg=savedBlink54())=>cfg.enabled&&Number.isFinite(p)&&p>=0&&p<=cfg.at;
const powerLabel54=()=>!connected()?'Нет связи':isLow54(liveCharge51())?(dev.charging?'Низкий · зарядка':'Низкий заряд'):charge();
function syncPulse54(){
 const r=document.documentElement;
 const active=!document.hidden&&r.dataset.motion!=='off'&&(r.hasAttribute('data-low54')||!!$('.chargeStage51.warning53'));
 if(!active){
   if(blinkTimer54)clearTimeout(blinkTimer54);
   blinkTimer54=0;r.removeAttribute('data-dim54');fadeBrightness574();return;
 }
 const period=fadeMode574()&&((liveCharge51()!=null&&liveCharge51()<=5)||$('.fadeCritical574.warning53'))?500:800;
 if(blinkTimer54&&blinkPeriod574===period)return;
 if(blinkTimer54)clearTimeout(blinkTimer54);
 blinkPeriod574=period;
 // Use the same UTC phase as the tray. Real test frames come from the bridge.
 const phase=Date.now()%(2*period);
 r.toggleAttribute('data-dim54',phase>=period);
 fadeBrightness574();
 blinkTimer54=setTimeout(()=>{blinkTimer54=0;syncPulse54()},period-phase%period+3);
}
function blinkEditor54(){
 const b=editingBlink54();
 return `<div class="blinkBar54" role="group" aria-labelledby="blinkHead54">
   <div class="blinkText54">${I('battery',19)}<div><b id="blinkHead54">Мигать красным в PRO</b><small id="blinkHint54"></small></div></div>
   <div class="blinkSlider54"><span>1%</span><input id="blinkRange54" type="range" min="1" max="15" step="1" value="${b.at}" aria-label="Порог низкого заряда"><span>15%</span></div>
   <label class="palField53"><input id="blinkAt54" type="number" step="1" min="1" max="15" value="${b.at}" inputmode="numeric" aria-label="Порог мигания в процентах"><span>%</span></label>
   <button id="blinkTest54" type="button" class="outline" title="Проверить сигнал в предпросмотре, не меняя реальный заряд">Проверить</button>
   <button id="blinkEnabled54" type="button" role="switch" aria-label="Мигать красным при низком заряде" aria-checked="${b.enabled}" class="switch${on(b.enabled)}"></button>
  </div>`;
}
function syncBlink54(keep){
 const b=editingBlink54(),sw=$('#blinkEnabled54'),slider=$('#blinkRange54'),field=$('#blinkAt54');
 sw.setAttribute('aria-checked',b.enabled);sw.classList.toggle('on',b.enabled);
 slider.value=b.at;slider.setAttribute('aria-valuetext',b.at+'% и ниже');
 if(keep!==field)field.value=b.at;
 slider.style.setProperty('--pos54',((b.at-1)/14*100)+'%');
 $('#blinkHint54').textContent=!b.enabled?'Мигание выключено':document.documentElement.dataset.motion==='off'?'От '+b.at+'% и ниже · без анимации':'При '+b.at+'% и ниже';
 $('.blinkBar54').classList.toggle('inactive54',!b.enabled);
}
function editBlink54(el,final){
 const b=editingBlink54(),v=el.valueAsNumber;
 if(!Number.isFinite(v)){if(final)el.value=b.at;return}
 if(!final&&(!Number.isInteger(v)||v<1||v>15))return;
 const at=Math.min(15,Math.max(1,Math.round(v)));
 if(at===b.at){if(final)el.value=at;return}
 blinkDraft54={...b,at};
 stopPreview51(false);chargePreview51=at;
 syncPalette53(!final?el:null);
}
function updateCharge51(){
 const root=document.documentElement,p=liveCharge51(),m=chargeModel57(p,true);
 root.toggleAttribute('data-calibrated57',!!prefs.blueLamp);
 root.style.setProperty('--charge51',cssRGB53(m.rgb));
 root.dataset.battery51=p==null?'unknown':dev.charging?'charging':'active';
 root.toggleAttribute('data-dark53',!!m.muted);
 const low=isLow54(p),percent=p==null?'—':p+'%';
 root.toggleAttribute('data-low54',low);
 const badge=$('#lowBadge54'),brand=$('#brandPower54'),label=low?'Низкий заряд · '+percent+(dev.charging?' · зарядка':''):'';
 if(badge.textContent!==label)badge.textContent=label;
 badge.hidden=!low;
 $('#brandPercent54').textContent=percent;
 brand.style.setProperty('--remaining54',(p??0)+'%');
 brand.title=low?label:p==null?'Нет данных о заряде':'Заряд R5 · '+percent;
 brand.setAttribute('aria-label',brand.title);
 syncPulse54();
}
function mouse51(cls,active){
 return `<span class="litMouse51 ${cls} ${active?'live51':''}" aria-hidden="true">
 <img src="mouse.png" draggable="false" alt="">
 <i class="mouseLamp51"></i><i class="mouseMesh51"></i></span>`;
}
function dongle51(id,active,show){
 // Original 356×268 receiver photo. Exact silhouette excludes the white background and corner.
 const contour='M23 166 L44 136 Q48 130 56 130 L68 117 Q73 114 80 119 L132 79 Q137 74 148 60 L188 30 L207 14 L211 14 Q217 4 222 7 L263 31 Q269 34 270 40 L289 99 L283 116 Q281 120 276 120 L275 124 L128 237 L122 238 L118 244 Q114 250 106 245 L31 196 Q26 193 26 188 Z';
 return `<span class="dock51 ${active?'paired51':''} ${active&&show?'lit51':''}" aria-hidden="true">
 <svg viewBox="11 -3 290 261" focusable="false">
  <defs>
   <clipPath id="cut51${id}"><path d="${contour}"/></clipPath>
   <linearGradient id="stone51${id}" x1=".28" y1="0" x2=".66" y2="1"><stop stop-color="#647286" stop-opacity=".38"/><stop offset=".54" stop-color="#0e1621" stop-opacity=".17"/><stop offset="1" stop-color="#18222e" stop-opacity=".56"/></linearGradient>
   <linearGradient id="edge51${id}" x1="0" y1="1" x2=".5" y2="0"><stop stop-color="#b6daff" stop-opacity=".3"/><stop offset=".5" stop-color="#536065" stop-opacity=".32"/><stop offset="1" stop-color="#d2e8fa" stop-opacity=".85"/></linearGradient>
   <linearGradient id="shine51${id}"><stop stop-color="white" stop-opacity="0"/><stop offset=".5" stop-color="white" stop-opacity=".27"/><stop offset="1" stop-color="white" stop-opacity="0"/></linearGradient>
  </defs>
  <g clip-path="url(#cut51${id})">
   <image href="receiver51.png" width="356" height="268" class="dockPhoto51"/>
   <path d="${contour}" fill="url(#stone51${id})"/>
   <path d="M219 97 257 69 267 101 228 131Z" fill="#192026" opacity=".97"/>
   <path d="M234 119 Q232 100 245 81 L244 92 247 92 245 97 252 107 247 111 242 100 239 106 239 116Z" class="brand51"/>
   <path d="M47 135 104 172 123 232 M78 119 130 156 139 180 M149 61 176 77 191 91 M139 170 203 122 199 101 M208 14 257 42 280 116" stroke="#dcf2ff" stroke-width="1.7" fill="none" opacity=".21"/>
   <path d="M93 123 146 83" class="dockLine51" stroke-width="3.3" stroke-linecap="round"/>
   <g class="dockGlimmer51"><path d="M20 -8H148L46 267H-82Z" fill="url(#shine51${id})"/></g>
  </g>
  <path d="${contour}" fill="none" stroke="url(#edge51${id})" stroke-width="1.9"/>
  <path class="dockTrim51" d="M135 226 263 128" fill="none" stroke-width="1.9" stroke-linecap="round"/>
 </svg></span>`;
}
let chargePreview51=null,previewFrame51=0,previewStart51=null;

function paletteEditor53(){
 const p=editingPalette53(),colors=p.warm?warm56:anchors53;
 return `<section class="panel paletteEditor53" aria-labelledby="palHead53">
 <div class="between wrap palHeader53"><h2 id="palHead53">${I('settings',19)}${prefs.blueLamp?'Предупреждение на экране':'Пороги цвета'}</h2>
 <div class="palSample53" ${prefs.blueLamp?'hidden':''}><i></i><span id="palMode53"></span><span id="palOutput53" class="mono"></span></div></div>
 ${blinkEditor54()}
 ${prefs.blueLamp?'<p class="hint57">Этот порог действует в PRO, трее и оверлее. На мыши красный свет мигает при 5% и ниже.</p>':''}
 <div class="custom57" ${prefs.blueLamp?'hidden':''}>
 <div class="palGrid53 palGuide53" aria-hidden="true"><span>Цвет</span><span class="between"><span>16%</span><span>100%</span></span><span>Порог</span><span>Участок</span><span>Вкл.</span></div>
 ${(p.warm?warmNames56:names53).map((name,i)=>{
    const pct=p.stops[i],enabled=!!(p.mask&(1<<i));
    return `<div id="palRow53-${i}" class="palGrid53 palRow53" style="--swatch53:${cssRGB53(asRGB53(colors[i]))}">
    <button class="palTest53" type="button" data-sample53="${i}" title="Показать этот порог на изображении мыши" aria-label="Показать цвет · ${name}"><i></i>${name}</button>
    <div class="palTrack53"><input id="palRange53-${i}" data-palette53="${i}" type="range" min="16" max="100" step="1" value="${pct}" aria-label="Порог цвета · ${name}"></div>
    <label class="palField53"><input id="palNumber53-${i}" data-palette53="${i}" type="number" step="1" inputmode="numeric" min="16" max="100" value="${pct}" aria-label="${name} · порог в процентах"><span>%</span></label>
    <span class="palBand53" id="palBand53-${i}"></span>
    <button id="palSwitch53-${i}" data-toggle53="${i}" type="button" role="switch" aria-label="Участок · ${name}" aria-describedby="palBand53-${i}" aria-checked="${enabled}" class="switch${on(enabled)}"></button></div>`;
 }).join('')}
 <p class="palHint53">Нажмите на цвет для просмотра. Между порогами оттенок меняется плавно. До 15% включительно цвет красный.</p>
 </div>
 <div class="row wrap palActions53">
 <button type="button" class="quiet" id="palReset53" title="Вернуть исходные пороги">${I('refresh',15)}Сбросить</button>
 <button type="button" class="quiet" id="palCancel53">${I('undo',15)}Отменить</button>
 <span class="grow" id="palStatus53" role="status"></span>
 <button type="button" class="outline" id="palExport53" ${prefs.blueLamp?'hidden':''} title="Экспортировать цвета и участки в JSON. Порог мигания хранится только на ПК.">${I('export',16)}Экспорт модели</button>
 <button type="button" class="primary" id="palSave53">${I('check',16)}Сохранить на ПК</button>
 </div></section>`;
}
function showSample53(n,m){
 if(prefs.blueLamp)return;
 const edit=$('.paletteEditor53');
 if(!edit)return;
 edit.style.setProperty('--swatch53',cssRGB53(m.rgb));
 $('#palMode53').textContent=m.index===null?'Нет данных':Math.round(n)+'% · '+(m.index===-1?(isLow54(n,editingBlink54())?'Низкий заряд':'Красный'):m.muted?'Свет выключен':(editingPalette53().warm?warmNames56:names53)[m.index]+' участок');
 $('#palOutput53').textContent=m.pwm?'ШИМ '+m.pwm.join(' / '):'';
 edit.querySelectorAll('.palRow53').forEach((el,i)=>el.classList.toggle('here53',m.index===i));
}
function syncPalette53(keepNumber=null){
 if(!$('.paletteEditor53'))return;
 const p=editingPalette53(),st=p.stops,saved=savedPalette53();
 const b=editingBlink54(),before=savedBlink54();
 syncBlink54(keepNumber);
 const dirty=b.enabled!==before.enabled||b.at!==before.at||p.mask!==saved.mask||st.some((v,i)=>v!==saved.stops[i]);
 $('#palSave53').disabled=$('#palCancel53').disabled=!dirty;
 $('#palStatus53').textContent=dirty?'Черновик':'';
 $('.palActions53').classList.toggle('fold57',!!prefs.blueLamp&&!dirty);
 // The preview scale follows each discrete percentage, including hard cuts at muted bands.
 const scale=prefs.blueLamp?(fadeMode574()?fadeTrack574:calibratedTrack57):'linear-gradient(90deg,'+Array.from({length:101},(_,v)=>cssRGB53(model53(v,p).rgb)).join(',')+')';
 $('.chargeStage51').style.setProperty('--scale53',scale);
 st.forEach((v,i)=>{
   const row=$('#palRow53-'+i),start=i?v:16,end=i<4?st[i+1]-1:100;
   const lo=i?st[i-1]+1:16,hi=i<4?end:100,enabled=!!(p.mask&(1<<i));
   const range=$('#palRange53-'+i),field=$('#palNumber53-'+i),toggle=$('#palSwitch53-'+i);
   row.classList.toggle('muted53',!enabled);
   row.style.setProperty('--start53',((lo-16)/84*100)+'%');
   row.style.setProperty('--end53',((100-hi)/84*100)+'%');
   for(const input of [range,field]){
     input.min=lo;input.max=hi;
     if(input!==keepNumber)input.value=v;
     input.title=lo===hi?'Сначала сдвиньте соседний порог':`Допустимо от ${lo} до ${hi}%`;
   }
   range.setAttribute('aria-valuetext',v+'%');
   toggle.classList.toggle('on',enabled);
   toggle.setAttribute('aria-checked',enabled);
   const span=start===end?end+'%':start+'–'+end+'%';
   $('#palBand53-'+i).textContent=span;
   toggle.title=(enabled?'Выключить':'Включить')+' свет при '+span;
 });
 showCharge51();
}
function editPalette53(input,final){
 const i=+input.dataset.palette53;
 if(!Number.isInteger(i)||i<0||i>4)return;
 const lo=+input.min,hi=+input.max,n=input.valueAsNumber;
 const p=editingPalette53();
 if(!Number.isFinite(n)){
   if(final)input.value=p.stops[i];
   return;
 }
 if(!final&&(!Number.isInteger(n)||n<lo||n>hi))return;
 const value=Math.min(hi,Math.max(lo,Math.round(n)));
 if(p.stops[i]===value){if(final)input.value=value;return}
 const stops=p.stops.slice();stops[i]=value;
 paletteDraft53=asPalette56(stops,p.mask,p.warm);
 stopPreview51(false);chargePreview51=value;
 syncPalette53(!final&&input.type==='number'?input:null);
}
document.addEventListener('input',e=>{
 if(e.target.matches('#blinkAt54,#blinkRange54'))editBlink54(e.target,false);
 if(e.target.dataset.palette53!=null)editPalette53(e.target,false);
});
document.addEventListener('change',e=>{
 if(e.target.matches('#blinkAt54,#blinkRange54'))editBlink54(e.target,true);
 if(e.target.dataset.palette53!=null)editPalette53(e.target,true);
});
document.addEventListener('click',e=>{
 const b=e.target.closest('.paletteEditor53 button');
 if(!b||b.disabled)return;
 const {stops,mask,warm}=editingPalette53();
 const {sample53,toggle53}=b.dataset;
 if(sample53!=null||toggle53!=null){
   const i=+(sample53??toggle53);
   if(toggle53!=null)paletteDraft53=asPalette56(stops.slice(),mask^(1<<i),warm);
   stopPreview51(false);chargePreview51=stops[i];
 }else switch(b.id){
   case 'blinkEnabled54':
     blinkDraft54={...editingBlink54(),enabled:!editingBlink54().enabled};
     stopPreview51(false);chargePreview51=blinkDraft54.at;break;
   case 'blinkTest54':
     stopPreview51(false);chargePreview51=editingBlink54().at;
     $('.chargeStage51').scrollIntoView({block:'nearest'});break;
   case 'palCancel53':blinkDraft54=null;paletteDraft53=null;stopPreview51(true);break;
   case 'palReset53':blinkDraft54=blinkDefault54();paletteDraft53=prefs.blueLamp?null:defaultPalette53();stopPreview51(true);break;
   case 'palExport53':post('paletteExport',asPalette56(stops.slice(),mask,warm));return;
   case 'palSave53':
     prefs.lowBlink=editingBlink54().enabled;prefs.lowBlinkAt=editingBlink54().at;
     blinkDraft54=null;stopPreview51(true);
     prefs.chargePalette=asPalette56(stops.slice(),mask,warm);
     paletteDraft53=null;save();updateCharge51();break;
   default:return;
 }
 syncPalette53();
});
function powerStage51(){
 const live=liveCharge51(),shown=chargePreview51??live;
 return `<section class="panel chargeStage51" aria-label="Подсветка по заряду" style="--preview51:${cssRGB53(chargeModel57(shown,chargePreview51==null).rgb)}">
 <div class="orb51" aria-hidden="true">
  <i class="aura57"></i>
  <svg class="orbit51" viewBox="0 0 240 240" fill="none">
   <circle class="orbitTicks51" cx="120" cy="120" r="115" pathLength="120" stroke-dasharray=".19 1.81"/>
   <circle class="orbitTrack51" cx="120" cy="120" r="105" stroke="#ffffff14" stroke-width="3"/>
   <circle id="chargeArc51" cx="120" cy="120" r="105" stroke-linecap="round" stroke-width="3" pathLength="100" stroke-dasharray="${shown||0} 100" transform="rotate(-90 120 120)"/>
   <circle class="orbitInner57" cx="120" cy="120" r="96" stroke-width=".65" pathLength="100" stroke-dasharray="8 1 11 5"/>
   <g class="locator57" transform="rotate(${(shown||0)*3.6} 120 120)">
    <circle cx="120" cy="15" r="6.8" opacity=".27"/><circle cx="120" cy="15" r="3" fill="white"/>
   </g>
  </svg>
  ${mouse51('energyMouse51',shown!==null)}
 </div>
 <div class="powerSetup51">
 <div class="between wrap line57"><div class="powerMode51" id="powerMode51"></div><span class="powerRead51">${I('battery',15)} <span>На мыши</span> <b id="reported51">${live===null?'—':live+'%'}</b></span></div>
 <div class="powerTitle51"><output id="chargeValue51" for="chargeDemo51">${shown==null?'—':Math.round(shown)+'%'}</output>
   <div class="pigment57"><i></i><div><h2 id="shade57"></h2><code id="hex57"></code></div></div></div>
 ${fadePanel574()}
 <div class="chargeRange51"><input id="chargeDemo51" type="range" min="0" max="100" step="1" aria-label="Предпросмотр цвета по уровню заряда" value="${shown??50}"></div>
 <div class="between legend51"><span>0%</span><span>25%</span><span>50%</span><span>75%</span><span>100%</span></div>
 <div id="hsActions573" class="row wrap powerActions51">
 <button id="hsScale573" type="button" class="outline" aria-describedby="hsHint573" disabled>Показать разряд на мыши</button>
 <button id="hsShow573" type="button" class="outline" aria-describedby="hsHint573" disabled>${I('buttons',16)} <span id="hsPercent573">Показать цвет на мыши</span></button>
 <button id="sweep51" class="outline" type="button" ${document.documentElement.dataset.motion!=='full'?'hidden':''}>Только на экране</button>
 <button id="actual51" type="button" class="link" ${chargePreview51==null?'disabled':''}>Вернуть показания</button>
 </div>
 <div id="hsHint573" class="hint57"></div>
 <div id="hsPlay573" hidden>
  <div class="hsTrack573"><span>HS2</span><strong id="hsState573" role="status"></strong>
  <time id="hsTime573" aria-hidden="true"></time></div>
  <div class="hsBody573"><span id="hsText573"></span>
  <button type="button" id="hsStop573" class="outline">Отменить</button></div>
 </div>
 </div></section>${lampPanel55()}${paletteEditor53()}`
}
function showCharge51(){
 const stage=$('.chargeStage51');if(!stage)return;
 const live=liveCharge51(),n=chargePreview51??live,demo=chargePreview51!=null,full=document.documentElement.dataset.motion==='full';
 const showing=hs573?.phase==='show',dark=showing&&hs573.rgb===0;
 const m=showing?{rgb:hs573.rgb<0?calibrated57(n):[hs573.rgb>>16&255,hs573.rgb>>8&255,hs573.rgb&255],muted:dark}:chargeModel57(n,!demo);
 stage.classList.toggle('hsLive573',showing);
 stage.classList.toggle('hsDark573',dark);
 stage.classList.toggle('demo57',demo);
 stage.classList.toggle('unplugged57',n==null);
 const shade=dark?'Пауза':shade57(n,m);
 $('#shade57').textContent=shade;
 $('#hex57').textContent=n==null?'—':hex57(m.rgb);
 $('#chargeDemo51').setAttribute('aria-valuetext',n==null?'Нет данных':Math.round(n)+'% · '+shade);
 $('.locator57').setAttribute('transform','rotate('+(n||0)*3.6+' 120 120)');
 const anchor=n==null?null:n<=5?5:n<=15?15:n===50?50:n>=95?100:null;
 for(const btn of $$('[data-level57]')){
   const level=+btn.dataset.level57;
   btn.setAttribute('aria-pressed',String(demo&&n===level));
   btn.classList.toggle('here57',!demo&&anchor===level&&hex57(m.rgb)===hex57(calibrated57(level)));
 }
 stage.style.setProperty('--preview51',cssRGB53(m.rgb));
 stage.classList.toggle('muted53',!!m.muted);
 const warn=!hs573&&isLow54(n,editingBlink54());
 stage.classList.toggle('warning53',warn);
 fadePaint574(n,m,showing);
 syncPulse54();
 showSample53(n,m);
 $('#reported51').textContent=live===null?'—':live+'%';
 stage.classList.toggle('running51',!!previewFrame51);
 stage.querySelector('.litMouse51').classList.toggle('live51',n!=null&&!m.muted);
 $('#powerMode51').textContent=(showing?'ТЕСТ HS2':demo?'ПРЕДПРОСМОТР':live==null?'НЕТ СВЯЗИ':dev.charging?'ЗАРЯДКА':'ДАННЫЕ МЫШИ')+(warn?' · НИЗКИЙ ЗАРЯД':'');
 $('#chargeArc51').setAttribute('stroke-dasharray',(n||0)+' 100');
 $('#chargeValue51').textContent=n==null?'—':Math.round(n)+'%';
 $('#chargeDemo51').value=Math.round(n??50);
 $('#actual51').disabled=!demo;
 $('#sweep51').hidden=!full;
 $('#sweep51').textContent=previewFrame51?'Остановить':'Только на экране';
 paintHS573();
}
function stopPreview51(reset){
 if(previewFrame51)cancelAnimationFrame(previewFrame51);
 previewFrame51=0;previewStart51=null;
 if(reset)chargePreview51=null;
}
function tickPreview51(t){
 if(page!=='battery'||document.hidden||document.documentElement.dataset.motion!=='full'){
   stopPreview51(true);showCharge51();return
 }
 if(previewStart51===null)previewStart51=t;
 const dt=t-previewStart51;
 if(dt>=10900){stopPreview51(true);showCharge51();return}
 const value=Math.max(0,100-Math.floor(dt/100));
 if(value!==chargePreview51){chargePreview51=value;showCharge51()}
 previewFrame51=requestAnimationFrame(tickPreview51);
}
document.addEventListener('input',e=>{
 if(e.target.id!=='chargeDemo51')return;
 stopPreview51(false);chargePreview51=Number(e.target.value);showCharge51();
});
document.addEventListener('click',e=>{
 const sample=e.target.closest('[data-level57]');
 if(sample){
   stopPreview51(false);chargePreview51=+sample.dataset.level57;showCharge51();
   if($('.chargeStage51').getBoundingClientRect().top<0) $('.chargeStage51').scrollIntoView({block:'start'});
   return;
 }
 if(e.target.id==='actual51'){stopPreview51(true);showCharge51()}
 if(e.target.id==='sweep51'&&document.documentElement.dataset.motion==='full'){
   if(previewFrame51)stopPreview51(false);
   else{chargePreview51=100;previewFrame51=requestAnimationFrame(tickPreview51)}
   showCharge51();
 }
});
document.addEventListener('keydown',e=>{
 if(e.key==='Escape'&&page==='battery'&&chargePreview51!==null&&!confirmFn){stopPreview51(true);showCharge51()}
});
document.addEventListener('visibilitychange',()=>{
 syncPulse54();
 if(document.hidden&&previewFrame51){stopPreview51(true);showCharge51()}
});
function renderGlow51(){
 paintLamp55();
 syncPulse54();
 if(page==='battery')syncPalette53();
 if(driftTarget51&&!driftTarget51.isConnected)settle51();
}
let driftFrame51=0,driftTarget51=null;
function settle51(){
 if(driftFrame51)cancelAnimationFrame(driftFrame51);
 driftFrame51=0;
 if(driftTarget51){driftTarget51.style.removeProperty('--dx51');driftTarget51.style.removeProperty('--dy51');driftTarget51=null}
}
document.addEventListener('pointermove',e=>{
 if(document.documentElement.dataset.motion!=='full'||document.hidden||e.pointerType!=='mouse')return;
 const region=e.target.closest('.hero,.rxGraphic,.orb51');
 if(region!==driftTarget51){settle51();driftTarget51=region}
 if(!region||driftFrame51)return;
 driftFrame51=requestAnimationFrame(()=>{
    driftFrame51=0;
    if(!region.isConnected)return;
    const rect=region.getBoundingClientRect();
    region.style.setProperty('--dx51',(((e.clientX-rect.x)/rect.width-.5)*2).toFixed(3));
    region.style.setProperty('--dy51',(((e.clientY-rect.y)/rect.height-.5)*2).toFixed(3));
 });
},{passive:true});
document.addEventListener('pointerleave',settle51);
window.addEventListener('blur',settle51);
new MutationObserver(()=>{
 if(document.documentElement.dataset.motion!=='full'){settle51();if(previewFrame51)stopPreview51(true)}
 syncPulse54();
 if(page==='battery'&&$('.paletteEditor53')){syncBlink54(document.activeElement);showCharge51()}
}).observe(document.documentElement,{attributes:true,attributeFilter:['data-motion']});

"use strict";
let lamp55={running:false,pending:false,operation:'',slot:0,message:'',color:null};
let ledStopping571=false, ledRefresh571=false;
function ledOwnsDevice571(){
 return !!hs573||lamp55.running||lamp55.pending||ledRefresh571;
}
function ledNotice571(){
 if(!lamp55.running||['home','battery','settings','diag','pulse'].includes(page))return '';
 const mode=lamp55.operation;
 const line=mode==='lampGreen'?'Идёт тест зелёного · 6 с':mode==='lampTest'?'Идёт тест цветов.':mode==='lampRestore'||ledStopping571?'Возвращаем цвета DPI…':
   ({sensor:'Показаны исходные цвета DPI. Правки можно подготовить здесь.',
     buttons:'Можно менять назначения в черновике. Для чтения скоростей нужен доступ к мыши.',
     profiles:'Смена профиля и запись в мышь приостановлены.',
     receiver:'Для обновления данных приёмника нужен доступ к устройству.',
     macros:'Редактор доступен. Чтение и запись памяти мыши приостановлены.',
     storage:'Показаны ранее считанные данные. Чтение памяти приостановлено.',
     calibrate:'Замеры доступны. Для записи настроек выключите LED.',
     lab:'Для чтения профилей и записи настроек выключите LED.'})[page];
 if(!line)return '';
 return `<section class="ledNote571" aria-label="Подсветка заряда"><span class="ledSign571">${I('bolt',16)}${mode==='lampOn'?'LED включён':'LED'}</span><span class="grow">${line}</span>${mode==='lampOn'&&!ledStopping571?btn('ledUnlock','Выключить LED','','outline'):''}</section>`;
}
// Navigation never stops the light. Explicit device operations may ask to
// release the connection, but are never sent or replayed after that dialog.
function deviceAccess571(){
 if(hs573)return false;
 if(!lamp55.running)return true;
 if(ledStopping571||lamp55.operation!=='lampOn'){
    toast('Дождитесь завершения операции со светодиодом.');return false;
 }
 if(!confirmFn){
   ask('Выключить подсветку заряда?',`<p>Для доступа к памяти R5 нужно вернуть шесть исходных цветов DPI. Чувствительность и кнопки сохранятся.</p><p>Можно оставить подсветку включённой и продолжить просмотр. Если выключите её, повторите нужное действие после обновления данных.</p>`,'Выключить LED',()=>{
     if(!lamp55.running||lamp55.operation!=='lampOn'||ledStopping571)return;
     ledStopping571=true;post('lampStop');render();
   });
   $('#modal [data-a=cancel]').textContent='Оставить включённой';
 }
 return false;
}
let showLegacyFade=false;
function lampPanel55(){
 const demoStops=[[100,'Синий'],[50,'Фиолетовый'],[15,'Красный'],[5,'Мигание']];
 return `<section class="panel lamp55" id="lamp55" aria-labelledby="lampHead55">
 <div class="lampTop55">
  <div class="lampInfo55"><span class="lampChip55" aria-hidden="true"><i></i></span>
   <div><h3 id="lampHead55">Управление с ПК</h3><div id="lampState55" role="status">Выключен</div></div>
  </div>
  <div class="lampOps55">
   <button id="legacyFade" class="outline" type="button" aria-expanded="false" hidden>Другие прошивки · LED-A</button>
   <button id="lampTest55" class="outline" type="button">Тест LED-A · 8 с</button>
   <button id="lampGreen572" class="outline" type="button" title="Проверить зелёный свет на мыши в течение 6 секунд">Зелёный · 6 с</button>
   <button id="lampPower55" class="primary" type="button">Включить</button>
  </div>
 </div>
 ${prefs.blueLamp?`<div class="levels57" role="group" aria-label="Предпросмотр этапов разряда">
 ${demoStops.map(([n,name])=>`<button type="button" class="stage57" style="--chip57:${hex57(calibrated57(n))}" data-level57="${n}" aria-pressed="false" title="Показать в предпросмотре · ${n}%"><i></i><span>${name}</span><b>${n}%</b></button>`).join('')}</div>`:''}
 <div id="lampRoutes56" class="lampRoutes56">
  <label class="lampChoice56"><span>Палитра</span>
   <select id="lampPath56" aria-label="Палитра мыши"><option value="blue">R5 · Синий → фиолетовый → красный</option><option value="screen">Своя палитра RGB</option></select>
  </label>
  <label class="lampAuto56"><input type="checkbox" id="lampAuto56"><i aria-hidden="true"></i> Включать с PRO</label>
 </div>
 <div class="lampNote55" id="lampNote55"></div>
 </section>`;
}
function paintLamp55(){
 const s=lamp55,card=$('#lamp55'),locked=!!(s.running||s.pending);
 document.documentElement.toggleAttribute('data-lamp55',s.running);
 let badge=$('#lampBadge55');
 if(locked&&!badge&&$('#status')){
    badge=document.createElement('button');badge.id='lampBadge55';badge.type='button';
    badge.addEventListener('click',()=>navigate('battery'));$('#status').after(badge);
 }
 if(badge){
    badge.hidden=!locked;
    badge.textContent=s.pending?'Вернуть цвета':s.operation==='lampTest'||s.operation==='lampGreen'?'Тест LED':'LED';
    badge.toggleAttribute('data-on57',!!(s.running&&!s.pending));
    badge.title='Управление с ПК · Аккумулятор';
 }
 if(!card)return;
 paintHS573();
 const power=$('#lampPower55'),test=$('#lampTest55'),green=$('#lampGreen572'),note=$('#lampNote55');
 const route=$('#lampPath56'),restart=$('#lampAuto56'),rb=prefs.blueLamp===true;
 route.value=rb?'blue':'screen';restart.checked=prefs.rememberLamp===true;
 route.disabled=restart.disabled=locked||!!hs573;$('#lampRoutes56').hidden=!!s.pending;
 const supported=connected()&&dev.mouseFw==='00.00.12.00'&&dev.dpiColors?.length===6&&liveCharge51()!=null;
 const inactive=!supported||busy||driver||!!hs573;
 const hasColor=Number.isInteger(s.color);
 card.classList.toggle('pending57',!!s.pending);card.classList.toggle('running',s.running);card.classList.toggle('problem',!!s.problem||!!s.pending);
 const c=hasColor?'#'+s.color.toString(16).padStart(6,'0'):s.pending?'#ff8b67':'#72808a';
 card.style.setProperty('--led55',c);
 const p=s.slot||dev.profile,low=s.operation==='lampOn'&&liveCharge51()!==null&&liveCharge51()<=5;
 card.classList.toggle('critical',low);
 let msg=s.message||(!connected()?'Подключите R5':driver?'Закройте DriverCore':!supported?'Требуется R5 Ultra 00.00.12.00':'Выключено · для HS2 не требуется');
 if(s.pending)msg=`Профиль ${p} · Осталась копия цветов DPI`+(s.message?' · '+s.message:'');
 else if(s.running&&hasColor)msg+=` · Профиль ${p} · ${low?'≤ 5%':c.toUpperCase()}`;
 $('#lampState55').textContent=msg;
 power.textContent=s.pending?'Вернуть цвета':s.operation==='lampRestore'?'Проверка…':s.running?(s.operation==='lampTest'||s.operation==='lampGreen'?'Остановить':'Выключить'):'Включить с ПК';
 power.disabled=s.operation==='lampRestore'||(!s.running&&(s.pending?(!connected()||p!==dev.profile||busy||driver):inactive));
 const legacy=$('#legacyFade'),offer=fadeMode574()&&!locked,fold=offer&&!showLegacyFade;
 legacy.hidden=!offer; legacy.disabled=!!hs573||!!busy;
 legacy.setAttribute('aria-expanded',String(offer&&showLegacyFade));
 legacy.textContent=fold?'Другие прошивки · LED-A':'Скрыть LED-A';
 power.hidden=fold;
 for(const button of [test,green]){button.hidden=locked||fold;button.disabled=inactive||locked||fold}
 restart.closest('label').hidden=fold;
 $('#lampHead55').textContent=fold?'Индикатор HS2 Fade':'Управление с ПК';
 if(fold&&!s.problem&&!s.message&&supported&&!driver)$('#lampState55').textContent='Автономно · управление с ПК выключено';
 if(fold)note.textContent='Выберите цвет и нажмите кнопку с процентом выше. Для полной проверки нажмите «Показать разряд на мыши». Режим LED-A для HS2 Fade не нужен.';
 else if(s.pending)note.textContent=`Подключите ту же мышь и выберите профиль ${p}. PRO сравнит палитру с последним переданным цветом перед восстановлением.`;
 else if(s.running&&s.operation==='lampGreen')note.textContent='Смотрите на индикатор у колеса. Проверьте, горит ли зелёный все 6 секунд или только вспыхивает. Не нажимайте DPI.';
 else if(s.running)note.textContent=s.operation==='lampTest'?'На мыши по очереди загорятся пять оттенков и мигнёт красный свет.':'Работает в трее. Перед сменой профиля или отключением мыши выключите индикацию.';
 else note.textContent='HS2 сама показывает заряд. Для проверки используйте «Показать разряд на мыши» вверху. Управление с ПК и тесты LED-A предназначены для других прошивок.';
 if(s.running&&s.operation==='lampOn'&&hasColor)note.textContent='При 5% и ниже мышь мигает красным. Перед сменой профиля или отключением R5 нажмите «Выключить».';
 
}
function lampRequest55(op){
 if(hs573)return;
 if(lamp55.running){post('lampStop');return}
 if(busy||driver||!connected())return;
 if(lamp55.pending){
    if(op==='lampRestore')ask('Вернуть шесть цветов DPI?',`<p>Проверьте, что это та же R5 и выбран профиль ${lamp55.slot}. PRO сверит цвета перед записью.</p>`,'Вернуть цвета',()=>post(op));
    return;
 }
 if($('#palStatus53')?.textContent)return toast('Сохраните или отмените правки палитры.',true);
 const green=op==='lampGreen',test=green||op==='lampTest';
 const detail=green?'PRO передаст чистый зелёный #00FF00 на 6 секунд. Посмотрите на саму мышь. Отметьте, горит ли зелёный всё время, только вспыхивает или свет не появляется. Не нажимайте DPI и не меняйте профиль.':
    test?'Мышь покажет пять уровней заряда и четыре красные вспышки. Тест длится около 8 секунд.':
    (prefs.blueLamp?'От синего через фиолетовый к красному. ':'По сохранённой палитре PRO. ')+'При 5% и ниже мышь мигает красным.';
 ask(green?'Проверить зелёный на мыши?':test?'Проверить LED на мыши?':'Включить управление с ПК?',
    `<p>${detail}</p>
    ${!test&&prefs.rememberLamp?'<p>При следующем запуске PRO включит индикацию, если профиль и исходные цвета DPI совпадут.</p>':''}
    <p><b>Если установлена HS2, нажмите «Отмена» и выберите «Показать разряд на мыши» вверху.</b> Этот режим блокирует проверку HS2.</p><p>PRO временно заменит шесть цветов DPI профиля ${num()}. Чувствительность и кнопки сохранятся. Автосмена профилей приостановится.</p>
    <p>${test?'После теста':'При выключении режима или выходе'} PRO вернёт исходные цвета и проверит их. Оставьте мышь на связи. При обрыве связи копия останется на ПК.</p>`,
    test?'Начать тест':'Включить LED',()=>{stopPreview51(true);showCharge51();post(op)});
}
document.addEventListener('click',e=>{
 if(e.target.id==='legacyFade'&&!hs573&&fadeMode574()&&!lamp55.running&&!lamp55.pending){showLegacyFade=!showLegacyFade;paintLamp55();return}
 if(e.target.id==='lampTest55')lampRequest55('lampTest');
 if(e.target.id==='lampGreen572')lampRequest55('lampGreen');
 if(e.target.id==='lampPower55')lampRequest55(lamp55.pending?'lampRestore':'lampOn');
});
document.addEventListener('change',e=>{
 if(lamp55.running||lamp55.pending)return;
 if(e.target.id==='lampPath56'){
    if($('#palStatus53')?.textContent){paintLamp55();return toast('Сохраните или отмените правки перед сменой палитры.',true)}
    prefs.blueLamp=e.target.value==='blue';
    stopPreview51(true);paletteDraft53=null;blinkDraft54=null;
    save();render();return;
 }
 else if(e.target.id==='lampAuto56')prefs.rememberLamp=e.target.checked;
 else return;
 save();paintLamp55();
});
function lampMessage55(s){
 const old=lamp55;
 lamp55=s;paintLamp55();updateCharge51();
 if(page==='battery'&&$('.chargeStage51'))showCharge51();
 if(s.running&&!old.running){
    ledRefresh571=false;
    if(page==='receiver')rxScanQueued=false;
    render();
 }
 if(!s.running&&old.running){
    showLegacyFade=false;
    ledStopping571=false;
    ledRefresh571=!s.problem&&!s.pending;
    if(page==='receiver')rxScanQueued=ledRefresh571;
    render();
    if(!s.problem&&s.message)toast(s.message);
 }
}
function lampReading55(d){
 if(!lamp55.running||!connected())return;
 const changed=dev.battery!==d.battery||dev.charging!==d.charging||dev.stage!==d.stage;
 Object.assign(dev,d);lastSeen=Date.now();
 if(changed&&!confirmFn&&!document.activeElement?.matches('input,select'))render();
 else {chromeUI();if(page==='battery'&&$('.chargeStage51'))showCharge51()}
}


// Physical HS2 preview. Only the explicit confirmation below sends a request.
// Live telemetry stays in dev. Preview frames never replace the real battery value.
let hs573=null,hsClock573=0,hsReceipt573=null;
function hsBlock573(){
 if(!native||!connected()||!dev.ok)return 'Подключите R5 с HS2 через приёмник 2,4 ГГц.';
 if(dev.wired!==false||dev.charging)return 'Отсоедините кабель от мыши и выберите 2,4 ГГц.';
 if(dev.mouseFw!=='00.00.12.00'||dev.dpiColors?.length!==6||liveCharge51()==null)return 'Нужна R5 с HS2. Обновите показания мыши.';
 if(liveCharge51()<=15)return 'Для проверки нужен фактический заряд выше 15%. Выбрать для показа можно любой процент.';
 if(driver)return 'Закройте DriverCore и обновите показания.';
 if(lamp55.pending)return 'Сначала верните исходные цвета DPI в блоке «Управление с ПК».';
 if(lamp55.running||ledRefresh571||ledStopping571)return 'В блоке «Управление с ПК» нажмите «Выключить». Дождитесь возврата цветов DPI.';
 if(!prefs.blueLamp)return 'Для проверки HS2 выберите внизу палитру «R5 · Синий → фиолетовый → красный».';
 if(edits()||macroDirty()||sideDirty()||$('#palStatus53')?.textContent)return 'Сначала сохраните или отмените правки.';
 if(busy||test.active||storeProgress||recSession||macroTask||sideTask||rxWaiting||pulseLast?.active||pulsePending)return 'Дождитесь завершения текущей операции.';
 if(previewFrame51)return 'Остановите просмотр разряда, чтобы проверить выбранный цвет на R5.';
 return '';
}
function hsTime573(){
 const clock=$('#hsTime573');
 if(!clock)return;
 const left=hs573?.deadline?Math.max(0,Math.ceil((hs573.deadline-performance.now())/1000)):0;
 clock.textContent=hs573?.phase==='waiting'&&!hs573.cancelled&&left>0?left+' с':'';
}
function paintHS573(){
 const action=$('#hsActions573');
 if(!action)return;
 const s=hs573,active=!!s;
 const reason=active?'':hsBlock573();
 for(const mode of $$('[data-hs-mode]'))mode.disabled=!!(active||busy||ledOwnsDevice571()||$('#palStatus53')?.textContent);
 for(const button of [$('#hsShow573'),$('#hsScale573')]){
    button.disabled=active||!!reason;
    button.title=reason;
 }
 action.hidden=active;
 $('#hsHint573').hidden=active;
 const h=$('#hsHint573'),current=chargePreview51??liveCharge51();
 const sample=$('#hsPercent573');
 if(sample)sample.textContent=current==null?'Показать цвет на мыши':'Показать '+Math.round(current)+'% на мыши';
 let hint='HS2 · Дождитесь надписи «Нажмите DPI» и нажмите нижнюю кнопку один раз. Показ длится 3 секунды.';
 if(chargePreview51!=null)hint='Выбрано '+Math.round(chargePreview51)+'%. Для одного цвета нажмите «Показать '+Math.round(chargePreview51)+'% на мыши». Для всех цветов выберите «Показать разряд на мыши».';
 if(hsReceipt573&&hsReceipt573.slot===num()&&performance.now()<hsReceipt573.until&&chargePreview51==null)hint=hsReceipt573.message;
 if(previewFrame51)hint='Сейчас идёт анимация только на экране. Нажмите «Остановить», затем «Показать разряд на мыши».';
 h.textContent=previewFrame51?hint:reason||hint;
 $('#hsPlay573').hidden=!active;
 $('#chargeDemo51').disabled=active;
 $('#sweep51').disabled=active;
 $('#actual51').disabled=active||chargePreview51==null;
 $('aside').inert=active;
 for(const node of $$('#main > .battery > :not(.chargeStage51)'))node.inert=active;
 const refresh=$('#windowTools [data-a="refresh"]');
 if(refresh)refresh.disabled=!!(active||busy||test.active||lamp55.running);
 if(!active)return;
 const phase=s.cancelled&&s.phase!=='restore'?'stopping':s.phase;
 const titles={prepare:'Проверяем настройки…',waiting:'Нажмите DPI снизу один раз',show:'Смотрите на индикатор R5',restore:'Возвращаем настройки…',stopping:'Останавливаем тест…'};
 const detail={prepare:'Дождитесь приглашения. Пока не нажимайте DPI.',waiting:'На запуск есть 120 секунд. Показ длится около 3 секунд.',show:'Больше не нажимайте DPI. Дождитесь окончания показа.',restore:'Оставьте мышь на связи до завершения сверки.',stopping:'Не нажимайте кнопки и оставьте мышь на связи.'};
 const title=$('#hsState573'),text=$('#hsText573');
 if(title.textContent!==titles[phase])title.textContent=titles[phase];
 const msg=phase==='waiting'?'Смотрите на колесо. Показ начнётся сразу после нажатия. Больше не нажимайте DPI.':(phase==='stopping'?'':s.message)||detail[phase];
 if(text.textContent!==msg)text.textContent=msg;
 const stop=$('#hsStop573');
 stop.disabled=phase==='restore'||s.cancelled;
 stop.textContent=phase==='show'?'Остановить':'Отменить';
 hsTime573();
}
function requestHS573(scale){
 if(hs573||confirmFn||page!=='battery')return;
 const reason=hsBlock573();
 if(reason)return toast(reason,true);
 const percent=scale?-1:Math.round(chargePreview51??liveCharge51());
 if(!Number.isInteger(percent)||percent< -1||percent>100)return;
 const profile=num(),snapshot=JSON.stringify([dev.stage,dev.dpi,dev.dpiColors,dev.buttons]),fade=fadeMode574();
 const goal=scale?'Синий при 100%, фиолетовый при 50%, затем красные вспышки при 5%.':
    'Уровень '+percent+'% · '+(percent<=5?'красные вспышки':hex57(calibrated57(percent)))+'.';
 ask(scale?'Показать разряд на мыши?':'Показать '+percent+'% на мыши?',
    '<div class="hsConfirm573"><p><b>'+goal+'</b> Заряд аккумулятора останется прежним.</p>'+
    '<p>Палитра '+(fade?'HS2 Fade':'HS2')+'. Для проверки нужна R5 с HS2 или HS2 Fade в режиме 2,4 ГГц. Тест не меняет прошивку.</p>'+
    '<p><b>Пока не нажимайте DPI.</b> Сначала нажмите «Начать». Когда появится надпись «Нажмите DPI снизу один раз», нажмите эту кнопку и смотрите на огонёк 3 секунды. На запуск есть 2 минуты.</p>'+
    '<p>Ступень и цвета DPI временно изменятся. PRO вернёт их после проверки. До окончания не переключайте профиль и не отключайте мышь.</p></div>',
    'Начать · HS2 установлена',()=>{
      if(hs573)return;
      const blocked=hsBlock573();
      if(blocked||page!=='battery'||profile!==num()||fadeMode574()!==fade||snapshot!==JSON.stringify([dev.stage,dev.dpi,dev.dpiColors,dev.buttons]))
         return toast(blocked||'Данные изменились. Проверьте профиль и начните заново.',true);
      stopPreview51(true);
      clearTimeout(timer);$('#toast').className='';
      if(percent>=0)chargePreview51=percent;
      hsReceipt573=null;hs573={phase:'prepare',percent,cancelled:false,rgb:-1,deadline:0,message:''};
      showCharge51();paintLamp55();
      $('.chargeStage51').scrollIntoView({block:'nearest'});
      $('#hsStop573').focus({preventScroll:true});
      post('hsPreview',{percent});
    });
}
function stopHS573(){
 if(!hs573||hs573.cancelled||hs573.phase==='restore')return;
 hs573.cancelled=true;
 clearInterval(hsClock573);hsClock573=0;
 paintHS573();post('hsPreviewStop');
}
function hsReply573(d){
 const s=hs573;
 if(!s||!d||!['waiting','show','restore','done','error'].includes(d.phase))return;
 const msg=typeof d.message==='string'?d.message:'';
 if(d.phase==='done'||d.phase==='error'){
   clearInterval(hsClock573);hsClock573=0;
     const retry=d.phase==='error'&&s.phase==='prepare'&&!s.cancelled&&s.percent>=0&&/ступен|DPI измени/i.test(msg);
     hs573=null;stopPreview51(true);
     if(retry)chargePreview51=s.percent;
     if(d.phase==='done')hsReceipt573={slot:num(),until:performance.now()+15000,message:
       (s.percent===-1?'R5 подтвердила 100%, 50% и две красные вспышки. ':'R5 подтвердила тест '+s.percent+'%. ')+'Исходные цвета и ступень DPI восстановлены.'};
   showCharge51();paintLamp55();
   toast(msg||(d.phase==='error'?'Ошибка проверки. Сверьте настройки DPI.':'Проверка завершена.'),d.phase==='error');
   return;
 }
 if((s.cancelled||s.phase==='restore')&&d.phase!=='restore')return;
 if(d.phase==='waiting'&&s.phase==='show')return;
 s.phase=d.phase;s.message=msg;
 if(d.phase==='waiting'){
   if(!s.deadline){
      s.deadline=performance.now()+120000;
      hsClock573=setInterval(hsTime573,500);
   }
 }else{
   clearInterval(hsClock573);hsClock573=0;
   if(d.phase==='show'){
      s.rgb=Number.isInteger(d.rgb)&&d.rgb>=0&&d.rgb<=0xffffff?d.rgb:-1;
      chargePreview51=Number.isInteger(d.percent)&&d.percent>=0&&d.percent<=100?d.percent:
        s.percent>=0?s.percent:s.rgb===0x0000ff?100:(s.rgb===0x8000ff||s.rgb===0x370069)?50:s.rgb<0?null:5;
   }else stopPreview51(true);
 }
 showCharge51();
}
document.addEventListener('click',e=>{
 const id=e.target.closest('button')?.id;
 if(id==='hsShow573'||id==='hsScale573')requestHS573(id==='hsScale573');
 if(id==='hsStop573')stopHS573();
});
document.addEventListener('keydown',e=>{
 if(hs573&&e.key==='Escape'){
   e.preventDefault();e.stopImmediatePropagation();stopHS573();
 }
},true);
