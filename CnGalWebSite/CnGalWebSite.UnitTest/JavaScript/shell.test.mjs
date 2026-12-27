import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createDialog, hasVisibleStatus, installStatusTopLayer } from '../../CnGalWebSite.MainSite.Shared/wwwroot/scripts/dialog.js';

class Dialog extends EventTarget {
    attributes = new Map();
    getAttribute(name) { return this.attributes.get(name); }
    hasAttribute(name) { return this.attributes.has(name); }
    removeAttribute(name) { this.attributes.delete(name); }
    getBoundingClientRect() { return { left: 10, top: 10, right: 100, bottom: 100 }; }
    backdropClick() {
        for (const type of ['pointerdown', 'pointerup']) {
            this.dispatchEvent(Object.assign(new Event(type), { detail: 1, clientX: 5, clientY: 5 }));
        }
    }
}

test('legacy dialogs respect changes to Escape and backdrop dismissal while open', t => {
    const original = globalThis.HTMLDialogElement;
    globalThis.HTMLDialogElement = Dialog;
    t.after(() => { globalThis.HTMLDialogElement = original; });
    const element = new Dialog();
    let requests = 0;
    const controller = createDialog(element, { requestClose: () => requests++ });
    const cancel = () => element.dispatchEvent(new Event('cancel', { cancelable: true }));
    element.attributes.set('closedby', 'none');
    assert.equal(cancel(), false);
    element.backdropClick();
    assert.equal(requests, 0);
    element.attributes.set('data-backdrop-only', 'true');
    cancel();
    element.backdropClick();
    assert.equal(requests, 1);
    element.removeAttribute('data-backdrop-only');
    element.attributes.set('closedby', 'closerequest');
    element.backdropClick();
    cancel();
    assert.equal(requests, 2);
    element.attributes.set('closedby', 'any');
    element.backdropClick();
    assert.equal(requests, 3);
    controller.dispose();
    cancel();
    assert.equal(requests, 3);
});

const css = readFileSync(new URL('../../CnGalWebSite.MainSite.Shared/wwwroot/styles/design-tokens.css', import.meta.url), 'utf8');
function tokens(selector) {
    const block = css.split(selector + ' {')[1].split('}')[0];
    return Object.fromEntries([...block.matchAll(/(--cg-[\w-]+):\s*([^;]+);/g)].map(([, key, value]) => [key, value]));
}
const light = tokens(':root');
const dark = tokens('[data-theme="dark"]');

test('the no-script dark theme stays in sync with explicit dark mode', () => {
    assert.deepEqual(tokens(':root:not([data-theme])'), dark);
});

function luminance(hex) {
    assert.match(hex, /^#[0-9a-f]{6}$/i);
    const [r, g, b] = hex.slice(1).match(/../g).map(pair => {
        const c = parseInt(pair, 16) / 255;
        return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
    });
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

test('text, control borders and filled button states retain contrast in both themes', () => {
    for (const palette of [light, { ...light, ...dark }]) {
        function check(fg, bg, minimum) {
            const a = luminance(palette['--cg-' + fg]);
            const b = luminance(palette['--cg-' + bg]);
            const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
            assert.ok(ratio >= minimum, fg + ' on ' + bg + ' has contrast ' + ratio);
        }
        for (const surface of ['color-bg', 'surface-container-low', 'surface-container']) {
            check('color-text-subtle', surface, 4.5);
            check('color-secondary', surface, 4.5);
            check('control-border', surface, 3);
        }
        for (const role of ['primary', 'error']) {
            for (const state of ['', '-hover', '-pressed']) {
                check('color-on-primary', 'color-' + role + '-solid' + state, 4.5);
            }
        }
    }
});

test('enhanced navigation never opens a reused status node as a layout popover', t => {
    const blazor = new EventTarget();
    let notify;
    let observed;
    let visibleCount = 0;
    let open = false;
    const status = {
        id: 'components-reconnect-modal',
        display: 'none',
        hasAttribute: name => name === 'popover',
        matches: () => open,
        showPopover: () => { open = true; },
        hidePopover: () => { open = false; }
    };
    const globals = {
        document: { getElementById: id => status.id === id ? status : null },
        getComputedStyle: element => element,
        MutationObserver: class {
            constructor(callback) { notify = () => callback([{ target: status }]); }
            observe(element) { observed = element; }
            disconnect() { observed = null; }
        }
    };
    for (const [key, value] of Object.entries(globals)) {
        const original = Object.getOwnPropertyDescriptor(globalThis, key);
        t.after(() => original ? Object.defineProperty(globalThis, key, original) : delete globalThis[key]);
        globalThis[key] = value;
    }
    installStatusTopLayer(blazor, () => visibleCount++);
    assert.equal(observed, status);
    status.id = '';
    status.display = 'flex';
    notify();
    assert.equal(open, false);
    assert.equal(visibleCount, 0);
    assert.equal(hasVisibleStatus(), false);
    blazor.dispatchEvent(new Event('enhancedload'));
    assert.equal(observed, null);

    status.id = 'blazor-error-ui';
    blazor.dispatchEvent(new Event('enhancedload'));
    assert.equal(open, true);
    assert.equal(visibleCount, 1);
    assert.equal(hasVisibleStatus(), true);
    status.display = 'none';
    notify();
    assert.equal(open, false);
});

test('preserveShellAttributes keeps client theme and shell state during enhanced navigation', async t => {
    const globals = {
        matchMedia: () => ({ matches: false, addEventListener() {} }),
        document: { cookie: '', documentElement: { dataset: {} } },
        location: { protocol: 'http:' }
    };
    for (const [key, value] of Object.entries(globals)) {
        const original = Object.getOwnPropertyDescriptor(globalThis, key);
        t.after(() => original ? Object.defineProperty(globalThis, key, original) : delete globalThis[key]);
        globalThis[key] = value;
    }
    const { preserveShellAttributes } = await import('../../CnGalWebSite.MainSite.Shared/wwwroot/scripts/site-shell.js');
    const blazor = new EventTarget();
    const attrs = new Map([
        ['lang', 'zh-CN'],
        ['data-theme', 'light'],
        ['data-theme-pref', 'light'],
        ['data-ai-mode', 'mask'],
        ['data-extra', 'temp']
    ]);
    const root = {
        removeAttribute: name => attrs.delete(name),
        removeAttributeNode: attr => { attrs.delete(attr.name); return attr; }
    };

    preserveShellAttributes(root, blazor);
    blazor.dispatchEvent(new Event('enhancednavigationstart'));
    root.removeAttribute('data-theme');
    root.removeAttributeNode({ name: 'data-theme-pref' });
    root.removeAttribute('data-ai-mode');
    root.removeAttribute('data-extra');
    assert.equal(attrs.get('data-theme'), 'light');
    assert.equal(attrs.get('data-theme-pref'), 'light');
    assert.equal(attrs.get('data-ai-mode'), 'mask');
    assert.equal(attrs.has('data-extra'), false);

    blazor.dispatchEvent(new Event('enhancedload'));
    root.removeAttribute('data-theme');
    assert.equal(attrs.has('data-theme'), false);
});
