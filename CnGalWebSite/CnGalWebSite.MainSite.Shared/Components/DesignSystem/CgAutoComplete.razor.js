const MIN_MENU_SPACE = 96;
const PREFERRED_SPACE = 220;
const VIEWPORT_MARGIN = 12;

export function mount(menu, { signal }) {
    const field = menu.closest('[data-cg-autocomplete]');
    if (!field) return { update() {}, dispose() {} };

    const modalContent = field.closest('.cg-modal-content');

    function update() {
        const bounds = modalContent
            ? modalContent.getBoundingClientRect()
            : { top: VIEWPORT_MARGIN, bottom: window.innerHeight - VIEWPORT_MARGIN };
        const anchor = field.getBoundingClientRect();
        const above = Math.max(0, anchor.top - bounds.top - 6);
        const below = Math.max(0, bounds.bottom - anchor.bottom - 6);
        const space = Math.max(above, below);

        if (space < MIN_MENU_SPACE) {
            delete menu.dataset.placement;
            menu.style.removeProperty('--cg-autocomplete-space');
            return;
        }

        const placeTop = below < PREFERRED_SPACE && above > below;
        menu.dataset.placement = placeTop ? 'top' : 'bottom';
        menu.style.setProperty('--cg-autocomplete-space', `${Math.floor(placeTop ? above : below)}px`);
    }

    const observer = new ResizeObserver(update);
    observer.observe(field);
    if (modalContent) {
        observer.observe(modalContent);
        modalContent.addEventListener('scroll', update, { passive: true, signal });
    }
    window.addEventListener('resize', update, { passive: true, signal });
    window.addEventListener('scroll', update, { passive: true, capture: true, signal });
    return { update, dispose() { observer.disconnect(); } };
}
