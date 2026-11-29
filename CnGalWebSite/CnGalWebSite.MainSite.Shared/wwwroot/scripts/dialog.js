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

export async function closeTopLayer(dialog, { instant = false } = {}) {
    if (!dialog?.open) return;
    if (!instant && !supportsTopLayerExit()) {
        dialog.setAttribute('data-closing', '');
        const animations = dialog.getAnimations({ subtree: true });
        if (animations.length > 0) {
            await Promise.race([
                Promise.allSettled(animations.map(a => a.finished)),
                new Promise(resolve => setTimeout(resolve, 600))
            ]);
        }
        if (!dialog.hasAttribute('data-closing')) return;
        dialog.removeAttribute('data-closing');
    } else {
        dialog.removeAttribute('data-closing');
    }
    if (dialog.open) dialog.close();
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
    let closingInternally = false;

    const reset = (restoreFocus = true) => {
        dialog.removeAttribute('data-closing');
        const target = opener;
        opener = null;
        if (restoreFocus && target?.isConnected) target.focus({ preventScroll: true });
    };

    const close = async (restoreFocus = true, { instant = false } = {}) => {
        closingInternally = true;
        try {
            if (dialog.open) {
                if (animateClose && !instant) await closeTopLayer(dialog);
                else {
                    dialog.removeAttribute('data-closing');
                    dialog.close();
                }
            }
            reset(restoreFocus);
        } finally {
            closingInternally = false;
        }
    };

    dialog.addEventListener('close', () => {
        if (!dialog.open) {
            const notifyExternal = !closingInternally && Boolean(requestClose);
            reset();
            if (notifyExternal) requestClose();
        }
    }, { signal: lifetime.signal });

    dialog.addEventListener('cancel', event => {
        if (event.cancelable) {
            event.preventDefault();
            if (requestClose) requestClose();
            else close();
        }
    }, { signal: lifetime.signal });

    if (!('closedBy' in HTMLDialogElement.prototype)) {
        let pressedOutside = false;
        dialog.addEventListener('pointerdown', event => {
            if (dialog.getAttribute('closedby') !== 'any') { pressedOutside = false; return; }
            pressedOutside = event.target === dialog && isPointOutside(event, dialog);
        }, { signal: lifetime.signal });
        dialog.addEventListener('pointerup', event => {
            if (!pressedOutside) return;
            pressedOutside = false;
            if (dialog.getAttribute('closedby') === 'any' && event.target === dialog && isPointOutside(event, dialog)) {
                if (requestClose) requestClose();
                else close();
            }
        }, { signal: lifetime.signal });
    }

    const dispose = () => {
        if (disposed) return;
        disposed = true;
        lifetime.abort();
        dialog.removeAttribute('data-closing');
        if (dialog.open) {
            closingInternally = true;
            try { dialog.close(); } finally { closingInternally = false; }
        }
        reset(false);
        signal?.removeEventListener('abort', dispose);
    };

    signal?.addEventListener('abort', dispose, { once: true });

    return {
        open(trigger = document.activeElement) {
            if (disposed || dialog.open || !dialog.isConnected) return;
            dialog.removeAttribute('data-closing');
            opener = trigger;
            try { dialog.showModal(); }
            catch (error) { reset(false); throw error; }
        },
        close,
        dispose,
        get isOpen() { return dialog.open; }
    };
}
