import { own } from '/_content/CnGalWebSite.MainSite.Shared/scripts/component-lifecycle.js';

function normalizePastedImage(file, index) {
    if (file.name && file.name.trim().length > 0) return file;
    const ext = (file.type.split('/')[1] || 'png').replace(/[^a-z0-9]/gi, '').toLowerCase() || 'png';
    return new File([file], `pasted-image-${index + 1}.${ext}`, { type: file.type || 'image/png' });
}

function extractClipboardImages(clipboardData) {
    if (!clipboardData) return [];
    const files = [];
    if (clipboardData.items?.length) {
        for (const item of clipboardData.items) {
            if (item.kind === 'file' && item.type.startsWith('image/')) {
                const file = item.getAsFile();
                if (file) files.push(file);
            }
        }
    }
    if (files.length === 0 && clipboardData.files?.length) {
        for (const file of clipboardData.files) {
            if (file.type.startsWith('image/')) files.push(file);
        }
    }
    return files.map(normalizePastedImage);
}

export function attach(root) {
    const lifetime = new AbortController();
    let disposed = false;

    root.addEventListener('paste', event => {
        if (disposed || !(event.target instanceof HTMLTextAreaElement)) return;
        if (!event.target.matches('.cg-textarea') || event.target.disabled) return;

        const images = extractClipboardImages(event.clipboardData);
        if (images.length === 0 || typeof DataTransfer !== 'function') return;

        const input = root.querySelector('input[type="file"]');
        if (!input || input.disabled) return;

        event.preventDefault();
        const transfer = new DataTransfer();
        for (const file of images) transfer.items.add(file);
        input.files = transfer.files;
        input.dispatchEvent(new Event('change', { bubbles: true }));
    }, { signal: lifetime.signal });

    return own(root, {
        dispose() {
            if (disposed) return;
            disposed = true;
            lifetime.abort();
        }
    });
}

export function focusTextarea(root) {
    const textarea = root?.querySelector('textarea.cg-textarea');
    if (!textarea || textarea.disabled) return;
    textarea.focus();
}
