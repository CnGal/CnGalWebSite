const VIEWPORT_MARGIN = 12;

export function mount(host, { signal }) {
    const field = host.closest('.cg-date-input');
    const panel = host.querySelector('.cg-date-input__panel');
    if (!field || !panel) return { update() {}, dispose() {} };

    const modalContent = field.closest('.cg-modal-content');

    function update() {
        const anchor = field.getBoundingClientRect();
        const panelRect = panel.getBoundingClientRect();
        const panelWidth = panelRect.width || 304;
        const panelHeight = panelRect.height || 340;

        const bounds = modalContent
            ? modalContent.getBoundingClientRect()
            : {
                top: VIEWPORT_MARGIN,
                bottom: window.innerHeight - VIEWPORT_MARGIN,
                left: VIEWPORT_MARGIN,
                right: window.innerWidth - VIEWPORT_MARGIN
            };

        const spaceBelow = bounds.bottom - anchor.bottom - 6;
        const spaceAbove = anchor.top - bounds.top - 6;
        panel.dataset.placementY = spaceBelow < panelHeight && spaceAbove > spaceBelow ? 'top' : 'bottom';

        const overflowsRight = anchor.left + panelWidth > bounds.right;
        const fitsEndAligned = anchor.right - panelWidth >= bounds.left;
        panel.dataset.placementX = overflowsRight && fitsEndAligned ? 'end' : 'start';
    }

    const observer = new ResizeObserver(update);
    observer.observe(field);
    observer.observe(panel);
    if (modalContent) {
        observer.observe(modalContent);
        modalContent.addEventListener('scroll', update, { passive: true, signal });
    }
    window.addEventListener('resize', update, { passive: true, signal });
    window.addEventListener('scroll', update, { passive: true, capture: true, signal });

    return {
        update,
        dispose() {
            observer.disconnect();
        }
    };
}
