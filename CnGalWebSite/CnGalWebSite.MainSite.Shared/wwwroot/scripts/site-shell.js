import { createDialog } from '/_content/CnGalWebSite.MainSite.Shared/scripts/dialog.js';

const cookie = name => document.cookie.split(';').map(item => item.trim()).find(item => item.startsWith(`${name}=`))?.slice(name.length + 1);

function setMeta(attribute, name, content) {
    if (typeof content !== 'string' || content.length === 0) return;
    let element = document.head.querySelector(`meta[${attribute}="${name}"]`);
    if (!element) {
        element = document.createElement('meta');
        element.setAttribute(attribute, name);
        document.head.append(element);
    }
    if (element.getAttribute('content') !== content) element.setAttribute('content', content);
}

export function updatePageMeta(title, description, image, structuredData) {
    if (typeof title === 'string' && title.length > 0) document.title = title;
    setMeta('name', 'description', description);
    setMeta('itemprop', 'name', title);
    setMeta('itemprop', 'image', image);

    let script = document.head.querySelector('script[data-cg-page-meta-structured-data]');
    if (typeof structuredData === 'string' && structuredData.length > 0) {
        if (!script) {
            script = document.createElement('script');
            script.type = 'application/ld+json';
            script.dataset.cgPageMetaStructuredData = 'true';
            document.head.append(script);
        }
        if (script.textContent !== structuredData) script.textContent = structuredData;
    } else {
        script?.remove();
    }
}

const setCookie = (name, value) => { document.cookie = `${name}=${value}; path=/; max-age=31536000; samesite=lax${location.protocol === 'https:' ? '; secure' : ''}`; };
const clearCookie = name => { document.cookie = `${name}=; path=/; max-age=0; samesite=lax`; };
const systemTheme = matchMedia('(prefers-color-scheme: dark)');

function applyTheme() {
    const raw = cookie('cg-theme');
    const pref = ['dark', 'light'].includes(raw) ? raw : 'system';
    const resolved = pref === 'system' ? (systemTheme.matches ? 'dark' : 'light') : pref;
    document.documentElement.dataset.theme = resolved;
    document.documentElement.dataset.themePref = pref;
    const nextLabel = pref === 'light'
        ? '主题：浅色（点击切换暗黑）'
        : pref === 'dark'
            ? '主题：暗黑（点击跟随系统）'
            : `主题：跟随系统（当前${resolved === 'dark' ? '暗黑' : '浅色'}，点击切换浅色）`;
    document.querySelectorAll('[data-cg-action="theme-toggle"]').forEach(btn => {
        btn.setAttribute('title', nextLabel);
        btn.setAttribute('aria-label', nextLabel);
    });
    document.dispatchEvent(new Event('cg-theme-change'));
}

function cycleTheme() {
    const raw = cookie('cg-theme');
    const pref = ['dark', 'light'].includes(raw) ? raw : 'system';
    if (pref === 'system') {
        setCookie('cg-theme', 'light');
    } else if (pref === 'light') {
        setCookie('cg-theme', 'dark');
    } else {
        clearCookie('cg-theme');
    }
    applyTheme();
}

export async function copyText(text) {
    if (!text) return false;
    try {
        if (navigator.clipboard?.writeText) {
            await navigator.clipboard.writeText(text);
            return true;
        }
    } catch { }
    const previousFocus = document.activeElement;
    const field = Object.assign(document.createElement('textarea'), { value: text });
    field.setAttribute('readonly', '');
    field.style.cssText = 'position:fixed;left:-9999px;top:0;width:1px;height:1px;padding:0;border:0;opacity:0;pointer-events:none;contain:strict';
    document.body.append(field);
    field.focus({ preventScroll: true });
    field.setSelectionRange(0, field.value.length);
    try {
        return document.execCommand('copy');
    } finally {
        field.remove();
        previousFocus?.focus?.({ preventScroll: true });
    }
}

