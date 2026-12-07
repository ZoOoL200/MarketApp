// Progressive enhancement of the static Blazor shell. No credentials or API data are stored.
(() => {
    const mobile = window.matchMedia('(max-width: 1079px)');
    let workspace;
    let lastToggle;
    let isOpen = true;
    const normalize = value => value.normalize('NFKD').replace(/[\u064B-\u065F\u0670\u0640]/g, '').replace(/[أإآ]/g, 'ا').toLowerCase();
    function setOpen(open, restoreFocus = false) {
        if (!workspace) return;
        isOpen = open;
        workspace.classList.toggle('workspace-menu-closed', !open);
        workspace.classList.toggle('workspace-mobile-open', open && mobile.matches);
        workspace.querySelector('.wa-side').inert = !open;
        workspace.querySelector('.wa-main').inert = open && mobile.matches;
        workspace.querySelectorAll('[data-menu-toggle]').forEach(t => t.setAttribute('aria-expanded', String(open && mobile.matches)));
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
        const searchWrap = workspace.querySelector('[data-nav-search-wrap]'); if (searchWrap) searchWrap.hidden = false;
        setOpen(!mobile.matches);
    }
    document.addEventListener('click', event => {
        if (!(event.target instanceof Element) || !workspace) return;
        const toggle = event.target.closest('[data-menu-toggle]');
        if (toggle) {
            lastToggle = toggle; setOpen(!isOpen);
            if (isOpen && mobile.matches) workspace.querySelector('.wa-side [data-menu-close]')?.focus();
        } else if (event.target.closest('[data-menu-close]')) setOpen(false, true);
        else if (mobile.matches && event.target.closest('.wa-nav a')) setOpen(false);
    });
    document.addEventListener('keydown', event => {
        if (!workspace || !mobile.matches || !isOpen) return;
        if (event.key === 'Escape') { event.preventDefault(); setOpen(false, true); }
        if (event.key !== 'Tab') return;
        const focusable = [...workspace.querySelector('.wa-side').querySelectorAll('a[href], button, input')]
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
    document.addEventListener('keydown', event => {
        if (!workspace || event.isComposing || document.querySelector('dialog[open]')) return;
        const input = workspace.querySelector('[data-nav-search]');
        if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k' && input) {
            event.preventDefault();
            lastToggle = workspace.querySelector('[data-menu-toggle]');
            setOpen(true);
            input.focus();
            input.select();
        }
        if (event.target === input && event.key === 'Enter') {
            event.preventDefault();
            workspace.querySelector('[data-nav-item]:not([hidden])')?.click();
        }
        if (event.key === 'Enter' && event.target.matches('[data-product-query]')) {
            event.preventDefault();
            event.target.closest('.portal-picker').querySelector('[data-product-search]').click();
        }
    });

    // Keep focus tied to the original button while the list is filtered or refreshed.
    let opener, dialog, restore, pager;
    function moveTo(target) {
        if (!target) return;
        target.tabIndex = -1;
        target.focus({preventScroll:true});
        target.scrollIntoView({block:'start',behavior:matchMedia('(prefers-reduced-motion: reduce)').matches?'instant':'smooth'});
    }
    document.addEventListener('click', event => {
        const button = event.target.closest?.('button');
        if (!button) return;
        if (button.dataset.jump) moveTo(document.getElementById(button.dataset.jump));
        if (!dialog) opener = button;
        const nav = button.closest('.suppliers-pagination,.products-pagination');
        pager = nav ? { nav, text:nav.textContent, parent:nav.parentElement } : null;
    },true);

    function updateInteraction() {
        if (dialog && !dialog.isConnected) {
            dialog = null;
            opener = null;
        }
        const next = document.querySelector('dialog.ux-dialog:not([open])');
        if (next) {
            dialog = next;
            restore = opener || document.activeElement;
            next.addEventListener('cancel', event => {
                event.preventDefault();
                next.querySelector('[data-close-dialog]')?.click();
            });
            next.showModal();
            next.querySelector('h2')?.focus({preventScroll:true});
        }
        if (!dialog && restore && !document.querySelector('dialog[open]')) {
            if (restore.matches(':disabled') && restore.isConnected) return;
            const target = restore.isConnected ? restore : document.querySelector('#main-content h1');
            restore = null;
            if (target && document.activeElement === document.body) {
                if (target.matches('h1')) target.tabIndex = -1;
                target.focus({preventScroll:true});
            }
        }
        if (!pager) return;
        const {nav, text, parent} = pager;
        if (!parent.isConnected) { pager = null; return; }
        if (nav.isConnected && nav.textContent === text) return;
        const active = nav.isConnected ? nav : parent.querySelector('.suppliers-pagination,.products-pagination');
        if (!active) return;
        let result = active.previousElementSibling;
        while (result && !result.matches('.purchase-table-wrap,.products-grid,.portal-options,.notification-list,.suppliers-grid,.categories-table-container,table'))
            result = result.previousElementSibling;
        pager = null;
        moveTo(result);
    }
    new MutationObserver(updateInteraction).observe(document.body, {
        childList:true, subtree:true, characterData:true, attributes:true, attributeFilter:['disabled']
    });
    updateInteraction();

    // Move to the form opened by the user, instead of leaving it below the viewport.
    const reveal = new MutationObserver(records => {
        for (const rec of records) for (const node of rec.addedNodes) {
            if (!(node instanceof Element)) continue;
            const panel = node.matches('[data-focus-on-open]') ? node : node.querySelector('[data-focus-on-open]');
            if (!panel) continue;
            requestAnimationFrame(() => {
                if (!panel.isConnected || document.querySelector('dialog[open]')) return;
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
