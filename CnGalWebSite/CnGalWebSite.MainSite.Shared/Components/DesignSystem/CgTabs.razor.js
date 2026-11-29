export function mount(root, { signal }) {
    const owned = selector => [...root.querySelectorAll(selector)].filter(el => el.closest('cg-tabs') === root);
    const tabs = () => owned('[role="tab"][data-cg-tab-key]');
    const panels = () => owned('[role="tabpanel"][data-cg-tab-panel]');

    function scrollTabIntoBar(tab) {
        const bar = tab.closest('.cg-tabs__bar');
        if (!bar || bar.scrollWidth <= bar.clientWidth + 1) return;
        const left = tab.offsetLeft - bar.offsetLeft - (bar.clientWidth - tab.clientWidth) / 2;
        const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
        bar.scrollTo({ left: Math.max(0, left), behavior });
    }

    function applyState(activeKey, { scroll = false } = {}) {
        const tabList = tabs();
        if (!tabList.length) return;
        const targetKey = tabList.some(t => t.dataset.cgTabKey === activeKey)
            ? activeKey
            : (tabList.find(t => t.getAttribute('aria-selected') === 'true') ?? tabList[0]).dataset.cgTabKey;

        for (const tab of tabList) {
            const active = tab.dataset.cgTabKey === targetKey;
            tab.setAttribute('aria-selected', active ? 'true' : 'false');
            tab.setAttribute('tabindex', active ? '0' : '-1');
            tab.toggleAttribute('focusgroupstart', active);
            if (active && scroll) scrollTabIntoBar(tab);
        }

        for (const panel of panels()) {
            const active = panel.dataset.cgTabPanel === targetKey;
            if (active) {
                panel.removeAttribute('hidden');
            } else if (panel.getAttribute('hidden') !== 'until-found') {
                panel.setAttribute('hidden', 'until-found');
            }
        }
    }

    function update() {
        applyState(undefined);
    }

    root.addEventListener('click', event => {
        const tab = event.target.closest?.('[role="tab"][data-cg-tab-key]');
        if (!tab || tab.closest('cg-tabs') !== root) return;
        applyState(tab.dataset.cgTabKey, { scroll: true });
    }, { signal });

    root.addEventListener('keydown', event => {
        const current = event.target.closest?.('[role="tab"][data-cg-tab-key]');
        if (!current || current.closest('cg-tabs') !== root) return;
        const tabList = tabs();
        const index = tabList.indexOf(current);
        if (index < 0) return;

        let nextIndex = -1;
        switch (event.key) {
            case 'ArrowRight':
                nextIndex = (index + 1) % tabList.length;
                break;
            case 'ArrowLeft':
                nextIndex = (index - 1 + tabList.length) % tabList.length;
                break;
            case 'Home':
                nextIndex = 0;
                break;
            case 'End':
                nextIndex = tabList.length - 1;
                break;
            default:
                return;
        }

        event.preventDefault();
        const nextTab = tabList[nextIndex];
        nextTab.focus();
        nextTab.click();
    }, { signal });

    root.addEventListener('beforematch', event => {
        const panel = event.target.closest?.('[role="tabpanel"][data-cg-tab-panel]');
        if (!panel || panel.closest('cg-tabs') !== root) return;
        const matchingTab = tabs().find(t => t.dataset.cgTabKey === panel.dataset.cgTabPanel);
        if (matchingTab) {
            matchingTab.click();
        } else {
            applyState(panel.dataset.cgTabPanel, { scroll: true });
        }
    }, { signal });

    update();
    return { update, dispose() { } };
}