export function getMiniMode() { return cookie('cg-mini-mode') === 'true'; }
export function setMiniMode(value) {
    if (value) setCookie('cg-mini-mode', 'true');
    else document.cookie = 'cg-mini-mode=; path=/; max-age=0; samesite=lax';
}
export function scrollToTop() {
    const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
    window.scrollTo({ top: 0, behavior });
}
export function scrollToBottom(element) { element.scrollTop = element.scrollHeight; }
export function kanbanAlignment(width, height) {
    const rect = document.querySelector('.floating-action-toolbar')?.getBoundingClientRect();
    return rect ? {
        left: Math.round(Math.max(0, Math.min(rect.right - width - 60, innerWidth - width))),
        top: Math.round(Math.max(0, Math.min(rect.bottom - height, innerHeight - height)))
    } : null;
}
export async function downloadFileFromStream(name, stream) {
    const url = URL.createObjectURL(new Blob([await stream.arrayBuffer()]));
    try {
        const anchor = document.createElement('a');
        anchor.href = url; anchor.download = name ?? ''; anchor.click();
    } finally { URL.revokeObjectURL(url); }
}

const navigationKeys = new Set(['ArrowUp', 'ArrowDown', 'Home', 'End']);
const popupTriggerControls = 'button, a[href], input, select, textarea, [tabindex]';
const popupOpeners = new WeakMap();

export function focusPopupTrigger(container) {
    if (!container?.isConnected) return;
    const opener = popupOpeners.get(container);
    const isFocusable = control => !control.matches(':disabled') && control.getClientRects().length > 0;
    const target = container.contains(opener) && isFocusable(opener)
        ? opener
        : Array.from(container.querySelectorAll(popupTriggerControls)).find(isFocusable);
    target?.focus({ preventScroll: true });
}

function scrollActiveSelectOption(trigger) {
    const menu = document.getElementById(trigger.getAttribute('aria-controls'));
    const option = document.getElementById(trigger.getAttribute('aria-activedescendant'));
    if (!menu || option?.parentElement !== menu) return;

    const top = menu.getBoundingClientRect().top + menu.clientTop;
    const bottom = top + menu.clientHeight;
    const bounds = option.getBoundingClientRect();
    // Scroll only the listbox, keeping the page and combobox trigger in place.
    if (bounds.top < top && bounds.bottom > bottom) return;
    if (bounds.top < top) menu.scrollTop += bounds.top - top;
    else if (bounds.bottom > bottom) menu.scrollTop += bounds.bottom - bottom;
}

const statusIds = ['blazor-error-ui', 'components-reconnect-modal'];
const isStatusVisible = element => element && getComputedStyle(element).display !== 'none';

function installStatusTopLayer(blazor, onStatusVisible) {
    const observed = new WeakSet();
    const syncElement = element => {
        if (!element) return;
        const visible = isStatusVisible(element);
        if (visible) onStatusVisible();
        if (typeof element.showPopover !== 'function') return;
        if (!element.hasAttribute('popover')) element.setAttribute('popover', 'manual');
        let open = false;
        try { open = element.matches(':popover-open'); } catch { }
        if (visible === open) return;
        try {
            if (visible) element.showPopover();
            else element.hidePopover();
        } catch (error) {
            console.warn(`[status-ui] ${element.id} top layer`, error);
        }
    };
    const observer = new MutationObserver(records => {
        const targets = new Set(records.map(record => record.target));
        targets.forEach(syncElement);
    });
    const bind = () => {
        for (const id of statusIds) {
            const element = document.getElementById(id);
            if (!element) continue;
            if (!observed.has(element)) {
                observed.add(element);
                observer.observe(element, { attributes: true, attributeFilter: ['class', 'style'] });
            }
            syncElement(element);
        }
    };
    blazor.addEventListener('enhancedload', bind);
    bind();
}

