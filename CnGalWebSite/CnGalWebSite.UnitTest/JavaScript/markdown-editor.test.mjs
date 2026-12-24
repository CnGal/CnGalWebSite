import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';

// Run with node --experimental-vm-modules --test <this file>.
// Exercise the real interop module with a Vditor stand-in that normalizes source on load.
const source = await readFile(new URL('../../CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgMarkdownEditor.razor.js', import.meta.url), 'utf8');

async function mount(initial) {
    let editor;
    const notifications = [];
    const canonical = value => value ? value.replace(/\r\n/g, '\n').replace(/\n*$/, '\n\n') : '';
    class Vditor {
        constructor(container, options) {
            editor = this;
            this.options = options;
            this.value = canonical(options.value);
            options.input(this.value); // Initialization must not publish rewritten content.
        }
        getValue() { return this.value; }
        setValue(value) { this.value = canonical(value); this.options.input(this.value); }
        edit(value) { this.value = value; this.options.input(value); }
        disabled() {}
        enable() {}
        destroy() {}
    }
    const context = vm.createContext({ window: { Vditor }, Vditor, AbortController, setTimeout, clearTimeout, console });
    const module = new vm.SourceTextModule(source, { context });
    await module.link(specifier => new vm.SourceTextModule(specifier.includes('third-party-assets')
        ? 'export const loadAsset = () => Promise.resolve();'
        : 'export const own = (root, controller) => controller;', { context }));
    await module.evaluate();
    const root = { isConnected: true };
    const container = { isConnected: true, closest: () => root, addEventListener() {}, removeEventListener() {} };
    const controller = await module.namespace.create({ invokeMethodAsync: async (...args) => notifications.push(args) }, container, initial, '', '', false);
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
