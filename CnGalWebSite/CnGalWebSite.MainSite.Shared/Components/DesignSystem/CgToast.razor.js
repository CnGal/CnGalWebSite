import { own } from '/_content/CnGalWebSite.MainSite.Shared/scripts/component-lifecycle.js';

export function create(root) {
    const items = new Map();
    let disposed = false;
    let layerOpen = false;
    const closeLayer = () => {
        root.removeAttribute('data-toast-open');
        if (!layerOpen) return;
        layerOpen = false;
        try {
            if (typeof root.hidePopover === 'function' && root.matches(':popover-open')) {
                root.hidePopover();
            }
        } catch { }
    };
    const clearItemTimer = state => {
        if (!state || state.timer == null) return;
        clearTimeout(state.timer);
        state.timer = null;
    };
    const remove = element => {
        const state = items.get(element);
        clearItemTimer(state);
        items.delete(element);
        element.remove();
        if (!items.size) closeLayer();
    };
    const dismiss = element => {
        const state = items.get(element);
        if (!state || element.classList.contains('cg-toast--exit')) return;
        clearItemTimer(state);
        element.classList.add('cg-toast--exit');
        const animations = element.getAnimations();
        if (!animations.length) {
            remove(element);
            return;
        }
        Promise.allSettled(animations.map(animation => animation.finished)).then(() => remove(element));
    };
    const schedule = (element, state) => {
        if (disposed || !items.has(element) || state.paused || state.remaining <= 0) return;
        clearItemTimer(state);
        state.startedAt = performance.now();
        state.timer = setTimeout(() => dismiss(element), state.remaining);
    };
    const pause = element => {
        const state = items.get(element);
        if (!state || state.paused) return;
        state.paused = true;
        if (state.startedAt != null) {
            state.remaining = Math.max(400, state.remaining - (performance.now() - state.startedAt));
        }
        clearItemTimer(state);
    };
    const resume = element => {
        const state = items.get(element);
        if (!state || !state.paused) return;
        state.paused = false;
        schedule(element, state);
    };
    const promoteLayer = () => {
        if (!root.isConnected) return;
        root.setAttribute('data-toast-open', '');
        if (typeof root.showPopover !== 'function') return;
        try {
            const alreadyOpen = root.matches(':popover-open');
            const hasOpenDialog = Boolean(document.querySelector('dialog[open]'));
            if (alreadyOpen && !hasOpenDialog) {
                layerOpen = true;
                return;
            }
            if (alreadyOpen) {
                root.hidePopover();
            }
            root.showPopover();
            layerOpen = true;
        } catch (error) {
            console.error('CgToast: unable to open top layer', error);
        }
    };

    const createFallback = variant => {
        const element = document.createElement('div');
        element.className = `cg-toast cg-toast--${variant}`;
        element.setAttribute('role', variant === 'error' ? 'alert' : 'status');
        const content = document.createElement('div');
        content.className = 'cg-toast__content';
        const title = document.createElement('div');
        title.className = 'cg-toast__title';
        const detail = document.createElement('div');
        detail.className = 'cg-toast__detail';
        content.append(title, detail);
        element.append(content);
        return element;
    };

    const createElement = variant => {
        const template = root.querySelector(`[data-toast-template][data-variant="${variant}"]`);
        const prototype = template?.firstElementChild;
        if (!prototype) {
            console.error(`CgToast: missing toast template for variant "${variant}"`);
            return createFallback(variant);
        }
        const element = prototype.cloneNode(true);
        element.removeAttribute('hidden');
        return element;
    };

    const onClick = event => {
        const btn = event.target.closest?.('[data-toast-dismiss]');
        const toast = btn?.closest?.('.cg-toast');
        if (toast) dismiss(toast);
    };
    const onPointerEnter = event => {
        const toast = event.target.closest?.('.cg-toast');
        if (toast) pause(toast);
    };
    const onPointerLeave = event => {
        const toast = event.target.closest?.('.cg-toast');
        if (toast && !toast.contains(event.relatedTarget)) resume(toast);
    };
    const onFocusIn = event => {
        const toast = event.target.closest?.('.cg-toast');
        if (toast) pause(toast);
    };
    const onFocusOut = event => {
        const toast = event.target.closest?.('.cg-toast');
        if (toast && !toast.contains(event.relatedTarget)) resume(toast);
    };
    root.addEventListener('click', onClick);
    root.addEventListener('pointerover', onPointerEnter);
    root.addEventListener('pointerout', onPointerLeave);
    root.addEventListener('focusin', onFocusIn);
    root.addEventListener('focusout', onFocusOut);

    return own(root, {
        show(title, detail, variant, duration) {
            if (disposed) return;
            variant = ['info', 'success', 'warning', 'error'].includes(variant) ? variant : 'info';
            const element = createElement(variant);
            element.querySelector('.cg-toast__title').textContent = title;
            const details = element.querySelector('.cg-toast__detail');
            details.textContent = detail ?? '';
            details.hidden = !detail;
            root.append(element);
            promoteLayer();
            const baseDuration = Number.isFinite(duration) && duration >= 0 ? duration : 3000;
            // 错误与警告给用户多 1.5s 阅读缓冲
            const timeout = (variant === 'error' || variant === 'warning') ? Math.max(baseDuration, 4500) : baseDuration;
            const state = { timer: null, startedAt: null, remaining: timeout, paused: false };
            items.set(element, state);
            schedule(element, state);
            while (items.size > 5) remove(items.keys().next().value);
        },
        dispose() {
            if (disposed) return;
            disposed = true;
            root.removeEventListener('click', onClick);
            root.removeEventListener('pointerover', onPointerEnter);
            root.removeEventListener('pointerout', onPointerLeave);
            root.removeEventListener('focusin', onFocusIn);
            root.removeEventListener('focusout', onFocusOut);
            [...items.keys()].forEach(remove);
            closeLayer();
        }
    });
}
