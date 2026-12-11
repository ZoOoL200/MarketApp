(() => {
 const key='market.theme', media=matchMedia('(prefers-color-scheme: dark)');
 const read=()=>{try{return localStorage.getItem(key)||'system';}catch{return 'system';}};
 const apply=()=>{const choice=read();document.documentElement.dataset.theme=choice==='system'?(media.matches?'dark':'light'):choice;document.querySelectorAll('[data-theme-choice]').forEach(x=>x.value=choice);};
 apply();media.addEventListener('change',apply);window.addEventListener('storage',e=>{if(e.key===key)apply();});document.addEventListener('DOMContentLoaded',apply);
 document.addEventListener('change',e=>{if(!e.target.matches('[data-theme-choice]'))return;const choice=e.target.value;if(!['dark','light','system'].includes(choice))return;try{localStorage.setItem(key,choice);}catch{}document.documentElement.dataset.theme=choice==='system'?(media.matches?'dark':'light'):choice;});
 document.addEventListener('click',e=>{const t=e.target instanceof Element&&e.target.closest('[data-theme-toggle]');if(!t)return;const next=document.documentElement.dataset.theme==='dark'?'light':'dark';try{localStorage.setItem(key,next);}catch{}apply();});
 window.marketUI={applyTheme:apply,downloadJson:text=>{const url=URL.createObjectURL(new Blob([text],{type:'application/json;charset=utf-8'}));const a=document.createElement('a');a.href=url;a.download='market-audit.json';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000);},
 confirm:(title,message,accept)=>new Promise(resolve=>{
  const previous=document.activeElement,d=document.createElement('dialog');d.className='market-confirm';
  const h=document.createElement('h2');h.id='confirm-title';h.textContent=title;const p=document.createElement('p');p.id='confirm-message';p.textContent=message;d.setAttribute('aria-labelledby',h.id);d.setAttribute('aria-describedby',p.id);
  const actions=document.createElement('div');actions.className='monitor-actions';const cancel=document.createElement('button');cancel.type='button';cancel.className='market-button market-button-secondary';cancel.textContent='رجوع';const ok=document.createElement('button');ok.type='button';ok.className='market-button';ok.textContent=accept;
  let settled=false;const finish=value=>{if(settled)return;settled=true;d.close();d.remove();if(previous?.isConnected)previous.focus();resolve(value);};cancel.onclick=()=>finish(false);ok.onclick=()=>finish(true);d.addEventListener('cancel',e=>{e.preventDefault();finish(false);});actions.append(cancel,ok);d.append(h,p,actions);document.body.append(d);d.showModal();cancel.focus();
 })};
})();
