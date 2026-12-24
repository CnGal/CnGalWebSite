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
        style: { setProperty(name, value) { this[name] = value; } }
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

    lifetime.abort();
    controller.dispose();
    assert.equal(observed.size, 0);
    top = 110;
    content.dispatchEvent(new Event('scroll'));
    assert.equal(menu.dataset.placement, 'top');
});

test('a listbox outside a modal keeps its CSS placement', () => {
    const menu = { closest: () => ({ closest: () => null }), dataset: {} };
    const controller = mount(menu, { signal: new AbortController().signal });
    controller.update();
    assert.deepEqual(menu.dataset, {});
    controller.dispose();
});
