// Each keyed instance owns exactly one immutable comparison (or raw source).
export function mount(root, { signal }) {
    const bar = root.querySelector('[data-diff-bar]');
    const nav = bar?.querySelector('[data-diff-nav]');
    const groups = [...root.querySelectorAll('[data-diff-group]')];
    const select = bar?.querySelector('[data-diff-groups]');
    const toggle = bar?.querySelector('[data-toggle-all]');
    let places = [], current = -1, copyTimer;

    const dock = new IntersectionObserver(([entry]) => {
        bar.toggleAttribute('data-near-dock', entry.intersectionRatio < 1 && entry.boundingClientRect.bottom > innerHeight / 2
            && entry.boundingClientRect.right > innerWidth - 72);
    }, { rootMargin: '0px 0px -260px 0px', threshold: [0, 1] });
    if (bar) dock.observe(bar);

    function updateNav() {
        if (!nav) return;
        nav.hidden = !places.length;
        nav.querySelector('output').textContent = current < 0 ? places.length + ' 处' : (current + 1) + ' / ' + places.length;
        nav.querySelector('[data-step="-1"]').disabled = current <= 0;
        nav.querySelector('[data-step="1"]').disabled = current >= places.length - 1;
    }

    function updateToggle() {
        if (toggle) toggle.textContent = groups.some(group => !group.hidden && group.open) ? '全部收起' : '全部展开';
    }

    function clearMark() {
        root.querySelectorAll('[data-diff-current]').forEach(el => el.removeAttribute('data-diff-current'));
    }

    function indexPlaces() {
        places = [];
        current = -1;
        clearMark();
        for (const row of root.querySelectorAll('[data-diff-row]')) {
            if (row.hidden) continue;
            for (let i = 1; i <= Number(row.dataset.diffRow); i++) places.push({ row, position: i });
        }
        updateNav();
        updateToggle();
    }

    function filter(button) {
        const kind = button.dataset.filter;
        for (const chip of bar.querySelectorAll('[data-filter]')) chip.setAttribute('aria-pressed', String(chip === button));
        groups.forEach((group, index) => {
            const rows = [...group.querySelectorAll('[data-diff-row]')];
            for (const row of rows) row.hidden = !!kind && row.dataset.kind !== kind;
            const visible = rows.filter(row => !row.hidden);
            group.hidden = !visible.length;
            group.querySelector('[data-group-count]').textContent = visible.length + ' 项';
            const headings = group.querySelector('[data-headings]');
            if (headings) headings.hidden = !visible.some(row => row.querySelector('.row-pair'));
            if (select) select.options[index + 1].hidden = group.hidden;
        });
        if (select) {
            select.value = '';
            bar.querySelector('[data-groups]').hidden = groups.filter(group => !group.hidden).length < 2;
        }
        indexPlaces();
        root.querySelector('[data-diff-empty]').hidden = !!places.length;
        // Filtering halfway down a long document should show the first matching item.
        if (root.getBoundingClientRect().top < bar.getBoundingClientRect().top - 1) reveal(bar, false);
    }

    function reveal(el, focus) {
        if (focus) el.focus({ preventScroll: true });
        const margin = parseFloat(getComputedStyle(bar).top) || 0;
        const offset = margin + (bar === el ? 0 : bar.offsetHeight + 12);
        const top = (el === bar ? root : el).getBoundingClientRect().top + scrollY - offset;
        window.scrollTo({ top, behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' });
    }

    function move(step) {
        const next = current + step;
        if (!places[next]) return;
        clearMark();
        current = next;
        const { row, position } = places[current];
        const group = row.closest('[data-diff-group]');
        if (group) group.open = true;
        const marks = [...row.querySelectorAll('[data-diff-pos="' + position + '"]')];
        for (const mark of marks) {
            for (let parent = mark.parentElement; parent && parent !== row; parent = parent.parentElement) {
                if (parent.tagName === 'DETAILS') parent.open = true;
            }
            mark.setAttribute('data-diff-current', '');
        }
        const target = marks.find(el => el.getClientRects().length) ?? row;
        if (target === row) row.setAttribute('data-diff-current', '');
        const scroller = target.closest('pre, table');
        if (scroller && scroller.scrollWidth > scroller.clientWidth) {
            scroller.scrollLeft += target.getBoundingClientRect().left - scroller.getBoundingClientRect().left - 24;
        }
        updateNav();
        reveal(target, false);
    }

    select?.addEventListener('change', () => {
        if (!select.value) return;
        const group = groups[Number(select.value)];
        group.open = true;
        current = places.findIndex(place => group.contains(place.row)) - 1;
        clearMark();
        updateNav();
        reveal(group.querySelector('summary'), true);
        select.value = '';
    }, { signal });
    for (const group of groups) group.addEventListener('toggle', updateToggle, { signal });
    root.addEventListener('click', async event => {
        const btn = event.target.closest('button');
        if (!btn || !root.contains(btn)) return;
        if (btn.hasAttribute('data-filter')) filter(btn);
        else if (btn === toggle) {
            const expand = !groups.some(group => !group.hidden && group.open);
            for (const group of groups) if (!group.hidden) group.open = expand;
            updateToggle();
        } else if (btn.hasAttribute('data-step')) {
            move(Number(btn.dataset.step));
            if (btn.disabled) nav.querySelector('button:not(:disabled)')?.focus({ preventScroll: true });
        } else if (btn.hasAttribute('data-format')) {
            const pretty = root.querySelector('[data-pretty]');
            const show = pretty.hidden;
            pretty.hidden = !show;
            root.querySelector('[data-original]').hidden = show;
            btn.setAttribute('aria-pressed', String(show));
            indexPlaces();
        } else if (btn.hasAttribute('data-wrap')) {
            const wrap = root.classList.toggle('raw-view--nowrap');
            btn.setAttribute('aria-pressed', String(!wrap));
        } else if (btn.hasAttribute('data-copy')) {
            const label = btn.querySelector('[data-copy-label]');
            try {
                // InteractiveServer inserts text nodes directly, preserving author line endings.
                const source = [...root.querySelector('[data-original]').childNodes]
                    .filter(node => node.nodeType === Node.TEXT_NODE || node.nodeName === 'INS')
                    .map(node => node.textContent).join('');
                await navigator.clipboard.writeText(source);
                label.textContent = '已复制';
            } catch {
                label.textContent = '复制失败，请重试';
            }
            clearTimeout(copyTimer);
            if (!signal.aborted) copyTimer = setTimeout(() => label.textContent = '复制提交原文', 2200);
        }
    }, { signal });

    indexPlaces();
    return { update() {}, dispose() { dock.disconnect(); clearTimeout(copyTimer); } };
}
