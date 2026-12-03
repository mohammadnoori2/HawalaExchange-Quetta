const bindings = new WeakMap();

export function attach(bar, tableId) {
    const table = document.getElementById(tableId);
    const viewport = table?.parentElement;
    if (!bar || !viewport) return false;
    detach(bar);
    const controller = new AbortController();
    const options = { signal: controller.signal, passive: true };
    let frame = 0;
    const syncFromTable = () => {
        if (bar.scrollLeft !== viewport.scrollLeft) bar.scrollLeft = viewport.scrollLeft;
    };
    const refresh = () => {
        frame = 0;
        const rect = viewport.getBoundingClientRect();
        const bottom = document.documentElement.clientHeight;
        const left = Math.max(0, rect.left);
        const right = Math.min(document.documentElement.clientWidth, rect.right);
        bar.hidden = viewport.scrollWidth <= viewport.clientWidth ||
            rect.top >= bottom - 20 || rect.bottom <= bottom || right <= left;
        if (bar.hidden) return;
        bar.style.left = `${left}px`;
        bar.style.width = `${right - left}px`;
        bar.style.direction = getComputedStyle(viewport).direction;
        bar.firstElementChild.style.width = `${right - left + viewport.scrollWidth - viewport.clientWidth}px`;
        syncFromTable();
    };
    const schedule = () => {
        if (!frame) frame = requestAnimationFrame(refresh);
    };
    viewport.addEventListener('scroll', syncFromTable, options);
    bar.addEventListener('scroll', () => {
        if (!bar.hidden && viewport.scrollLeft !== bar.scrollLeft) viewport.scrollLeft = bar.scrollLeft;
    }, options);
    window.addEventListener('scroll', schedule, { ...options, capture: true });
    window.addEventListener('resize', schedule, options);
    const observer = new ResizeObserver(schedule);
    observer.observe(viewport);
    observer.observe(table);
    bindings.set(bar, () => {
        controller.abort();
        observer.disconnect();
        cancelAnimationFrame(frame);
    });
    refresh();
    return true;
}

export function detach(bar) {
    bindings.get(bar)?.();
    bindings.delete(bar);
}
