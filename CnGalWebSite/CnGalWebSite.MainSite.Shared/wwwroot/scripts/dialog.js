let supportsDisplayTransition;

export function canTransitionDisplay() {
    if (supportsDisplayTransition !== undefined) return supportsDisplayTransition;
    if (!window.CSS?.supports?.('transition-behavior', 'allow-discrete') || !document.body) {
        return false;
    }
    const probe = document.createElement('div');
    probe.style.cssText = 'transition: display 1s allow-discrete !important; display: block;';
    document.body.appendChild(probe);
    getComputedStyle(probe).display;
    probe.style.display = 'none';
    supportsDisplayTransition = getComputedStyle(probe).display === 'block';
    probe.remove();
    return supportsDisplayTransition;
}

export function supportsTopLayerExit() {
    return Boolean(window.CSS?.supports?.('overlay', 'auto')) && canTransitionDisplay();
}

function waitForFallbackExit(dialog) {
    dialog.setAttribute('data-closing', '');
    const animations = dialog.getAnimations({ subtree: true });
    if (animations.length === 0) return;
    return Promise.race([
        Promise.allSettled(animations.map(animation => animation.finished)),
        new Promise(resolve => setTimeout(resolve, 600))
    ]);
}

function isPointOutside(event, dialog) {
    // Keyboard-synthesized click events have clientX/Y === 0 and detail === 0
    if (event.detail === 0 && event.clientX === 0 && event.clientY === 0) return false;
    const rect = dialog.getBoundingClientRect();
    return event.clientX < rect.left || event.clientX > rect.right
        || event.clientY < rect.top || event.clientY > rect.bottom;
}

export function createDialog(dialog, { signal, requestClose, animateClose = false } = {}) {
    const lifetime = new AbortController();
    let opener;
    let disposed = false;
    let sessionOpen = false;
    let pendingClose = null;
    let ignoredCloseEvents = 0;

    const reset = (restoreFocus = true) => {
        sessionOpen = false;
        pendingClose = null;
        dialog.removeAttribute('data-closing');
        const target = opener;
        opener = null;
        if (restoreFocus && target?.isConnected) target.focus({ preventScroll: true });
    };

    const close = async (restoreFocus = true, { instant = false } = {}) => {
        if (disposed || !dialog.open || (pendingClose && !instant)) return;

        const closeRequest = Symbol();
        pendingClose = closeRequest;
        if (animateClose && !instant && !supportsTopLayerExit()) {
            const exit = waitForFallbackExit(dialog);
            if (exit) await exit;
            if (pendingClose !== closeRequest || !dialog.open) return;
        }

        pendingClose = null;
        dialog.removeAttribute('data-closing');
        // The native close event is queued and may run after the dialog has reopened.
        sessionOpen = false;
        ignoredCloseEvents++;
        dialog.close();
        if (!dialog.open) reset(restoreFocus);
    };

    dialog.addEventListener('close', () => {
        if (ignoredCloseEvents > 0) {
            ignoredCloseEvents--;
            return;
        }
        if (!dialog.open) {
            reset();
            requestClose?.();
        }
    }, { signal: lifetime.signal });

    dialog.addEventListener('cancel', event => {
        if (event.cancelable) {
            event.preventDefault();
            if (dialog.getAttribute('closedby') === 'none') return;
            if (requestClose) requestClose();
            else close();
        }
    }, { signal: lifetime.signal });

    // Native closedby cannot express backdrop dismissal without Escape.
    const useBackdropFallback = () => dialog.hasAttribute('data-backdrop-only')
        || (!('closedBy' in HTMLDialogElement.prototype) && dialog.getAttribute('closedby') === 'any');
    let pressedOutside = false;
    dialog.addEventListener('pointerdown', event => {
        if (!useBackdropFallback()) { pressedOutside = false; return; }
        pressedOutside = event.target === dialog && isPointOutside(event, dialog);
    }, { signal: lifetime.signal });
    dialog.addEventListener('pointerup', event => {
        if (!pressedOutside) return;
        pressedOutside = false;
        if (useBackdropFallback() && event.target === dialog && isPointOutside(event, dialog)) {
            if (requestClose) requestClose();
            else close();
        }
    }, { signal: lifetime.signal });

    const dispose = () => {
        if (disposed) return;
        disposed = true;
        lifetime.abort();
        dialog.removeAttribute('data-closing');
        if (dialog.open) dialog.close();
        reset(false);
        signal?.removeEventListener('abort', dispose);
    };

    signal?.addEventListener('abort', dispose, { once: true });

    return {
        open(trigger = document.activeElement) {
            if (disposed || !dialog.isConnected) return;
            pendingClose = null;
            dialog.removeAttribute('data-closing');
            if (dialog.open) return;
            // A native close may have committed without delivering its event yet.
            if (sessionOpen) ignoredCloseEvents++;
            sessionOpen = true;
            opener = trigger;
            try { dialog.showModal(); }
            catch (error) { reset(false); throw error; }
        },
        close,
        dispose,
        get isOpen() { return dialog.open; }
    };
}

const statusIds = ['blazor-error-ui', 'components-reconnect-modal'];
const isStatusVisible = element => element && getComputedStyle(element).display !== 'none';

export function hasVisibleStatus() {
    return statusIds.some(id => isStatusVisible(document.getElementById(id)));
}

export function installStatusTopLayer(blazor, onStatusVisible) {
    const syncElement = element => {
        // Enhanced navigation can reuse an observed div for the next page's layout.
        if (!statusIds.includes(element.id) || document.getElementById(element.id) !== element) return;
        const visible = isStatusVisible(element);
        if (visible) onStatusVisible();
        if (typeof element.showPopover !== 'function' || !element.hasAttribute('popover')) return;
        try {
            if (visible === element.matches(':popover-open')) return;
            if (visible) element.showPopover();
            else element.hidePopover();
        } catch (error) {
            console.warn(`[status-ui] ${element.id} top layer`, error);
        }
    };
    const observer = new MutationObserver(records => {
        const targets = new Set(records.map(record => record.target));
        targets.forEach(syncElement);
    });
    const bind = () => {
        observer.disconnect();
        for (const id of statusIds) {
            const element = document.getElementById(id);
            if (!element) continue;
            observer.observe(element, { attributes: true, attributeFilter: ['class', 'style'] });
            syncElement(element);
        }
    };
    blazor.addEventListener('enhancedload', bind);
    bind();
}
