// Move focus only for the current attempt. Background refreshes and typing never trigger it.
(() => {
    const fields = 'input:not([type=hidden]),select,textarea';
    const messages = '.validation-summary-errors,.field-validation-error,.validation-message,.validation-errors,.purchase-validation[role=alert],.categories-alert-error,.monitor-error,.product-save-error,.products-error';
    const shown = el => el && el.getClientRects().length && !el.closest('[hidden],[inert]');
    const all = (root, selector) => [...root.querySelectorAll(selector)].filter(shown);
    const errors = root => all(root, messages).filter(el => el.textContent.trim());
    let attempt, frame, timer, sequence=0;
    function clear() { attempt = null; clearTimeout(timer); cancelAnimationFrame(frame); }
    function focus(el) {
        if (!el.matches(fields)) el.setAttribute('tabindex', '-1');
        el.dataset.marketErrorFocus = '';
        el.addEventListener('blur', () => delete el.dataset.marketErrorFocus, {once:true});
        el.focus({preventScroll:true});
        el.scrollIntoView({block:'center', behavior:matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth'});
    }
    function choose(scope, message) {
        const inputs = all(scope, fields).filter(el => !el.matches(':disabled'));
        const field = inputs.find(el => el.matches('.invalid,.input-validation-error,[aria-invalid="true"]') ||
            (message && message.hasAttribute('data-valmsg-for') && el.name === message.getAttribute('data-valmsg-for')));
        if (field && message && !field.getAttribute('aria-describedby')?.split(/\s+/).includes(message.id)) {
            // Associate the current validation explanation without removing existing hints.
            if (!message.id) message.id = 'market-validation-' + (++sequence);
            const id = message.id;
            field.setAttribute('aria-describedby', [field.getAttribute('aria-describedby'),id].filter(Boolean).join(' '));
            field.addEventListener('input', () => {
                const remaining = (field.getAttribute('aria-describedby') || '').split(/\s+/).filter(x => x && x !== id);
                if (remaining.length) field.setAttribute('aria-describedby', remaining.join(' '));
                else field.removeAttribute('aria-describedby');
            },{once:true});
        }
        return field || message;
    }
    function arm(target, submitting) {
        clear();
        const page = target.closest('dialog.ux-dialog,main') || document.body;
        const form = target.closest('form,fieldset,[data-focus-on-open],dialog.ux-dialog');
        attempt = {page, form, submitting, seen:new Map(errors(page).map(el => [el,el.textContent]))};
        timer = setTimeout(clear, 30000);
    }
    function check() {
        if (!attempt) return;
        const {page,form,submitting,seen} = attempt;
        if (!page.isConnected || (form && !form.isConnected)) return clear();
        if (page.querySelector('.monitor-loading') || document.querySelector('.market-confirm[open]')) return;
        const changed = errors(page).find(el => !seen.has(el) || seen.get(el) !== el.textContent);
        const message = changed || (submitting && form && errors(form)[0]);
        const el = form && submitting ? choose(form,message) : message && (form ? choose(form,message) : message);
        if (el) { clear(); focus(el); }
    }
    function schedule() { cancelAnimationFrame(frame); frame=requestAnimationFrame(check); }
    document.addEventListener('click', e => {
        const b = e.target.closest?.('button,input[type=submit]');
        if (b?.closest('.market-confirm')) return;
        if (!b) return clear();
        arm(b, !!b.form && b.type==='submit');
    },true);
    document.addEventListener('submit', e => { arm(e.target,true); schedule(); },true);
    document.addEventListener('invalid', e => {
        if (!e.target.form) return;
        const invalid = all(e.target.form,fields).find(el => el.willValidate && !el.validity.valid);
        if (invalid===e.target) { clear(); requestAnimationFrame(()=>{if(shown(invalid))focus(invalid);}); }
    },true);
    document.addEventListener('input',clear,true);
    document.addEventListener('keydown',e=>{if(e.key==='Tab'||e.key==='Escape')clear();},true);
    new MutationObserver(()=>{if(attempt)schedule();}).observe(document.body,{subtree:true,childList:true,characterData:true,attributes:true,attributeFilter:['class','aria-invalid','disabled']});
    // Razor account pages do a full POST and render their own server-side summary.
    const summary = errors(document).find(el=>el.matches('.validation-summary-errors,.field-validation-error'));
    if(summary) requestAnimationFrame(()=>focus(choose(summary.closest('form') || document,summary)));
})();