function installCopyCommands() {
    const timers = new WeakMap();
    let lastMessage = '';

    function legacyCopy(text) {
        const previousFocus = document.activeElement;
        const field = Object.assign(document.createElement('textarea'), { value: text });
        field.setAttribute('readonly', '');
        field.style.cssText = 'position:fixed;inset-block-start:0;opacity:0;pointer-events:none';
        document.body.append(field);
        field.select();
        try {
            return document.execCommand('copy');
        } finally {
            field.remove();
            previousFocus?.focus?.({ preventScroll: true });
        }
    }

    function report(button, ok) {
        const tip = button.nextElementSibling?.matches('[role="status"]') ? button.nextElementSibling : null;
        clearTimeout(timers.get(button));
        button.removeAttribute('data-copied');
        button.removeAttribute('data-failed');
        let message = ok ? '已复制' : '复制失败';
        if (message === lastMessage) message += '\u00A0';
        lastMessage = message;
        if (tip) tip.textContent = '';
        void button.offsetWidth;
        button.setAttribute(ok ? 'data-copied' : 'data-failed', '');
        if (tip) requestAnimationFrame(() => { tip.textContent = message; });
        timers.set(button, setTimeout(() => {
            button.removeAttribute('data-copied');
            button.removeAttribute('data-failed');
            if (tip) tip.textContent = '';
        }, 2000));
    }

    async function copy(button, target) {
        const raw = target.matches('input, textarea')
            ? target.value
            : (target.innerText ?? target.textContent ?? '');
        const text = raw.trim();
        if (!text) return;
        try {
            if (navigator.clipboard?.writeText) {
                try {
                    await navigator.clipboard.writeText(text);
                } catch {
                    if (!legacyCopy(text)) throw new Error('Copy failed');
                }
            } else if (!legacyCopy(text)) {
                throw new Error('Copy failed');
            }
            report(button, true);
        } catch {
            report(button, false);
        }
    }

    if ('CommandEvent' in window) {
        document.addEventListener('command', event => {
            if (event.command === '--copy' && event.source instanceof Element && event.target instanceof Element) {
                copy(event.source, event.target);
            }
        }, true);
    } else {
        document.addEventListener('click', event => {
            if (event.defaultPrevented) return;
            const button = event.target.closest?.('button[command="--copy"]');
            if (!button) return;
            const targetId = button.getAttribute('commandfor');
            const target = targetId ? document.getElementById(targetId) : null;
            if (target) copy(button, target);
        });
    }
}

