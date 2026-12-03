const observers = new WeakMap();

export function disconnect(element) {
    if (!element) return;
    observers.get(element)?.disconnect();
    observers.delete(element);
}

export function observe(element, dotnet, enabled) {
    disconnect(element);
    if (!element || !enabled || typeof IntersectionObserver === 'undefined') return;
    const observer = new IntersectionObserver(entries => {
        if (observers.get(element) !== observer || !entries.some(entry => entry.isIntersecting)) return;
        disconnect(element);
        dotnet.invokeMethodAsync('LoadVisiblePage').catch(() => {});
    }, { rootMargin: '0px 0px 1000px 0px' });
    observers.set(element, observer);
    observer.observe(element);
}
