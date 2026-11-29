// Progressive enhancement of the static Blazor shell. No credentials or API data are stored.
(() => {
    const mobile = window.matchMedia('(max-width: 900px)');
    let workspace;
    let lastToggle;
    let isOpen = true;
    const normalize = value => value.normalize('NFKD').replace(/[\u064B-\u065F\u0670\u0640]/g, '').replace(/[أإآ]/g, 'ا').toLowerCase();
    function setOpen(open, restoreFocus = false) {
        if (!workspace) return;
        isOpen = open;
        workspace.classList.toggle('workspace-menu-closed', !open);
        workspace.classList.toggle('workspace-mobile-open', open && mobile.matches);
        workspace.querySelector('.market-sidebar').inert = !open;
        workspace.querySelector('.market-main').inert = open && mobile.matches;
        workspace.querySelector('[data-menu-toggle]').setAttribute('aria-expanded', String(open));
        workspace.querySelector('.workspace-backdrop').hidden = !(open && mobile.matches);
        document.body.classList.toggle('workspace-scroll-lock', open && mobile.matches);
        if (restoreFocus) lastToggle?.focus();
    }
    function initialize() {
        workspace = document.querySelector('[data-workspace]');
        document.body.classList.remove('workspace-scroll-lock');
        if (!workspace) return;
        workspace.classList.add('workspace-enhanced');
        workspace.querySelector('[data-menu-toggle]').hidden = false;
        workspace.querySelector('[data-nav-search-wrap]').hidden = false;
        setOpen(!mobile.matches);
    }
    document.addEventListener('click', event => {
        if (!(event.target instanceof Element) || !workspace) return;
        const toggle = event.target.closest('[data-menu-toggle]');
        if (toggle) {
            lastToggle = toggle; setOpen(!isOpen);
            if (isOpen && mobile.matches) workspace.querySelector('[data-menu-close]').focus();
        } else if (event.target.closest('[data-menu-close]')) setOpen(false, true);
        else if (mobile.matches && event.target.closest('.market-navigation a')) setOpen(false);
    });
    document.addEventListener('keydown', event => {
        if (!workspace || !mobile.matches || !isOpen) return;
        if (event.key === 'Escape') { event.preventDefault(); setOpen(false, true); }
        if (event.key !== 'Tab') return;
        const focusable = [...workspace.querySelector('.market-sidebar').querySelectorAll('a[href], button, input')]
            .filter(element => element.getClientRects().length && !element.disabled);
        const first = focusable[0], last = focusable.at(-1);
        if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last?.focus(); }
        else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first?.focus(); }
    });
    document.addEventListener('input', event => {
        if (!(event.target instanceof Element) || !event.target.matches('[data-nav-search]') || !workspace) return;
        const query = normalize(event.target.value.trim()); let matches = 0;
        workspace.querySelectorAll('[data-nav-group]').forEach(group => {
            let groupMatches = 0;
            group.querySelectorAll('[data-nav-item]').forEach(item => {
                const visible = normalize(item.textContent).includes(query);
                item.hidden = !visible; if (visible) groupMatches++;
            });
            group.hidden = !groupMatches; matches += groupMatches;
        });
        workspace.querySelector('[data-nav-empty]').hidden = matches > 0 || !query;
    });
    mobile.addEventListener('change', () => setOpen(!mobile.matches));
    // Move to the form opened by the user, instead of leaving it below the viewport.
    const reveal = new MutationObserver(records => {
        for (const rec of records) for (const node of rec.addedNodes) {
            if (!(node instanceof Element)) continue;
            const panel = node.matches('[data-focus-on-open]') ? node : node.querySelector('[data-focus-on-open]');
            if (!panel) continue;
            requestAnimationFrame(() => {
                if (!panel.isConnected) return;
                panel.setAttribute('tabindex','-1');
                panel.focus({preventScroll:true});
                panel.scrollIntoView({block:'start',behavior:window.matchMedia('(prefers-reduced-motion: reduce)').matches?'instant':'smooth'});
            });
            return;
        }
    });
    reveal.observe(document.body,{childList:true,subtree:true});
    initialize();
    if (window.Blazor) Blazor.addEventListener('enhancedload', initialize);
})();

if(window.Blazor)Blazor.addEventListener("enhancedload",()=>window.marketUI?.applyTheme());
