const {test}=require('node:test');
const assert=require('node:assert/strict');
const vm=require('node:vm');
const {readFileSync}=require('node:fs');
const source=readFileSync(require('node:path').join(__dirname,'../../src/MarketApp.Web/wwwroot/js/form-feedback.js'),'utf8');
function fixture(invalid=false,ssr=false) {
    let paint, notify, focused;
    const handlers={}, visible=[], attrs=new Map();
    const input={...element(),invalid,name:'code',getAttribute:k=>attrs.get(k),setAttribute:(k,v)=>attrs.set(k,v),
        matches:s=>s.startsWith('input')||s.startsWith('.invalid')&&input.invalid};
    const message={...element(),textContent:'Missing',id:'msg',matches:s=>ssr&&s.includes('summary'),hasAttribute:()=>false};
    const body={...element(),querySelectorAll:s=>s.startsWith('input')?[input]:visible};
    const form={...body};form.closest=s=>s==='main'?body:form;
    message.closest=s=>s==='form'?form:null;
    const button={...element(),form,type:'submit',closest:s=>s==='main'?body:s.startsWith('button')?button:form};
    function element(){return {isConnected:true,getClientRects:()=>[1],closest:()=>null,matches:()=>false,setAttribute(){},addEventListener(){},focus(){focused=this;},scrollIntoView(){},dataset:{}};}
    if(ssr) visible.push(message);
    vm.runInNewContext(source,{document:{body,addEventListener:(k,f)=>handlers[k]=f,querySelectorAll:body.querySelectorAll},
        matchMedia:()=>({matches:true}),requestAnimationFrame:f=>(paint=f,1),cancelAnimationFrame:()=>paint=null,
        setTimeout:()=>1,clearTimeout:()=>{},MutationObserver:class{constructor(f){notify=f;} observe(){}}});
    const flush=()=>{const f=paint;paint=null;f?.();};
    return {input,message,attrs,visible,focus:()=>focused,submit:()=>handlers.submit({target:form}),
        type:()=>handlers.input({target:input}),flush,render:()=>{notify();flush();}};
}
test('a field error after submit focuses the field and retains its hint',()=>{
    const f=fixture();f.attrs.set('aria-describedby','hint');f.submit();f.flush();assert.equal(f.focus(),undefined);
    f.visible.push(f.message);f.input.invalid=true;f.render();assert.equal(f.focus(),f.input);assert.equal(f.attrs.get('aria-describedby'),'hint msg');
});
test('a delayed server rejection without a field focuses the summary',()=>{
    const f=fixture();f.submit();f.flush();f.visible.push(f.message);f.render();assert.equal(f.focus(),f.message);
});
test('user typing cancels pending focus and background events do not steal it',()=>{
    const f=fixture();f.submit();f.type();f.visible.push(f.message);f.render();assert.equal(f.focus(),undefined);
});
test('a server-rendered account form focuses its invalid input on load',()=>{
    const f=fixture(true,true);f.flush();assert.equal(f.focus(),f.input);
});
