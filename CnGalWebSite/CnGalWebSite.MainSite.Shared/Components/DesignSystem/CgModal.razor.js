import { createDialog } from '/_content/CnGalWebSite.MainSite.Shared/scripts/dialog.js';
import { own } from '/_content/CnGalWebSite.MainSite.Shared/scripts/component-lifecycle.js';

export function create(root, callback) {
    let requesting = false, version = 0, disposed = false;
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
    return own(root, {
        async setOpen(open) {
            const current = ++version;
            if (disposed) return;
            if (open) { dialog.open(); return; }
            if (!dialog.isOpen) return;
            await dialog.close();
            if (current !== version || disposed) return;
        },
        dispose() {
            if (disposed) return;
            disposed = true;
            version++;
            lifetime.abort();
            dialog.dispose();
        }
    });
}
