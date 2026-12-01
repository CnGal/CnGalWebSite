import { createDialog } from '/_content/CnGalWebSite.MainSite.Shared/scripts/dialog.js';
import { own } from '/_content/CnGalWebSite.MainSite.Shared/scripts/component-lifecycle.js';

export function create(root, callback) {
    let requesting = false, disposed = false;
    let closing;
    const lifetime = new AbortController();
    const element = root.querySelector('dialog');
    const dialog = createDialog(element, {
        signal: lifetime.signal,
        animateClose: true,
        requestClose: async () => {
            if (requesting || disposed) return;
            requesting = true;
            try { await callback.invokeMethodAsync('RequestClose'); }
            catch (error) { console.error('[CgModal] close request', error); }
            finally { requesting = false; }
        }
    });

    async function close() {
        await dialog.close();
        if (dialog.isOpen || disposed) return;

        // A native close can leave the panel visible while its CSS exit transitions run.
        const transitions = element.getAnimations().filter(animation =>
            ['opacity', 'display', 'overlay'].includes(animation.transitionProperty));
        await Promise.allSettled(transitions.map(transition => transition.finished));
    }

    return own(root, {
        async setOpen(open) {
            if (disposed) return false;
            if (open) {
                closing = null;
                dialog.open();
                return false;
            }

            const request = closing ??= close();
            await request;
            return !disposed && closing === request && !dialog.isOpen;
        },
        dispose() {
            if (disposed) return;
            disposed = true;
            lifetime.abort();
            dialog.dispose();
        }
    });
}
