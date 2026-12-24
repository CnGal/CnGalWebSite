export function mount(menu, { signal }) {
    const field = menu.closest('[data-cg-autocomplete]');
    const content = field?.closest('.cg-modal-content');
    if (!content) return { update() {}, dispose() {} };

    // 弹窗正文会裁切超出滚动区域的候选项，按输入框两侧的可见空间定位。
    function update() {
        const bounds = content.getBoundingClientRect();
        const anchor = field.getBoundingClientRect();
        const above = anchor.top - bounds.top;
        const below = bounds.bottom - anchor.bottom;
        menu.dataset.placement = above > below ? 'top' : 'bottom';
        menu.style.setProperty('--cg-autocomplete-space', `${Math.max(above, below)}px`);
    }

    const observer = new ResizeObserver(update);
    observer.observe(content);
    observer.observe(field);
    content.addEventListener('scroll', update, { signal });
    return { update, dispose() { observer.disconnect(); } };
}
