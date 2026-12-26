const PREFERRED_MENU_HEIGHT = 240;
const MIN_MENU_HEIGHT = 120;
const MAX_MENU_HEIGHT = 280;
const VIEWPORT_MARGIN = 12;

export function mount(host, { signal }) {
    const field = host.closest('.cg-select');
    const menu = host.querySelector('.cg-select__menu');
    if (!field || !menu) return { update() {}, dispose() {} };

    const modalContent = field.closest('.cg-modal-content');
    const forceDropUp = host.dataset.cgDropup === 'true';
    const win = typeof window !== 'undefined' ? window : null;

    function update() {
        if (!modalContent && !win) return;
        const anchor = field.getBoundingClientRect();
        const bounds = modalContent
            ? modalContent.getBoundingClientRect()
            : { top: VIEWPORT_MARGIN, bottom: win.innerHeight - VIEWPORT_MARGIN };

        const above = Math.max(0, anchor.top - bounds.top - 6);
        const below = Math.max(0, bounds.bottom - anchor.bottom - 6);

        const placeTop = forceDropUp || (below < PREFERRED_MENU_HEIGHT && above > below);
        const available = placeTop ? above : below;

        menu.dataset.placement = placeTop ? 'top' : 'bottom';
        if (available >= MIN_MENU_HEIGHT) {
            menu.style.setProperty('--cg-select-max-height', `${Math.min(MAX_MENU_HEIGHT, Math.floor(available))}px`);
        } else {
            menu.style.removeProperty('--cg-select-max-height');
        }
    }

    const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(update) : null;
    observer?.observe(field);
    if (modalContent) {
        observer?.observe(modalContent);
        modalContent.addEventListener('scroll', update, { passive: true, signal });
    }
    win?.addEventListener('resize', update, { passive: true, signal });
    win?.addEventListener('scroll', update, { passive: true, capture: true, signal });

    return {
        update,
        dispose() {
            observer?.disconnect();
        }
    };
}
