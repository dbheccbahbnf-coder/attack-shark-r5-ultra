'use strict';
(function(){
 'use strict';
 // The WebView is redrawn on battery updates. Only page changes and visible state
 // changes should produce motion. Live graphs keep their real sample positions.
 const root=document.documentElement;
 const reduced=matchMedia('(prefers-reduced-motion: reduce)');
 const titles={full:'Полная',light:'Лёгкая',off:'Выключена'};
 let level='full',view='',lastStatus='',previous=new Map(),oldNavY=null,oldMetrics='',seenGraph=false;
 const full=()=>root.dataset.motion==='full';
 const animations=new Set();
 const restore=value=>{
  level=Object.hasOwn(titles,value)?value:'full';
  const next=reduced.matches?'off':level;
  if(root.dataset.motion!==next){
    for(const a of animations)a.cancel();
    root.dataset.motion=next;
  }
  if($('#motionMode'))$('#motionMode').value=level;
  if($('#motionHint'))$('#motionHint').textContent=hint();
 };
 const hint=()=>reduced.matches?'Движение отключено в Windows.':'Лёгкая анимация снижает нагрузку на графику.';
 const ui=()=>`<div class="rowSetting"><div class="grow"><h3>Анимация</h3><p id="motionHint">${hint()}</p></div><select id="motionMode" aria-label="Анимация интерфейса">${Object.entries(titles).map(([v,t])=>`<option value="${v}"${level===v?' selected':''}>${t}</option>`).join('')}</select></div>`;
 function play(el,frames,duration=230,delay=0){
  if(!el||document.hidden||root.dataset.motion==='off'||!el.animate)return;
  const a=el.animate(frames,{duration,delay,easing:'cubic-bezier(.18,.75,.22,1)',fill:delay?'backwards':'none'});
  animations.add(a);
  a.onfinish=a.oncancel=()=>animations.delete(a);
 }
 function enter(el,axis='Y',distance=7,delay=0){
  if(!el)return;
  if(full())play(el,[{opacity:.52,transform:`translate${axis}(${distance}px)`},{opacity:1,transform:'none'}],275,delay);
  else play(el,[{opacity:.68},{opacity:1}],110);
 }
 function layer(n){
  if(!full())return;
  for(const el of $$('.mapCall40,.activeKey40'))enter(el,'X',n?5:-5);
  for(const path of $$('.mapUnit>svg path'))play(path,[{opacity:.22},{opacity:1}],290);
 }
 function state(changed){
  const next=new Map();
  for(const el of $$('#main button[data-a]:is([aria-pressed],.switch,.active,.on),#saveBar:not([hidden]),.mapUnit.active,.level,.stage,.activeKey40')){
    const name=el.dataset.a||el.id||el.className;
    const value=el.dataset.a?el.className+' '+el.getAttribute('aria-pressed'):el.textContent;
    if(!changed&&previous.get(name)!==value&&el.offsetWidth>0){
      if(el.classList.contains('mapUnit')||el.classList.contains('activeKey40'))enter(el.classList.contains('mapUnit')?el.querySelector('.mapPin40'):el,'X',3);
      else if(el.id==='saveBar')enter(el,'Y',6);
      else if(el.matches('button:enabled'))play(el,full()?[{opacity:.67,scale:'.975'},{opacity:1,scale:'1'}]:[{opacity:.64},{opacity:1}],145);
    }
    next.set(name,value);
  }
  previous=next;
 }
 function graphs(){
  const target=$('#main .chart svg,#main .pGraph svg');
  if(!target||seenGraph||!full())return;
  seenGraph=true;
  play(target,[{clipPath:'inset(0 96% 0 0)'},{clipPath:'inset(0 0 0 0)'}],460);
 }
 function renderPage(name){
  const changed=view!==name;
  if(changed){
   view=name;seenGraph=false;
   const nav=$('aside .nav.on');
   if(nav){
     const y=nav.getBoundingClientRect().top;
     if(full()&&oldNavY!=null)play(nav.querySelector('svg'),[{translate:'0 '+Math.sign(oldNavY-y)*8+'px',opacity:.35},{translate:'0 0',opacity:1}],210);
     oldNavY=y;
   }
   enter($('#pageTitle'),'X',-6);
   if(full()){
    const panels=$$('#main>div>:not([hidden],.sticky)');
    panels.slice(0,7).forEach((el,i)=>enter(el,'Y',9,Math.min(i*29,125)));
    for(const el of $$('.level i.on'))play(el,[{opacity:.1},{opacity:1}],180,Math.min(20*[...el.parentElement.children].indexOf(el),300));
    if(name==='buttons')layer(1);
    if(name==='home')play($('.dockStation51 .dock51'),[{transform:'translate(18px,12px) rotate(6deg)',opacity:.2},{transform:'none',opacity:1}],540,110);
    if(name==='battery'){
      const ring=$('#chargeArc51');
      if(ring)play(ring,[{strokeDasharray:'0 100'},{strokeDasharray:ring.getAttribute('stroke-dasharray')}],520);
    }
   }else enter($('#main>div'));
  }
  const stat=$('#status').textContent;
  if(stat!==lastStatus){enter($('#status'),'X',-3);lastStatus=stat;}
  const values=$$('.home .metric .value').map(v=>v.textContent).join();
  if(name==='home'&&full()&&(changed||values!==oldMetrics)){
   oldMetrics=values;
   for(const gauge of $$('.gaugeFill'))play(gauge,[{strokeDasharray:'0 100'},{strokeDasharray:gauge.getAttribute('stroke-dasharray')}],625);
   for(const el of $$('.metric .value'))enter(el,'Y',4);
   if(changed){
    play($('.strike50'),[{translate:'22px -18px',opacity:.55},{translate:'0 0',opacity:1}],525);
    play($('.mouseart'),[{translate:'8px -15px',rotate:'-6deg'},{translate:'0 0',rotate:'0deg'}],565);
   }
  }
  state(changed);graphs();
 }
 document.addEventListener('change',e=>{
   if(e.target.id!=='motionMode')return;
   const mode=e.target.value;
   if(!Object.hasOwn(titles,mode)||mode===level)return;
   prefs.motion=mode;restore(mode);post('uiMotion',{mode});enter(e.target.closest('.rowSetting'),'X',6);
 });
 reduced.addEventListener('change',()=>restore(level));
 document.addEventListener('visibilitychange',()=>{if(document.hidden)for(const a of animations)a.cancel()});
 window.proMotion={restore,full,setting:ui,layer,render:renderPage,dialog:()=>enter($('#modal .dialog'),'Y',11),graphs};
 restore(prefs.motion);renderPage(page);
 if(full())$$('#navigation .nav').forEach((el,i)=>enter(el,'X',-8,14*i));
})();
