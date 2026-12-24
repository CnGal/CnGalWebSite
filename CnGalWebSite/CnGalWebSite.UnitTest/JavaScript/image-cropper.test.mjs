import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';

const source = await readFile(new URL('../../CnGalWebSite.Components/Images/ImageCropperDialog.razor.js', import.meta.url), 'utf8');

function createElement(selectorMatches = {}) {
    const listeners = new Map();
    const styleProps = new Map();
    const style = new Proxy({
        setProperty(name, value) { styleProps.set(name, value); }
    }, {
        set(target, prop, value) {
            styleProps.set(prop, value);
            target[prop] = value;
            return true;
        },
        get(target, prop) {
            if (prop in target) return target[prop];
            return styleProps.get(prop);
        }
    });

    return {
        isConnected: true,
        style,
        styleProps,
        dataset: selectorMatches.dataset || {},
        addEventListener(type, fn, opts) {
            if (!listeners.has(type)) listeners.set(type, []);
            listeners.get(type).push(fn);
            opts?.signal?.addEventListener('abort', () => {
                const list = listeners.get(type) || [];
                const idx = list.indexOf(fn);
                if (idx >= 0) list.splice(idx, 1);
            });
        },
        dispatch(type, event) {
            for (const fn of [...(listeners.get(type) || [])]) {
                fn(event);
            }
        },
        closest(sel) {
            return selectorMatches[sel] || null;
        },
        setPointerCapture() {},
        listenerCount(type) {
            return (listeners.get(type) || []).length;
        }
    };
}

async function mountCropper({ cw = 800, ch = 500, nw = 1000, nh = 500, options = {} } = {}) {
    const notifications = [];
    const bgImg = createElement();
    bgImg.naturalWidth = nw;
    bgImg.naturalHeight = nh;
    const fgImg = createElement();
    const boxEl = createElement({ '.cngal-cropper-box': true });

    const root = createElement();
    root.clientWidth = cw;
    root.clientHeight = ch;
    root.querySelector = (sel) => {
        if (sel === '.cngal-cropper-img-bg') return bgImg;
        if (sel === '.cngal-cropper-img-fg') return fgImg;
        if (sel === '.cngal-cropper-box') return boxEl;
        return null;
    };

    const context = vm.createContext({
        AbortController,
        Map,
        Math,
        URL,
        Blob,
        console,
        ResizeObserver: class {
            observe() {}
            disconnect() {}
        }
    });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(() => { throw new Error('ImageCropperDialog.razor.js must have no external imports'); });
    await module.evaluate();

    const dotNetHelper = {
        invokeMethodAsync: async (...args) => { notifications.push(args); }
    };
    const controller = module.namespace.createCropper(root, options, dotNetHelper);
    return { controller, root, bgImg, fgImg, boxEl, notifications };
}

test('initializes centered box matching locked aspect ratio and signals readiness', async () => {
    const ratio = 460 / 215;
    const { controller, notifications } = await mountCropper({
        cw: 800, ch: 500, nw: 1000, nh: 500,
        options: { aspectRatio: ratio, requireAspectRatio: true, initCropWidth: 200, initCropHeight: 200, ratio: 1 }
    });

    assert.deepEqual(notifications, [['OnCropperReady']]);
    const rect = controller.getCropRect();
    // Image fills 800x400; box is centered at (0.5, 0.5)
    assert.ok(Math.abs((rect.x + rect.width / 2) - 0.5) < 1e-6);
    assert.ok(Math.abs((rect.y + rect.height / 2) - 0.5) < 1e-6);
    const actualAspect = (rect.width * 1000) / (rect.height * 500);
    assert.ok(Math.abs(actualAspect - ratio) < 1e-6);
    controller.dispose();
});

test('moving crop box clamps inside visible image bounds', async () => {
    const { controller, root, boxEl } = await mountCropper({
        cw: 800, ch: 500, nw: 1000, nh: 500,
        options: { aspectRatio: 1, requireAspectRatio: true, initCropWidth: 200, initCropHeight: 200, ratio: 1 }
    });

    root.dispatch('pointerdown', { pointerId: 1, button: 0, clientX: 400, clientY: 250, target: boxEl, preventDefault() {} });
    root.dispatch('pointermove', { pointerId: 1, clientX: 2000, clientY: 2000 });
    root.dispatch('pointerup', { pointerId: 1 });

    const rect = controller.getCropRect();
    assert.ok(Math.abs((rect.x + rect.width) - 1) < 1e-6);
    assert.ok(Math.abs((rect.y + rect.height) - 1) < 1e-6);
    controller.dispose();
});

