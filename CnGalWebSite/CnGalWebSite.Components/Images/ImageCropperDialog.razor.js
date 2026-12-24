const clamp = (value, min, max) => Math.min(max, Math.max(min, value));

export function createPreviewUrlFromInput(inputId) {
    if (!inputId) return null;
    const input = document.getElementById(inputId);
    const file = input?.files?.[0];
    if (!file) return null;
    return URL.createObjectURL(file);
}

export async function createPreviewUrlFromStream(streamRef, contentType) {
    const buffer = await streamRef.arrayBuffer();
    const blob = new Blob([buffer], { type: contentType || 'application/octet-stream' });
    return URL.createObjectURL(blob);
}

export function revokePreviewUrl(url) {
    if (url && typeof url === 'string' && url.startsWith('blob:')) {
        URL.revokeObjectURL(url);
    }
}

export function createCropper(root, options, dotNetHelper) {
    const lifetime = new AbortController();
    const signal = lifetime.signal;

    const bgImg = root.querySelector('.cngal-cropper-img-bg');
    const fgImg = root.querySelector('.cngal-cropper-img-fg');
    const boxEl = root.querySelector('.cngal-cropper-box');

    const minRatio = options?.minRatio ?? 0.5;
    const maxRatio = options?.maxRatio ?? 3;
    const initCropWidth = options?.initCropWidth ?? 200;
    const initCropHeight = options?.initCropHeight ?? 200;
    const requireAspectRatio = Boolean(options?.requireAspectRatio);
    const aspectRatio = requireAspectRatio && options?.aspectRatio > 0 ? options.aspectRatio : null;

    let ratio = clamp(options?.ratio ?? 1, minRatio, maxRatio);
    let initialized = false;
    let cw = 0;
    let ch = 0;
    let nw = 0;
    let nh = 0;
    let baseW = 0;
    let baseH = 0;
    let dispW = 0;
    let dispH = 0;
    let imgX = 0;
    let imgY = 0;
    let box = { x: 0, y: 0, w: 0, h: 0 };

    let drag = null;
    const activePointers = new Map();
    let pinchStart = null;

    function getVisibleImageBounds() {
        const left = Math.max(0, imgX);
        const top = Math.max(0, imgY);
        const right = Math.min(cw, imgX + dispW);
        const bottom = Math.min(ch, imgY + dispH);
        return {
            left,
            top,
            right,
            bottom,
            width: Math.max(0, right - left),
            height: Math.max(0, bottom - top)
        };
    }

    function clampImagePosition() {
        const minImgX = Math.min(0, cw - dispW);
        const maxImgX = Math.max(0, cw - dispW);
        const minImgY = Math.min(0, ch - dispH);
        const maxImgY = Math.max(0, ch - dispH);
        imgX = clamp(imgX, minImgX, maxImgX);
        imgY = clamp(imgY, minImgY, maxImgY);
    }

    function clampBoxToVisibleImage() {
        const bounds = getVisibleImageBounds();
        if (bounds.width <= 0 || bounds.height <= 0) return;

        let w = box.w;
        let h = box.h;
        if (aspectRatio) {
            const maxW = Math.min(bounds.width, bounds.height * aspectRatio);
            if (w > maxW || h > bounds.height) {
                w = maxW;
                h = w / aspectRatio;
            }
        } else {
            w = Math.min(w, bounds.width);
            h = Math.min(h, bounds.height);
        }

        const x = clamp(box.x, bounds.left, bounds.right - w);
        const y = clamp(box.y, bounds.top, bounds.bottom - h);
        box = { x, y, w, h };
    }

    function render() {
        if (!initialized) return;

        for (const img of [bgImg, fgImg]) {
            if (!img) continue;
            img.style.left = `${imgX}px`;
            img.style.top = `${imgY}px`;
            img.style.setProperty('width', `${dispW}px`, 'important');
            img.style.setProperty('height', `${dispH}px`, 'important');
        }

        if (fgImg) {
            const clipTop = Math.max(0, box.y - imgY);
            const clipLeft = Math.max(0, box.x - imgX);
            const clipRight = Math.max(0, (imgX + dispW) - (box.x + box.w));
            const clipBottom = Math.max(0, (imgY + dispH) - (box.y + box.h));
            fgImg.style.clipPath = `inset(${clipTop}px ${clipRight}px ${clipBottom}px ${clipLeft}px)`;
        }

        if (boxEl) {
            boxEl.style.left = `${box.x}px`;
            boxEl.style.top = `${box.y}px`;
            boxEl.style.width = `${box.w}px`;
            boxEl.style.height = `${box.h}px`;
        }
    }

    function resetLayout(targetRatio = 1) {
        if (cw <= 0 || ch <= 0 || nw <= 0 || nh <= 0) return;

        const fitScale = Math.min(cw / nw, ch / nh);
        baseW = nw * fitScale;
        baseH = nh * fitScale;
        ratio = clamp(targetRatio, minRatio, maxRatio);
        dispW = baseW * ratio;
        dispH = baseH * ratio;
        imgX = (cw - dispW) / 2;
        imgY = (ch - dispH) / 2;
        clampImagePosition();

        const bounds = getVisibleImageBounds();
        let w;
        let h;
        if (aspectRatio) {
            const maxW = Math.min(bounds.width, bounds.height * aspectRatio);
            const targetW = Math.min(initCropWidth, initCropHeight * aspectRatio);
            w = Math.min(targetW, maxW);
            h = w / aspectRatio;
        } else {
            w = Math.min(initCropWidth, bounds.width);
            h = Math.min(initCropHeight, bounds.height);
        }

        box = {
            x: bounds.left + (bounds.width - w) / 2,
            y: bounds.top + (bounds.height - h) / 2,
            w,
            h
        };
        render();
    }

    function tryInitialize() {
        if (signal.aborted || !root.isConnected || !bgImg) return;
        const nextCw = root.clientWidth;
        const nextCh = root.clientHeight;
        const nextNw = bgImg.naturalWidth;
        const nextNh = bgImg.naturalHeight;
        if (nextCw <= 0 || nextCh <= 0 || nextNw <= 0 || nextNh <= 0) return;

        if (!initialized) {
            cw = nextCw;
            ch = nextCh;
            nw = nextNw;
            nh = nextNh;
            initialized = true;
            resetLayout(ratio);
            dotNetHelper?.invokeMethodAsync('OnCropperReady').catch(() => {});
            return;
        }

        if (nextCw !== cw || nextCh !== ch) {
            const prevRect = getCropRect();
            cw = nextCw;
            ch = nextCh;
            const fitScale = Math.min(cw / nw, ch / nh);
            baseW = nw * fitScale;
            baseH = nh * fitScale;
            dispW = baseW * ratio;
            dispH = baseH * ratio;
            imgX = (cw - dispW) / 2;
            imgY = (ch - dispH) / 2;
            clampImagePosition();
            box = {
                x: imgX + prevRect.x * dispW,
                y: imgY + prevRect.y * dispH,
                w: prevRect.width * dispW,
                h: prevRect.height * dispH
            };
            clampBoxToVisibleImage();
            render();
        }
    }

    function applyRatio(nextRatio, notifyDotNet = false) {
        const clamped = clamp(nextRatio, minRatio, maxRatio);
        if (!initialized) {
            ratio = clamped;
            return;
        }
        if (Math.abs(clamped - ratio) < 1e-6) return;

        const cx = box.x + box.w / 2;
        const cy = box.y + box.h / 2;
        const scaleFactor = clamped / ratio;

        ratio = clamped;
        dispW = baseW * ratio;
        dispH = baseH * ratio;
        imgX = cx - (cx - imgX) * scaleFactor;
        imgY = cy - (cy - imgY) * scaleFactor;

        clampImagePosition();
        clampBoxToVisibleImage();
        render();

        if (notifyDotNet) {
            dotNetHelper?.invokeMethodAsync('OnRatioChangedFromJs', Math.round(ratio * 100) / 100).catch(() => {});
        }
    }

    function applyHandleResize(handle, startBox, dx, dy) {
        const bounds = getVisibleImageBounds();
        const startRight = startBox.x + startBox.w;
        const startBottom = startBox.y + startBox.h;
        const minEdge = 20;

        if (!aspectRatio) {
            const minW = Math.min(minEdge, bounds.width);
            const minH = Math.min(minEdge, bounds.height);
            let x = startBox.x;
            let y = startBox.y;
            let w = startBox.w;
            let h = startBox.h;

            if (handle.includes('left')) {
                x = clamp(startBox.x + dx, bounds.left, startRight - minW);
                w = startRight - x;
            } else if (handle.includes('right')) {
                w = clamp(startBox.w + dx, minW, bounds.right - startBox.x);
            }

            if (handle.includes('up')) {
                y = clamp(startBox.y + dy, bounds.top, startBottom - minH);
                h = startBottom - y;
            } else if (handle.includes('down')) {
                h = clamp(startBox.h + dy, minH, bounds.bottom - startBox.y);
            }

            box = { x, y, w, h };
            return;
        }

        const minW = Math.min(
            Math.max(minEdge, minEdge * aspectRatio),
            Math.min(bounds.width, bounds.height * aspectRatio)
        );

        let w = startBox.w;
        let h = startBox.h;
        let x = startBox.x;
        let y = startBox.y;

        if (handle === 'right-down') {
            const maxW = Math.min(bounds.right - startBox.x, (bounds.bottom - startBox.y) * aspectRatio);
            const deltaW = Math.abs(dx) >= Math.abs(dy * aspectRatio) ? dx : dy * aspectRatio;
            w = clamp(startBox.w + deltaW, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
        } else if (handle === 'left-down') {
            const maxW = Math.min(startRight - bounds.left, (bounds.bottom - startBox.y) * aspectRatio);
            const deltaW = Math.abs(dx) >= Math.abs(dy * aspectRatio) ? -dx : dy * aspectRatio;
            w = clamp(startBox.w + deltaW, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            x = startRight - w;
        } else if (handle === 'right-up') {
            const maxW = Math.min(bounds.right - startBox.x, (startBottom - bounds.top) * aspectRatio);
            const deltaW = Math.abs(dx) >= Math.abs(dy * aspectRatio) ? dx : -dy * aspectRatio;
            w = clamp(startBox.w + deltaW, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            y = startBottom - h;
        } else if (handle === 'left-up') {
            const maxW = Math.min(startRight - bounds.left, (startBottom - bounds.top) * aspectRatio);
            const deltaW = Math.abs(dx) >= Math.abs(dy * aspectRatio) ? -dx : -dy * aspectRatio;
            w = clamp(startBox.w + deltaW, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            x = startRight - w;
            y = startBottom - h;
        } else if (handle === 'right') {
            const maxW = Math.min(bounds.right - startBox.x, bounds.height * aspectRatio);
            w = clamp(startBox.w + dx, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            const cy = startBox.y + startBox.h / 2;
            y = clamp(cy - h / 2, bounds.top, bounds.bottom - h);
        } else if (handle === 'left') {
            const maxW = Math.min(startRight - bounds.left, bounds.height * aspectRatio);
            w = clamp(startBox.w - dx, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            x = startRight - w;
            const cy = startBox.y + startBox.h / 2;
            y = clamp(cy - h / 2, bounds.top, bounds.bottom - h);
        } else if (handle === 'down') {
            const maxW = Math.min(bounds.width, (bounds.bottom - startBox.y) * aspectRatio);
            w = clamp((startBox.h + dy) * aspectRatio, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            const cx = startBox.x + startBox.w / 2;
            x = clamp(cx - w / 2, bounds.left, bounds.right - w);
        } else if (handle === 'up') {
            const maxW = Math.min(bounds.width, (startBottom - bounds.top) * aspectRatio);
            w = clamp((startBox.h - dy) * aspectRatio, Math.min(minW, maxW), maxW);
            h = w / aspectRatio;
            y = startBottom - h;
            const cx = startBox.x + startBox.w / 2;
            x = clamp(cx - w / 2, bounds.left, bounds.right - w);
        }

        box = { x, y, w, h };
    }

    function getCropRect() {
        tryInitialize();
        if (!initialized || dispW <= 0 || dispH <= 0) {
            return { x: 0, y: 0, width: 1, height: 1 };
        }
        const x = clamp((box.x - imgX) / dispW, 0, 1);
        const y = clamp((box.y - imgY) / dispH, 0, 1);
        const width = clamp(box.w / dispW, 0.001, Math.max(0.001, 1 - x));
        const height = clamp(box.h / dispH, 0.001, Math.max(0.001, 1 - y));
        return { x, y, width, height };
    }

    function pointerDistance() {
        const pts = [...activePointers.values()];
        if (pts.length < 2) return 0;
        return Math.hypot(pts[0].x - pts[1].x, pts[0].y - pts[1].y);
    }

    root.addEventListener('pointerdown', (event) => {
        tryInitialize();
        if (!initialized || signal.aborted || event.button !== 0) return;

        activePointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
        if (typeof root.setPointerCapture === 'function') {
            try { root.setPointerCapture(event.pointerId); } catch {}
        }

        if (activePointers.size === 2) {
            drag = null;
            pinchStart = { distance: pointerDistance(), ratio };
            event.preventDefault();
            return;
        }

        if (activePointers.size > 2) return;

        const handleEl = event.target?.closest?.('[data-handle]');
        if (handleEl) {
            drag = {
                mode: 'resize',
                pointerId: event.pointerId,
                handle: handleEl.dataset.handle,
                startX: event.clientX,
                startY: event.clientY,
                startBox: { ...box }
            };
            event.preventDefault();
            return;
        }

        if (event.target?.closest?.('.cngal-cropper-box')) {
            drag = {
                mode: 'move-box',
                pointerId: event.pointerId,
                startX: event.clientX,
                startY: event.clientY,
                startBox: { ...box }
            };
            event.preventDefault();
            return;
        }

        drag = {
            mode: 'move-image',
            pointerId: event.pointerId,
            startX: event.clientX,
            startY: event.clientY,
            startImgX: imgX,
            startImgY: imgY
        };
        event.preventDefault();
    }, { signal });

    root.addEventListener('pointermove', (event) => {
        if (!initialized || signal.aborted) return;

        if (activePointers.has(event.pointerId)) {
            activePointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
        }

        if (pinchStart && activePointers.size === 2) {
            const dist = pointerDistance();
            if (pinchStart.distance > 0 && dist > 0) {
                applyRatio(pinchStart.ratio * (dist / pinchStart.distance), true);
            }
            return;
        }

        if (!drag || drag.pointerId !== event.pointerId) return;

        const dx = event.clientX - drag.startX;
        const dy = event.clientY - drag.startY;

        if (drag.mode === 'move-box') {
            const bounds = getVisibleImageBounds();
            box = {
                ...drag.startBox,
                x: clamp(drag.startBox.x + dx, bounds.left, bounds.right - drag.startBox.w),
                y: clamp(drag.startBox.y + dy, bounds.top, bounds.bottom - drag.startBox.h)
            };
            render();
        } else if (drag.mode === 'resize') {
            applyHandleResize(drag.handle, drag.startBox, dx, dy);
            render();
        } else if (drag.mode === 'move-image') {
            imgX = drag.startImgX + dx;
            imgY = drag.startImgY + dy;
            clampImagePosition();
            clampBoxToVisibleImage();
            render();
        }
    }, { signal });

    const endPointer = (event) => {
        activePointers.delete(event.pointerId);
        if (activePointers.size < 2) {
            pinchStart = null;
        }
        if (drag && drag.pointerId === event.pointerId) {
            drag = null;
        }
    };

    root.addEventListener('pointerup', endPointer, { signal });
    root.addEventListener('pointercancel', endPointer, { signal });
    root.addEventListener('lostpointercapture', endPointer, { signal });

    if (boxEl) {
        boxEl.addEventListener('keydown', (event) => {
            if (!initialized || signal.aborted) return;
            const step = event.shiftKey ? 1 : 10;
            let dx = 0;
            let dy = 0;
            if (event.key === 'ArrowLeft') dx = -step;
            else if (event.key === 'ArrowRight') dx = step;
            else if (event.key === 'ArrowUp') dy = -step;
            else if (event.key === 'ArrowDown') dy = step;
            else return;

            event.preventDefault();
            const bounds = getVisibleImageBounds();
            box = {
                ...box,
                x: clamp(box.x + dx, bounds.left, bounds.right - box.w),
                y: clamp(box.y + dy, bounds.top, bounds.bottom - box.h)
            };
            render();
        }, { signal });
    }

    if (bgImg) {
        bgImg.addEventListener('load', tryInitialize, { signal });
    }

    let resizeObserver = null;
    if (typeof ResizeObserver === 'function') {
        resizeObserver = new ResizeObserver(tryInitialize);
        resizeObserver.observe(root);
    }

    tryInitialize();

    return {
        setRatio(nextRatio) {
            applyRatio(nextRatio, false);
        },
        reset() {
            resetLayout(1);
        },
        getCropRect,
        dispose() {
            drag = null;
            pinchStart = null;
            activePointers.clear();
            resizeObserver?.disconnect();
            lifetime.abort();
        }
    };
}
