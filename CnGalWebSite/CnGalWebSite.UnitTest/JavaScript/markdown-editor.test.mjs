import { test } from 'node:test';
import assert from 'node:assert/strict';
import { registerHooks } from 'node:module';

// Resolve Blazor static assets to the same scripts used by the browser.
const prefix = '/_content/CnGalWebSite.MainSite.Shared/';
const wwwroot = new URL('../../CnGalWebSite.MainSite.Shared/wwwroot/', import.meta.url);
const hooks = registerHooks({
    resolve(specifier, context, nextResolve) {
        if (specifier.startsWith(prefix)) specifier = new URL(specifier.slice(prefix.length), wwwroot).href;
        return nextResolve(specifier, context);
    }
});
const { create } = await import('../../CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgMarkdownEditor.razor.js');
hooks.deregister();

globalThis.window = globalThis;
globalThis.document = {
    createElement: () => ({ setAttribute() {} }),
    head: { append(element) { element.isConnected = true; element.onload(); } }
};

// Vditor normalizes source on load. Keep one editor per container.
const canonical = value => value ? value.replace(/\r\n/g, '\n').replace(/\n*$/, '\n\n') : '';
globalThis.Vditor = class {
    constructor(container, options) {
        container.editor = this;
        this.options = options;
        this.value = canonical(options.value);
        options.input(this.value); // Initialization must not publish rewritten content.
    }
    getValue() { return this.value; }
    setValue(value) { this.value = canonical(value); this.options.input(this.value); }
    edit(value) { this.value = value; this.options.input(value); }
    disabled() {}
    enable() {}
    setTheme(theme, contentTheme, codeTheme) {
        this.themeCalls = [...(this.themeCalls ?? []), [theme, contentTheme, codeTheme]];
    }
    destroy() {}
};

async function mount(initial) {
    const notifications = [];
    const root = { isConnected: true };
    const container = { isConnected: true, closest: () => root, addEventListener() {}, removeEventListener() {} };
    const controller = await create({ invokeMethodAsync: async (...args) => notifications.push(args) }, container, initial, '', '', false);
    const { editor } = container;
    return { controller, notifications, ready: () => editor.options.after(), editor };
}

test('loading and flushing the default homepage does not append Vditor newlines', async () => {
    const initial = '### 哇，这里什么都没有呢';
    const fixture = await mount(initial);
    fixture.ready();
    assert.equal(fixture.notifications.length, 0);
    assert.equal(fixture.editor.getValue(), initial + '\n\n');
    assert.equal(await fixture.controller.flush(), initial);
    assert.equal(fixture.notifications.at(-1)[1], initial);
    fixture.controller.dispose();
});

test('real edits and clearing flush immediately; undo restores the exact source', async () => {
    const fixture = await mount('one\r\ntwo');
    fixture.ready();
    fixture.editor.edit('changed\n\n');
    assert.equal(await fixture.controller.flush(), 'changed\n\n');
    fixture.editor.edit('');
    assert.equal(await fixture.controller.flush(), '');
    fixture.editor.edit('one\ntwo\n\n');
    assert.equal(await fixture.controller.flush(), 'one\r\ntwo');
    fixture.controller.dispose();
});

test('discard and external replacement establish a fresh source and revision', async () => {
    const fixture = await mount('old');
    fixture.ready();
    fixture.editor.edit('unsaved');
    fixture.controller.setValue('restored', 2);
    assert.equal(await fixture.controller.flush(), 'restored');
    assert.deepEqual(fixture.notifications.at(-1), ['OnEditorValueChanged', 'restored', 2]);
    fixture.editor.edit('restored with edit\n\n');
    assert.equal(await fixture.controller.flush(), 'restored with edit\n\n');
    fixture.controller.dispose();
});

test('replacement queued before initialization keeps its source after initialization', async () => {
    const fixture = await mount('old');
    fixture.controller.setValue('queued', 3);
    assert.equal(await fixture.controller.flush(), 'queued');
    assert.equal(fixture.notifications.length, 0);
    fixture.ready();
    assert.equal(await fixture.controller.flush(), 'queued');
    assert.equal(fixture.notifications.at(-1)[2], 3);
    fixture.controller.dispose();
});

test('markdown editor syncs dark theme on init and on cg-theme-change', async t => {
    const events = new EventTarget();
    const prevDoc = globalThis.document;
    const prevInnerH = globalThis.window.innerHeight;
    const prevInnerW = globalThis.window.innerWidth;
    t.after(() => {
        globalThis.document = prevDoc;
        globalThis.window.innerHeight = prevInnerH;
        globalThis.window.innerWidth = prevInnerW;
    });

    globalThis.window.innerHeight = 1000;
    globalThis.window.innerWidth = 1280;
    globalThis.document = {
        ...prevDoc,
        documentElement: { dataset: { theme: 'dark' } },
        addEventListener: events.addEventListener.bind(events),
        removeEventListener: events.removeEventListener.bind(events),
    };

    const fixture = await mount('hello');
    assert.equal(fixture.editor.options.theme, 'dark');
    assert.equal(fixture.editor.options.height, 650);
    assert.equal(fixture.editor.options.mode, 'sv');

    // 异步初始化期间切换回浅色，after() 应自动补同步
    globalThis.document.documentElement.dataset.theme = 'light';
    fixture.ready();
    assert.deepEqual(fixture.editor.themeCalls.at(-1), ['classic', 'light', 'github']);

    // 运行期再次切换回暗黑，cg-theme-change 事件应同步主题
    globalThis.document.documentElement.dataset.theme = 'dark';
    events.dispatchEvent(new Event('cg-theme-change'));
    assert.deepEqual(fixture.editor.themeCalls.at(-1), ['dark', 'dark', 'github-dark']);

    fixture.controller.dispose();
});
