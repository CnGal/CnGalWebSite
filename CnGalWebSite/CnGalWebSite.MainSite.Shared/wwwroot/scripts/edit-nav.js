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
    signal.addEventListener('abort', () => validation.disconnect(), { once: true });
    let links = [], sections = [];
    function select(id) {
        links.forEach(link => {
            const active = link.hash === `#${id}`;
            link.classList.toggle('cg-edit-nav-active', active);
            const base = [...link.classList].find(name => name.endsWith('-nav-item'));
            if (base) link.classList.toggle(`${base}--active`, active);
            link.setAttribute('aria-current', active ? 'location' : 'false');
        });
    }
    const observer = new IntersectionObserver(entries => {
        for (const entry of entries) if (entry.isIntersecting) select(entry.target.id);
    }, { rootMargin: '-10% 0px -60% 0px', threshold: 0 });
    function update() {
        links = [...root.querySelectorAll('a[href^="#"]')];
        sections = links.map(link => scope.querySelector(`[id="${CSS.escape(link.hash.slice(1))}"]`)).filter(Boolean);
        observer.disconnect();
        sections.forEach(section => observer.observe(section));
    }
    root.addEventListener('click', event => {
        const link = event.target.closest('a[href^="#"]');
        const section = sections.find(item => `#${item.id}` === link?.hash);
        if (!section) return;
        event.preventDefault();
        const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
        window.scrollTo({ top: section.getBoundingClientRect().top + scrollY - 72, behavior });
    }, { signal });
    signal.addEventListener('abort', () => observer.disconnect(), { once: true });
    return { update, dispose() { observer.disconnect(); } };
}
