const MIN_MENU_SPACE = 88;

export function mount(menu, { signal }) {
    const field = menu.closest('[data-cg-autocomplete]');
    const content = field?.closest('.cg-modal-content');
    if (!content) return { update() {}, dispose() {} };

    // 弹窗正文会裁切超出滚动区域的候选项，按输入框两侧的可见空间定位。
    function update() {
        const bounds = content.getBoundingClientRect();
        const anchor = field.getBoundingClientRect();
        const above = Math.max(0, anchor.top - bounds.top);
        const below = Math.max(0, bounds.bottom - anchor.bottom);
        const space = Math.max(above, below);
        if (space < MIN_MENU_SPACE) {
            // 两侧可见空间都不足以展示候选项时，退回默认向下展开，允许在弹窗内滚动查看。
            delete menu.dataset.placement;
            menu.style.removeProperty('--cg-autocomplete-space');
            return;
        }
        menu.dataset.placement = above > below ? 'top' : 'bottom';
        menu.style.setProperty('--cg-autocomplete-space', `${space}px`);
    }

    const observer = new ResizeObserver(update);
    observer.observe(content);
    observer.observe(field);
    content.addEventListener('scroll', update, { passive: true, signal });
    return { update, dispose() { observer.disconnect(); } };
}
