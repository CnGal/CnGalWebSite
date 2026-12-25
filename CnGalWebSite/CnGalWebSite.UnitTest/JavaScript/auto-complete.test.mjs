import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mount } from '../../CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgAutoComplete.razor.js';

test('a modal listbox fits the larger visible space after scrolling and resizing', t => {
    let resize;
    const observed = new Set();
    const originalObserver = globalThis.ResizeObserver;
    t.after(() => { globalThis.ResizeObserver = originalObserver; });
    globalThis.ResizeObserver = class {
        constructor(callback) { resize = callback; }
        observe(element) { observed.add(element); }
        disconnect() { observed.clear(); }
    };

    const content = new EventTarget();
    let bottom = 400;
    content.getBoundingClientRect = () => ({ top: 100, bottom });
    let top = 340;
    const field = {
        closest: selector => selector === '.cg-modal-content' ? content : null,
        getBoundingClientRect: () => ({ top, bottom: top + 40 })
    };
    const menu = {
        closest: selector => selector === '[data-cg-autocomplete]' ? field : null,
        dataset: {},
        style: {
            setProperty(name, value) { this[name] = value; },
            removeProperty(name) { delete this[name]; }
        }
    };
    const lifetime = new AbortController();
    const controller = mount(menu, { signal: lifetime.signal });
    controller.update();
    assert.equal(menu.dataset.placement, 'top');
    assert.equal(menu.style['--cg-autocomplete-space'], '240px');
    assert.ok(observed.has(content));

    top = 200;
    content.dispatchEvent(new Event('scroll'));
    assert.equal(menu.dataset.placement, 'bottom');
    assert.equal(menu.style['--cg-autocomplete-space'], '160px');

    bottom = 270;
    resize();
    assert.equal(menu.dataset.placement, 'top');
    assert.equal(menu.style['--cg-autocomplete-space'], '100px');

    // 极矮弹窗中两侧可见空间都不足，应回退为默认向下展开而不压扁菜单。
    top = 124;
    bottom = 188;
    resize();
    assert.equal(menu.dataset.placement, undefined);
    assert.equal(menu.style['--cg-autocomplete-space'], undefined);

    // 恢复足够空间后重新按较大可见空间定位。
    top = 260;
    bottom = 320;
    resize();
    assert.equal(menu.dataset.placement, 'top');
    assert.equal(menu.style['--cg-autocomplete-space'], '160px');

    lifetime.abort();
    controller.dispose();
    assert.equal(observed.size, 0);
    top = 110;
    content.dispatchEvent(new Event('scroll'));
    assert.equal(menu.dataset.placement, 'top');
});

test('a modal scroll listener registers as passive', t => {
    const originalObserver = globalThis.ResizeObserver;
    t.after(() => { globalThis.ResizeObserver = originalObserver; });
    globalThis.ResizeObserver = class {
        observe() {}
        disconnect() {}
    };

    let listenerOptions;
    const content = {
        getBoundingClientRect: () => ({ top: 0, bottom: 400 }),
        addEventListener(type, _listener, options) { if (type === 'scroll') listenerOptions = options; }
    };
    const field = {
        closest: selector => selector === '.cg-modal-content' ? content : null,
        getBoundingClientRect: () => ({ top: 300, bottom: 340 })
    };
    const menu = {
        closest: selector => selector === '[data-cg-autocomplete]' ? field : null,
        dataset: {},
        style: { setProperty() {}, removeProperty() {} }
    };
    const controller = mount(menu, { signal: new AbortController().signal });
    assert.equal(listenerOptions?.passive, true);
    controller.dispose();
});

test('a listbox outside a modal keeps its CSS placement', () => {
    const menu = { closest: () => ({ closest: () => null }), dataset: {} };
    const controller = mount(menu, { signal: new AbortController().signal });
    controller.update();
    assert.deepEqual(menu.dataset, {});
    controller.dispose();
});

test('a listbox outside a modal flips upward near viewport bottom when browser APIs exist', t => {
    const prevWindow = globalThis.window;
    const prevObserver = globalThis.ResizeObserver;
    t.after(() => {
        globalThis.window = prevWindow;
        globalThis.ResizeObserver = prevObserver;
    });

    const win = new EventTarget();
    win.innerHeight = 600;
    globalThis.window = win;
    globalThis.ResizeObserver = class {
        observe() {}
        disconnect() {}
    };

    const field = {
        closest: () => null,
        getBoundingClientRect: () => ({ top: 480, bottom: 520 })
    };
    const menu = {
        closest: selector => selector === '[data-cg-autocomplete]' ? field : null,
        dataset: {},
        style: {
            setProperty(name, value) { this[name] = value; },
            removeProperty(name) { delete this[name]; }
        }
    };

    const lifetime = new AbortController();
    const controller = mount(menu, { signal: lifetime.signal });
    controller.update();
    assert.equal(menu.dataset.placement, 'top');
    assert.equal(menu.style['--cg-autocomplete-space'], '468px');
    lifetime.abort();
    controller.dispose();
});
