import { observeContent } from './component-lifecycle.js';

export function mount(root, { signal }) {
    const scope = root.closest('article, [data-cg-edit-root]') ?? root.parentElement;
    // Fieldset disables native controls. Stop custom drag/drop, menus and upload handlers too.
    for (const type of ['click', 'dblclick', 'dragstart', 'dragover', 'drop', 'paste', 'beforeinput', 'keydown', 'pointerdown']) {
        scope.addEventListener(type, event => {
            const field = event.target.closest('fieldset[data-readonly="true"]');
            if (!field || event.target.closest('summary, a[href]')) return;
            if (type === 'keydown' && (event.key === 'Tab' || (event.ctrlKey || event.metaKey) &&
                ['a', 'c'].includes(event.key.toLowerCase()))) return;
            if (type !== 'pointerdown') event.preventDefault();
            event.stopImmediatePropagation();
        }, { capture: true, signal });
    }
    const validation = new MutationObserver(() => {
        const invalid = scope.querySelector('fieldset[data-section][aria-invalid="true"]');
        if (!invalid) return;
        invalid.scrollIntoView({ block: 'start' });
        invalid.querySelector('[aria-invalid="true"]:not(:disabled), input:invalid, textarea:invalid')?.focus({ preventScroll: true });
    });
    validation.observe(scope, { subtree: true, attributes: true, attributeFilter: ['aria-invalid'] });
    const targets = new Map();
    function setActive(activeLink) {
        for (const [, link] of targets) {
            const active = link === activeLink;
            link.classList.toggle('cg-edit-nav-item--active', active);
            link.setAttribute('aria-current', active ? 'location' : 'false');
        }
        const nav = activeLink?.closest('.cg-edit-sidebar__nav');
        if (nav && nav.scrollWidth > nav.clientWidth) {
            const navRect = nav.getBoundingClientRect();
            const linkRect = activeLink.getBoundingClientRect();
            const targetLeft = nav.scrollLeft + (linkRect.left - navRect.left) - (nav.clientWidth - linkRect.width) / 2;
            const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
            nav.scrollTo({ left: Math.max(0, targetLeft), behavior });
        }
    }

    const observer = new IntersectionObserver(entries => {
        for (const entry of entries) {
            if (!entry.isIntersecting || !targets.has(entry.target)) continue;
            setActive(targets.get(entry.target));
        }
    }, { rootMargin: '-10% 0px -60% 0px', threshold: 0 });

    function update() {
        observer.disconnect();
        targets.clear();
        for (const link of root.querySelectorAll('.cg-edit-nav-item[href^="#"]')) {
            const section = scope.querySelector(`[id="${CSS.escape(link.hash.slice(1))}"]`);
            if (!section) continue;
            // 分区提示在只读 fieldset 外，定位和高亮都要包含它。
            const target = section.closest('.cg-edit-section') ?? section;
            targets.set(target, link);
            observer.observe(target);
        }
    }

    // 选择当前版本或刷新锁定状态时，Blazor 会替换带 @key 的分区。
    const stopObserving = observeContent(scope, update, record =>
        record.type === 'childList' && [...record.addedNodes, ...record.removedNodes].some(node =>
            node.nodeType === Node.ELEMENT_NODE && node.matches('.cg-edit-section, section[id], .cg-edit-nav-item')));

    root.addEventListener('click', event => {
        const noteJump = event.target.closest('[data-cg-edit-note-jump]');
        if (noteJump) {
            const noteContainer = root.querySelector('.cg-edit-sidebar__note');
            if (noteContainer) {
                const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
                noteContainer.scrollIntoView({ block: 'center', behavior });
                noteContainer.querySelector('textarea:not(:disabled)')?.focus({ preventScroll: true });
            }
            return;
        }
        const link = event.target.closest('.cg-edit-nav-item');
        if (!link) return;
        for (const [target, item] of targets) {
            if (item !== link) continue;
            event.preventDefault();
            setActive(item);
            const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
            target.scrollIntoView({ block: 'start', behavior });
            break;
        }
    }, { signal });

    function dispose() {
        stopObserving();
        observer.disconnect();
        validation.disconnect();
    }
    signal.addEventListener('abort', dispose, { once: true });
    return { update, dispose };
}
