const MIN_MENU_SPACE = 96;
const PREFERRED_SPACE = 220;
const VIEWPORT_MARGIN = 12;

export function mount(menu, { signal }) {
    const field = menu.closest('[data-cg-autocomplete]');
    if (!field) return { update() {}, dispose() {} };

    const modalContent = field.closest('.cg-modal-content');
    const win = typeof window !== 'undefined' ? window : null;

    // 弹窗外在非浏览器或精简 DOM 环境中保持纯 CSS 默认定位。
    if (!modalContent && (!win || typeof ResizeObserver !== 'function' || typeof field.getBoundingClientRect !== 'function' || !menu.style)) {
        return { update() {}, dispose() {} };
    }

    function update() {
        const bounds = modalContent
            ? modalContent.getBoundingClientRect()
            : { top: VIEWPORT_MARGIN, bottom: (win?.innerHeight ?? 0) - VIEWPORT_MARGIN };
        const anchor = field.getBoundingClientRect();
        const above = Math.max(0, anchor.top - bounds.top);
        const below = Math.max(0, bounds.bottom - anchor.bottom);
        const space = Math.max(above, below);

        if (space < MIN_MENU_SPACE) {
            delete menu.dataset.placement;
            menu.style.removeProperty('--cg-autocomplete-space');
            return;
        }

        const placeTop = modalContent
            ? above > below
            : (below < PREFERRED_SPACE && above > below);
        menu.dataset.placement = placeTop ? 'top' : 'bottom';
        menu.style.setProperty('--cg-autocomplete-space', `${Math.floor(placeTop ? above : below)}px`);
    }

    const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(update) : null;
    observer?.observe(field);
    if (modalContent) {
        observer?.observe(modalContent);
        modalContent.addEventListener('scroll', update, { passive: true, signal });
    }
    win?.addEventListener('resize', update, { passive: true, signal });
    win?.addEventListener('scroll', update, { passive: true, capture: true, signal });
    return { update, dispose() { observer?.disconnect(); } };
}
