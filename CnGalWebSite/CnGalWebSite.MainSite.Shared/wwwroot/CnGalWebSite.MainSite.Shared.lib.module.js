import { registerElement, install as installLifecycle } from '/_content/CnGalWebSite.MainSite.Shared/scripts/component-lifecycle.js';
import { install as installShell } from '/_content/CnGalWebSite.MainSite.Shared/scripts/site-shell.js';
const installationKey = Symbol.for('CnGalWebSite.MainSite.Shared.imeInputInstalled');
const inputStates = new WeakMap();

function getImeInput(event) {
    const target = event.target;
    return target instanceof Element
        ? target.closest('[data-cg-ime-input]')
        : null;
}

function getInputState(element) {
    let state = inputStates.get(element);
    if (!state) {
        state = {
            isComposing: false,
            suppressedFinalValue: undefined,
            debounceTimer: null
        };
        inputStates.set(element, state);
    }
    return state;
}

function dispatchCommittedValue(element, { immediate = false } = {}) {
    const state = getInputState(element);
    if (state.debounceTimer !== null) {
        clearTimeout(state.debounceTimer);
        state.debounceTimer = null;
    }

    const emit = () => {
        element.dispatchEvent(new CustomEvent('cg-input-commit', {
            bubbles: true,
            composed: true,
            detail: {
                value: element.value
            }
        }));
    };

    const delay = Number(element.dataset.cgImeDebounce);
    if (!immediate && Number.isFinite(delay) && delay > 0 && element.value.length > 0) {
        state.debounceTimer = setTimeout(() => {
            state.debounceTimer = null;
            emit();
        }, delay);
        return;
    }

    emit();
}

function installImeInputListeners() {
    document.addEventListener('compositionstart', function (event) {
        const element = getImeInput(event);
        if (!element) {
            return;
        }

        const state = getInputState(element);
        state.isComposing = true;
        state.suppressedFinalValue = undefined;
    });

    document.addEventListener('compositionend', function (event) {
        const element = getImeInput(event);
        if (!element) {
            return;
        }

        const state = getInputState(element);
        state.isComposing = false;
        state.suppressedFinalValue = element.value;
        dispatchCommittedValue(element);
    });

    document.addEventListener('input', function (event) {
        const element = getImeInput(event);
        if (!element) {
            return;
        }

        const state = getInputState(element);
        if (event.isComposing || state.isComposing || event.inputType === 'insertCompositionText') {
            return;
        }

        if (state.suppressedFinalValue !== undefined) {
            const isDuplicateFinalInput = state.suppressedFinalValue === element.value;
            state.suppressedFinalValue = undefined;
            if (isDuplicateFinalInput) {
                return;
            }
        }

        dispatchCommittedValue(element);
    });

    document.addEventListener('keydown', function (event) {
        if (event.key !== 'Enter') {
            return;
        }
        const element = getImeInput(event);
        if (!element || event.isComposing || event.keyCode === 229) return;
        const state = getInputState(element);
        if (state.isComposing) return;
        if (!event.shiftKey && element.matches('textarea') && element.form?.hasAttribute('data-cg-enter-submit')) {
            event.preventDefault();
            if (!event.repeat) element.form.requestSubmit();
            return;
        }
        if (state.debounceTimer !== null) {
            dispatchCommittedValue(element, { immediate: true });
        }
    });

    document.addEventListener('blur', function (event) {
        const element = getImeInput(event);
        if (!element) {
            return;
        }

        const state = getInputState(element);
        if (state.debounceTimer !== null) {
            dispatchCommittedValue(element, { immediate: true });
        }
        if (!state.isComposing) {
            return;
        }

        state.isComposing = false;
        state.suppressedFinalValue = element.value;
        dispatchCommittedValue(element, { immediate: true });
    }, true);
}

export function afterWebStarted(blazor) {
    if (document[installationKey]) {
        return;
    }

    blazor.registerCustomEventType('cginputcommit', {
        browserEventName: 'cg-input-commit',
        createEventArgs: function (event) {
            return {
                value: event.detail?.value ?? event.target?.value ?? null
            };
        }
    });
    blazor.registerCustomEventType('cgfocusleave', {
        browserEventName: 'focusout',
        createEventArgs: function (event) {
            const container = event.target.closest('[data-cg-autocomplete]');
            return { isInternal: !!(container && event.relatedTarget && container.contains(event.relatedTarget)) };
        }
    });
    installImeInputListeners();
    document[installationKey] = true;

    registerElement('cg-image-gallery', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgImageGallery.razor.js'));
    registerElement('cg-carousel', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgCarousel.razor.js'));
    registerElement('cg-autocomplete-menu', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgAutoComplete.razor.js'));
    registerElement('cg-select-menu', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgSelect.razor.js'));
    registerElement('cg-date-panel', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgDateInput.razor.js'));
    registerElement('cg-edit-nav', () => import('/_content/CnGalWebSite.MainSite.Shared/scripts/edit-nav.js'));
    registerElement('cg-record-diff', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/Features/Examine/RecordContentComparison.razor.js'));
    registerElement('cg-tabs', () => import('/_content/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgTabs.razor.js'));
    installLifecycle(blazor);
    installShell(blazor);

    import('/_content/CnGalWebSite.MainSite.Shared/scripts/umami-track.js')
        .then(function (m) {
            m.install();
            blazor.addEventListener('enhancedload', function () { m.refresh(); });
        })
        .catch(error => console.warn('[umami-track] import', error));
}