test('resizing handles respects locked aspect ratio and free aspect mode', async () => {
    const ratio = 4 / 1.2;
    const locked = await mountCropper({
        cw: 800, ch: 500, nw: 1000, nh: 500,
        options: { aspectRatio: ratio, requireAspectRatio: true, initCropWidth: 200, initCropHeight: 200, ratio: 1 }
    });
    const handleRd = createElement({ '[data-handle]': { dataset: { handle: 'right-down' } } });
    locked.root.dispatch('pointerdown', { pointerId: 1, button: 0, clientX: 500, clientY: 280, target: handleRd, preventDefault() {} });
    locked.root.dispatch('pointermove', { pointerId: 1, clientX: 650, clientY: 310 });
    locked.root.dispatch('pointerup', { pointerId: 1 });

    const lockedRect = locked.controller.getCropRect();
    const lockedAspect = (lockedRect.width * 1000) / (lockedRect.height * 500);
    assert.ok(Math.abs(lockedAspect - ratio) < 1e-6);
    locked.controller.dispose();

    const free = await mountCropper({
        cw: 800, ch: 500, nw: 1000, nh: 500,
        options: { aspectRatio: null, requireAspectRatio: false, initCropWidth: 200, initCropHeight: 200, ratio: 1 }
    });
    const handleRight = createElement({ '[data-handle]': { dataset: { handle: 'right' } } });
    const before = free.controller.getCropRect();
    free.root.dispatch('pointerdown', { pointerId: 2, button: 0, clientX: 500, clientY: 250, target: handleRight, preventDefault() {} });
    free.root.dispatch('pointermove', { pointerId: 2, clientX: 600, clientY: 250 });
    free.root.dispatch('pointerup', { pointerId: 2 });
    const after = free.controller.getCropRect();
    assert.ok(after.width > before.width);
    assert.ok(Math.abs(after.height - before.height) < 1e-6);
    free.controller.dispose();
});

test('setRatio zooms image around crop box and reset restores default layout', async () => {
    const { controller } = await mountCropper({
        cw: 800, ch: 500, nw: 1000, nh: 500,
        options: { aspectRatio: 1, requireAspectRatio: true, initCropWidth: 200, initCropHeight: 200, ratio: 1 }
    });

    const at1 = controller.getCropRect();
    controller.setRatio(2);
    const at2 = controller.getCropRect();
    assert.ok(Math.abs(at2.width - at1.width / 2) < 1e-6);
    assert.ok(Math.abs(at2.height - at1.height / 2) < 1e-6);
    assert.ok(Math.abs((at2.x + at2.width / 2) - 0.5) < 1e-6);

    controller.reset();
    const resetRect = controller.getCropRect();
    assert.ok(Math.abs(resetRect.width - at1.width) < 1e-6);
    controller.dispose();
});

test('dragging image shifts normalized crop region and keyboard nudging moves box', async () => {
    const { controller, root, boxEl } = await mountCropper({
        cw: 800, ch: 500, nw: 1000, nh: 500,
        options: { aspectRatio: 1, requireAspectRatio: true, initCropWidth: 200, initCropHeight: 200, ratio: 2 }
    });

    const before = controller.getCropRect();
    // Drag background image to the right (+160px) -> crop window covers pixels further left on the image
    root.dispatch('pointerdown', { pointerId: 3, button: 0, clientX: 100, clientY: 100, target: root, preventDefault() {} });
    root.dispatch('pointermove', { pointerId: 3, clientX: 260, clientY: 100 });
    root.dispatch('pointerup', { pointerId: 3 });

    const afterDrag = controller.getCropRect();
    assert.ok(afterDrag.x < before.x);

    boxEl.dispatch('keydown', { key: 'ArrowRight', shiftKey: false, preventDefault() {} });
    const afterKey = controller.getCropRect();
    assert.ok(afterKey.x > afterDrag.x);

    controller.dispose();
    assert.equal(root.listenerCount('pointerdown'), 0);
    assert.equal(boxEl.listenerCount('keydown'), 0);
});