export function install(blazor) {
    let drawerElement = null;
    let drawerController = null;
    let adminDrawerElement = null;
    let adminDrawerController = null;

    const aiModeLabels = {
        hide: 'AI 作品展示设置（当前：屏蔽 AI 作品）',
        mask: 'AI 作品展示设置（当前：遮挡 AI 作品）',
        none: 'AI 作品展示设置（当前：显示 AI 作品）',
        only: 'AI 作品展示设置（当前：仅看 AI 作品）'
    };

    const validAiCookieValues = ['v1:hide', 'v1:mask', 'v1:none', 'v1:only'];

    function hasValidAiPreference() {
        return validAiCookieValues.includes(cookie('cg-ai-content'));
    }

    function currentAiMode() {
        const value = cookie('cg-ai-content');
        return validAiCookieValues.includes(value) ? value.slice(3) : 'mask';
    }

    function applyAiMode() {
        const mode = currentAiMode();
        document.documentElement.dataset.aiMode = mode;
        const label = aiModeLabels[mode] ?? aiModeLabels.mask;
        document.querySelectorAll('[data-cg-action="ai-menu-toggle"], .kanban-action-item--ai .kanban-action-btn').forEach(btn => {
            btn.setAttribute('title', label);
            btn.setAttribute('aria-label', label);
        });
        document.querySelectorAll('.ai-content-menu__item[data-ai-mode]').forEach(option => {
            const selected = option.dataset.aiMode === mode;
            option.classList.toggle('ai-content-menu__item--selected', selected);
            option.setAttribute('aria-pressed', selected ? 'true' : 'false');
        });
    }

    function syncAiGuideBubble() {
        const show = !hasValidAiPreference() && cookie('cg-ai-guide') !== 'dismissed';
        document.documentElement.dataset.aiGuide = show ? 'show' : 'hidden';
    }

    function dismissAiGuideBubble() {
        if (cookie('cg-ai-guide') !== 'dismissed') {
            setCookie('cg-ai-guide', 'dismissed');
        }
        syncAiGuideBubble();
    }

    function setAiMenuState(state) {
        document.documentElement.dataset.aiMenu = state;
        const expanded = state === 'open';
        document.querySelectorAll('[data-cg-action="ai-menu-toggle"]').forEach(btn => {
            btn.setAttribute('aria-expanded', expanded ? 'true' : 'false');
        });
    }

    function saveAiPreference(mode) {
        if (mode === 'mask') {
            clearCookie('cg-ai-content');
        } else {
            setCookie('cg-ai-content', 'v1:' + mode);
        }
        setCookie('cg-ai-guide', 'dismissed');
    }

    function ensureAiPreference() {
        // 旧版会保存默认模式，清除后仍保持引导已关闭。
        if (cookie('cg-ai-content') === 'v1:mask') {
            saveAiPreference('mask');
        }
        applyAiMode();
        syncAiGuideBubble();
    }

    function syncDrawerTriggerExpanded(expanded) {
        document.querySelectorAll('[data-cg-action="drawer-open"]').forEach(btn => {
            btn.setAttribute('aria-expanded', expanded ? 'true' : 'false');
        });
    }

    function syncAdminDrawerTriggerExpanded(expanded) {
        document.querySelectorAll('[data-cg-action="admin-drawer-open"]').forEach(btn => {
            btn.setAttribute('aria-expanded', expanded ? 'true' : 'false');
        });
    }

    function closeFabPanels(exceptGroup = null) {
        document.querySelectorAll('.floating-action-toolbar__group[data-open]').forEach(group => {
            if (group === exceptGroup) return;
            group.removeAttribute('data-open');
            group.querySelector('[data-cg-action="fab-panel-toggle"]')?.setAttribute('aria-expanded', 'false');
        });
    }

    function ensureDrawerController() {
        const el = document.getElementById('cg-drawer');
        if (!el || el.tagName !== 'DIALOG') {
            drawerController?.dispose();
            drawerElement = null;
            drawerController = null;
            return null;
        }
        if (el !== drawerElement) {
            drawerController?.dispose();
            drawerElement = el;
            drawerController = createDialog(el, {
                animateClose: true,
                requestClose: () => {
                    drawer(false);
                }
            });
            el.addEventListener('close', () => {
                if (el === drawerElement && !el.open) syncDrawerTriggerExpanded(false);
            });
        }
        return drawerController;
    }

    function ensureAdminDrawerController() {
        const el = document.getElementById('cg-admin-drawer');
        if (!el || el.tagName !== 'DIALOG') {
            adminDrawerController?.dispose();
            adminDrawerElement = null;
            adminDrawerController = null;
            return null;
        }
        if (el !== adminDrawerElement) {
            adminDrawerController?.dispose();
            adminDrawerElement = el;
            adminDrawerController = createDialog(el, {
                animateClose: true,
                requestClose: () => {
                    adminDrawer(false);
                }
            });
            el.addEventListener('close', () => {
                if (el === adminDrawerElement && !el.open) syncAdminDrawerTriggerExpanded(false);
            });
        }
        return adminDrawerController;
    }

    function drawer(open, trigger, { instant = false } = {}) {
        const controller = ensureDrawerController();
        if (!controller) return;
        if (open) {
            if (statusIds.some(id => isStatusVisible(document.getElementById(id)))) return;
            controller.open(trigger);
            syncDrawerTriggerExpanded(controller.isOpen);
        } else if (controller.isOpen) {
            syncDrawerTriggerExpanded(false);
            controller.close(true, { instant });
        } else {
            syncDrawerTriggerExpanded(false);
        }
    }

    function adminDrawer(open, trigger, { instant = false } = {}) {
        const controller = ensureAdminDrawerController();
        if (!controller) return;
        if (open) {
            if (statusIds.some(id => isStatusVisible(document.getElementById(id)))) return;
            controller.open(trigger);
            syncAdminDrawerTriggerExpanded(controller.isOpen);
        } else if (controller.isOpen) {
            syncAdminDrawerTriggerExpanded(false);
            controller.close(true, { instant });
        } else {
            syncAdminDrawerTriggerExpanded(false);
        }
    }

    document.addEventListener('click', event => {
        const maskedCard = event.target.closest?.('.ai-content-mask');
        if (maskedCard && matchMedia('(hover: none)').matches && !maskedCard.classList.contains('ai-content-mask--revealed')) {
            event.preventDefault();
            event.stopImmediatePropagation();
            maskedCard.classList.add('ai-content-mask--revealed');
        }
    }, true);
    document.addEventListener('click', event => {
        const clearButton = event.target.closest?.('.cg-autocomplete__clear');
        if (clearButton) clearButton.closest('[data-cg-autocomplete]')?.querySelector('input')?.focus({ preventScroll: true });
        const popupTrigger = event.target.closest?.('.cg-popup-menu__trigger');
        if (popupTrigger) {
            popupOpeners.set(popupTrigger, event.target.closest(popupTriggerControls));
        }
        if (document.documentElement.dataset.aiMenu === 'open' && !event.target.closest?.('.floating-action-toolbar__group--ai')) {
            setAiMenuState('closed');
        }
        const clickedFabGroup = event.target.closest?.('.floating-action-toolbar__group');
        closeFabPanels(clickedFabGroup);
        const target = event.target.closest?.('[data-cg-action]');
        if (!target) return;
        switch (target.dataset.cgAction) {
            case 'skip-to-content': {
                if (event.defaultPrevented || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) break;
                const main = document.getElementById('main-content');
                if (!main) break;
                event.preventDefault();
                main.focus();
                break;
            }
            case 'scroll-to-target': {
                if (event.defaultPrevented || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) break;
                const id = target.dataset.cgScrollTarget;
                const el = id ? document.getElementById(id) : null;
                if (!el) break;
                event.preventDefault();
                const behavior = matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
                el.scrollIntoView({ behavior, block: 'start' });
                try {
                    const nextUrl = new URL(`#${id}`, location.href);
                    if (location.href !== nextUrl.href) {
                        history.replaceState(history.state, '', nextUrl.href);
                    }
                } catch { }
                break;
            }
            case 'share': {
                event.preventDefault();
                const shareUrl = target.dataset.cgShareUrl || location.href;
                copyText(shareUrl).then(ok => {
                    const toastEvent = new CustomEvent('cg-toast', {
                        cancelable: true,
                        detail: ok
                            ? { title: '链接已复制', detail: '可直接粘贴分享给好友', variant: 'success' }
                            : { title: '复制失败', detail: '请手动复制浏览器地址栏链接', variant: 'warning' }
                    });
                    const handledByToast = !document.dispatchEvent(toastEvent);
                    if (ok) {
                        target.setAttribute('data-cg-copied', 'true');
                        if (!handledByToast && target._cgShareTitle === undefined) {
                            target._cgShareTitle = target.getAttribute('title');
                            target.setAttribute('title', '链接已复制');
                        }
                        clearTimeout(target._cgShareTimer);
                        target._cgShareTimer = setTimeout(() => {
                            target.removeAttribute('data-cg-copied');
                            if (target._cgShareTitle !== undefined) {
                                if (target._cgShareTitle === null) target.removeAttribute('title');
                                else target.setAttribute('title', target._cgShareTitle);
                                delete target._cgShareTitle;
                            }
                        }, 1800);
                    }
                });
                break;
            }
            case 'drawer-open': drawer(true, target); break;
            case 'drawer-close': drawer(false, undefined, { instant: target.tagName === 'A' }); break;
            case 'admin-drawer-open': adminDrawer(true, target); break;
            case 'admin-drawer-close': adminDrawer(false, undefined, { instant: target.tagName === 'A' }); break;
            case 'theme-toggle': cycleTheme(); break;
            case 'clear-input': {
                const container = target.closest('search, .cg-datatable__search, .cg-topbar__search');
                const input = container?.querySelector('input');
                if (!input) break;
                input.value = '';
                input.dispatchEvent(new CustomEvent('cg-input-commit', {
                    bubbles: true,
                    composed: true,
                    detail: { value: '' }
                }));
                input.focus({ preventScroll: true });
                break;
            }
            case 'scroll-top': scrollToTop(); break;
            case 'ai-guide-dismiss': dismissAiGuideBubble(); break;
            case 'ai-menu-toggle': {
                closeFabPanels();
                dismissAiGuideBubble();
                setAiMenuState(document.documentElement.dataset.aiMenu === 'open' ? 'closed' : 'open');
                break;
            }
            case 'fab-panel-toggle': {
                const group = target.closest('.floating-action-toolbar__group');
                if (!group) break;
                setAiMenuState('closed');
                const nextOpen = !group.hasAttribute('data-open');
                closeFabPanels(nextOpen ? group : null);
                if (nextOpen) {
                    group.setAttribute('data-open', '');
                    target.setAttribute('aria-expanded', 'true');
                } else {
                    group.removeAttribute('data-open');
                    target.setAttribute('aria-expanded', 'false');
                }
                break;
            }
            case 'ai-content-save': {
                const mode = target.dataset.aiMode;
                if (!['hide', 'mask', 'none', 'only'].includes(mode)) break;
                setAiMenuState('closed');
                saveAiPreference(mode);
                applyAiMode();
                syncAiGuideBubble();
                const url = new URL(location.href);
                url.searchParams.delete('Page');
                url.searchParams.delete('page');
                location.replace(url.href);
                break;
            }
            case 'reload': location.reload(); break;
            case 'audio-select': {
                const playlist = target.closest('.cg-audio-playlist');
                const player = playlist?.querySelector('audio');
                if (!player) break;
                if (player.src === new URL(target.dataset.url, document.baseURI).href) {
                    if (player.paused) player.play().catch(error => console.warn('[audio] play', error)); else player.pause();
                    break;
                }
                player.src = target.dataset.url;
                player.play().catch(error => console.warn('[audio] play', error));
                playlist.querySelector('.cg-audio-title-text').textContent = target.dataset.name;
                const image = playlist.querySelector('.cg-audio-thumbnail');
                image.src = target.dataset.thumbnail; image.style.display = target.dataset.thumbnail ? 'block' : 'none';
                playlist.querySelectorAll('[data-cg-action="audio-select"]').forEach(item => item.classList.toggle('active', item === target));
                break;
            }
        }
    });
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape' && document.documentElement.dataset.aiMenu === 'open') {
            setAiMenuState('closed');
            document.querySelector('[data-cg-action="ai-menu-toggle"]')?.focus({ preventScroll: true });
            return;
        }
        if (event.key === 'Escape') {
            const openFab = document.querySelector('.floating-action-toolbar__group[data-open]');
            if (openFab && !openFab.querySelector('dialog[open]')) {
                const trigger = openFab.querySelector('[data-cg-action="fab-panel-toggle"]');
                closeFabPanels();
                trigger?.focus({ preventScroll: true });
                return;
            }
        }
        if (event.target.matches?.('.cg-select__trigger[data-cg-has-options]:not(:disabled)')) {
            const open = event.target.getAttribute('aria-expanded') === 'true';
            if ((navigationKeys.has(event.key) && (open || event.key === 'ArrowDown' || event.key === 'ArrowUp')) ||
                (event.repeat && event.key === 'Enter')) {
                event.preventDefault();
            }
        } else if (event.target.matches?.('.cg-autocomplete__input:not(:disabled)')) {
            if (!event.isComposing && (event.key === 'ArrowDown' || event.key === 'ArrowUp'
                || (event.key === 'Enter' && event.target.hasAttribute('aria-activedescendant')))) {
                event.preventDefault();
            }
        } else if (navigationKeys.has(event.key) && event.target.closest?.('.cg-popup-menu')?.hasAttribute('data-cg-menu-navigation')) {
            event.preventDefault();
        } else if (navigationKeys.has(event.key)) {
            const panel = event.target.closest?.('.cg-popup-menu-panel')
                ?? event.target.closest?.('.cg-popup-menu__trigger')?.parentElement.querySelector(':scope > .cg-popup-menu-panel');
            if (panel) {
                const items = Array.from(panel.querySelectorAll('[role="menuitem"], .cg-menu-item')).filter(el => !el.matches(':disabled') && el.getClientRects().length > 0);
                if (items.length > 0) {
                    event.preventDefault();
                    const idx = items.indexOf(event.target.closest('[role="menuitem"], .cg-menu-item'));
                    let next = 0;
                    if (event.key === 'ArrowDown') next = idx < 0 ? 0 : (idx + 1) % items.length;
                    else if (event.key === 'ArrowUp') next = idx <= 0 ? items.length - 1 : idx - 1;
                    else if (event.key === 'Home') next = 0;
                    else if (event.key === 'End') next = items.length - 1;
                    items[next]?.focus({ preventScroll: true });
                }
            }
        } else if (['Enter', ' '].includes(event.key) && event.target.matches?.('[data-cg-action="audio-select"]')) {
            event.preventDefault(); event.target.click();
        }
    });
    document.addEventListener('play', event => {
        const current = event.target;
        if (!(current instanceof HTMLAudioElement) || current.paused) return;
        const group = current.closest('[data-cg-audio-group]');
        if (!group) return;
        for (const player of group.querySelectorAll('audio')) {
            if (player !== current && !player.paused) player.pause();
        }
    }, true);
    document.addEventListener('error', event => {
        const target = event.target;
        if (target.matches?.('[data-cg-image-fallback]')) { target.hidden = true; target.parentElement.classList.add('commodity-item-card__image-wrapper--broken'); }
    }, true);
    // Blazor renders the updated active descendant and its option in the same DOM batch.
    const selectObserver = new MutationObserver(records => {
        const triggers = new Set(records.map(record => record.target));
        for (const trigger of triggers) {
            if (trigger.matches(':is(.cg-select__trigger, .cg-autocomplete__input)[aria-activedescendant]')) scrollActiveSelectOption(trigger);
        }
    });
    selectObserver.observe(document.body, { subtree: true, attributes: true, attributeFilter: ['aria-activedescendant'] });
    installStatusTopLayer(blazor, () => {
        drawer(false, undefined, { instant: true });
        adminDrawer(false, undefined, { instant: true });
    });
    installCopyCommands();
    systemTheme.addEventListener('change', applyTheme);
    matchMedia('(min-width: 1024px)').addEventListener('change', e => {
        if (e.matches) drawer(false, undefined, { instant: true });
    });
    matchMedia('(min-width: 768px)').addEventListener('change', e => {
        if (e.matches) adminDrawer(false, undefined, { instant: true });
    });
    document.addEventListener('cg-navigation-start', () => {
        drawer(false, undefined, { instant: true });
        adminDrawer(false, undefined, { instant: true });
        closeFabPanels();
        setAiMenuState('closed');
    });
    const syncScrollTopVisibility = () => {
        document.documentElement.dataset.scrollTopVisible = window.scrollY >= 240 ? 'true' : 'false';
    };
    window.addEventListener('scroll', syncScrollTopVisibility, { passive: true });
    blazor.addEventListener('enhancedload', () => {
        applyTheme();
        ensureDrawerController();
        ensureAdminDrawerController();
        ensureAiPreference();
        syncScrollTopVisibility();
    });
    applyTheme();
    ensureDrawerController();
    ensureAdminDrawerController();
    ensureAiPreference();
    syncScrollTopVisibility();
    const clarity = document.createElement('script');
    window.clarity ??= function () { (window.clarity.q ??= []).push(arguments); };
    clarity.async = true;
    clarity.fetchPriority = 'low';
    clarity.referrerPolicy = 'strict-origin-when-cross-origin';
    clarity.src = 'https://www.clarity.ms/tag/buu31hy6os';
    document.head.append(clarity);
    const umami = document.createElement('script');
    umami.async = true;
    umami.fetchPriority = 'low';
    umami.referrerPolicy = 'strict-origin-when-cross-origin';
    umami.src = 'https://umami.cngal.top/script.js';
    umami.addEventListener('load', () => document.dispatchEvent(new Event('cg-umami-ready')), { once: true });
    Object.assign(umami.dataset, { websiteId: 'c190d5e2-f859-430c-8463-be388f6875b0', tag: 'mainsite', performance: 'true' });
    document.head.append(umami);
}

export function getViewportWidth() { return document.documentElement.clientWidth || innerWidth; }
export function getWindowSize() { return { height: innerHeight, width: getViewportWidth() }; }
