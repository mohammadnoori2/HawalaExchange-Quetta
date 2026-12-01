// Per-account preferences come from the authenticated endpoint, never a shared browser key.
(() => {
    const fonts = { vazirmatn: 'AppearanceVazirmatn, Tahoma, sans-serif', tahoma: 'Tahoma, sans-serif', arial: 'Arial, Tahoma, sans-serif' };
    const scales = { small: .9, normal: 1, large: 1.15, xlarge: 1.3 };
    const defaults = { font: 'vazirmatn', size: 'normal' };
    const excluded = '.hawala-receipt,[data-no-appearance],svg,.bi,script,style,iframe,canvas';
    let saved = { ...defaults }, current = { ...defaults }, csrf = null, loaded = false, saving = false, timer, printing = false, hadEditor = false;
    const originals = new Map();
    const scrollRegions = new Map();
    function updateScrollRegions() {
        const candidates = document.querySelectorAll('.table-scroll-wrapper,.table-responsive,.table-card-body,.statement-table-wrap,.report-table-wrapper');
        const wide = [...candidates].filter(node => !node.closest(excluded) && node.clientWidth > 0 && node.scrollWidth > node.clientWidth + 1);
        for (const [node, attributes] of scrollRegions) {
            if (wide.includes(node) && node.isConnected) continue;
            for (const [name, value] of Object.entries(attributes)) {
                if (value === null) node.removeAttribute(name);
                else node.setAttribute(name, value);
            }
            node.removeAttribute('data-appearance-scroll');
            scrollRegions.delete(node);
        }
        for (const node of wide) {
            if (scrollRegions.has(node)) continue;
            scrollRegions.set(node, Object.fromEntries(['tabindex','role','aria-label'].map(name => [name, node.getAttribute(name)])));
            if (!node.hasAttribute('tabindex')) node.tabIndex = 0;
            if (!node.hasAttribute('role')) node.setAttribute('role', 'region');
            if (!node.hasAttribute('aria-label')) node.setAttribute('aria-label', 'جدول؛ برای پیمایش افقی از کلیدهای چپ و راست استفاده کنید');
            node.setAttribute('data-appearance-scroll', '');
        }
    }
    const valid = p => p && Object.hasOwn(fonts, p.font) && Object.hasOwn(scales, p.size);
    function restoreSizes() {
        for (const [node, original] of originals) {
            if (node.isConnected) {
                if (original.value) node.style.setProperty('font-size', original.value, original.priority);
                else node.style.removeProperty('font-size');
            }
        }
        originals.clear();
    }
    function resizeText() {
        if (printing) return;
        // Legacy buttons transition "all", including font-size. Restoring their inline
        // size without first disabling transitions leaves getComputedStyle reading an
        // interpolated enlarged value, which compounds on every selection-summary render.
        // Measure the unscaled CSS with transitions suspended, then commit the final
        // size before enabling visual transitions again. No frame shows the baseline.
        document.body.setAttribute('data-appearance-measuring', '');
        try {
            // Commit transition:none before restoring the baseline styles.
            void document.body.offsetWidth;
            restoreSizes();
            if (scales[current.size] !== 1) {
                const measurements = [];
                document.querySelectorAll('.app-shell *, .modal *, .appearance-settings *').forEach(node => {
                    if (!(node instanceof HTMLElement) || node.closest(excluded)) return;
                    if (!node.matches('input,select,textarea,button') && ![...node.childNodes].some(n => n.nodeType === Node.TEXT_NODE && n.textContent.trim())) return;
                    const size = parseFloat(getComputedStyle(node).fontSize);
                    if (!Number.isFinite(size)) return;
                    measurements.push([node, size, node.style.getPropertyValue('font-size'), node.style.getPropertyPriority('font-size')]);
                });
                // Read first, write second: avoid one layout calculation per table cell.
                for (const [node, size, value, priority] of measurements) {
                    originals.set(node, { value, priority });
                    node.style.setProperty('font-size', `${size * scales[current.size]}px`, 'important');
                }
            }
            // Commit final sizes while transitions are still disabled. Removing the
            // measuring flag must not start another font-size transition.
            void document.body.offsetWidth;
        } finally {
            document.body.removeAttribute('data-appearance-measuring');
        }
        updateScrollRegions();
    }
    function chartFonts(chart) {
        for (const scale of Object.values(chart.options.scales || {})) {
            if (scale.ticks) scale.ticks.font = { ...scale.ticks.font, family: fonts[current.font], size: 11 * scales[current.size] };
        }
        for (const key of ['legend', 'tooltip']) {
            const plugin = chart.options.plugins?.[key];
            if (plugin?.labels) plugin.labels.font = { ...plugin.labels.font, family: fonts[current.font], size: 12 * scales[current.size] };
            if (key === 'tooltip' && plugin) {
                plugin.titleFont = { family: fonts[current.font], size: 12 * scales[current.size] };
                plugin.bodyFont = { family: fonts[current.font], size: 12 * scales[current.size] };
            }
        }
    }
    function updateCharts() {
        if (!window.Chart) return;
        Chart.defaults.font.family = fonts[current.font];
        if (!Chart.hawalaAppearanceRegistered) {
            Chart.register({ id: 'hawalaAppearance', beforeUpdate: chartFonts });
            Chart.hawalaAppearanceRegistered = true;
        }
        for (const chart of Object.values(Chart.instances || {})) chart.update('none');
    }
    function apply(preference) {
        current = valid(preference) ? { font: preference.font, size: preference.size } : { ...defaults };
        document.body.dataset.appearanceFont = current.font;
        document.body.dataset.appearanceSize = current.size;
        document.body.style.setProperty('--appearance-font-family', fonts[current.font]);
        resizeText();
        updateCharts();
    }
    function status(text, error = false) {
        document.querySelectorAll('[data-appearance-status]').forEach(e => { e.textContent = text; e.classList.toggle('text-danger', error); });
    }
    function syncEditors() {
        document.querySelectorAll('select[data-appearance-font]').forEach(e => { e.value = current.font; e.disabled = !loaded || saving; });
        document.querySelectorAll('select[data-appearance-size]').forEach(e => { e.value = current.size; e.disabled = !loaded || saving; });
        document.querySelectorAll('[data-appearance-save],[data-appearance-reset]').forEach(e => e.disabled = !loaded || saving);
    }
    async function load() {
        try {
            const response = await fetch('/api/appearance', { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' } });
            if (!response.ok || response.redirected) throw new Error('load');
            const value = await response.json();
            csrf = { name: value.headerName, value: value.requestToken };
            saved = valid(value) ? { font: value.font, size: value.size } : { ...defaults };
            loaded = true;
            apply(saved);
            status('تنظیمات شما بارگذاری شد.');
        } catch {
            loaded = false;
            apply(defaults);
            status('تنظیمات بارگذاری نشد؛ صفحه را تازه کنید.', true);
        }
        syncEditors();
    }
    async function save() {
        if (!loaded || saving || !csrf?.name || !csrf.value) return;
        saving = true;
        syncEditors();
        status('در حال ذخیره…');
        const submitted = { ...current };
        try {
            const response = await fetch('/api/appearance', {
                method: 'POST', credentials: 'same-origin', cache: 'no-store',
                headers: { 'Content-Type': 'application/json', [csrf.name]: csrf.value }, body: JSON.stringify(submitted)
            });
            if (!response.ok || response.redirected) throw new Error('save');
            saved = submitted;
            status('تنظیمات ظاهر برای حساب شما ذخیره شد.');
        } catch { status('ذخیره ناموفق بود؛ دوباره تلاش کنید. تنظیمات هنوز ذخیره نشده‌اند.', true); }
        finally { saving = false; syncEditors(); }
    }
    function init() {
        apply(defaults);
        if (document.body.dataset.appearanceAuthenticated === 'false') return;
        hadEditor = !!document.querySelector('[data-appearance-editor]');
        load();
        document.addEventListener('change', event => {
            if (!loaded || saving || !event.target.matches('select[data-appearance-font],select[data-appearance-size]')) return;
            const editor = event.target.closest('[data-appearance-editor]');
            apply({ font: editor.querySelector('select[data-appearance-font]').value, size: editor.querySelector('select[data-appearance-size]').value });
            status('پیش‌نمایش؛ برای نگهداری تغییرات، ذخیره تنظیمات را بزنید.');
        });
        document.addEventListener('click', event => {
            if (event.target.closest('[data-appearance-save]')) save();
            if (loaded && !saving && event.target.closest('[data-appearance-reset]')) {
                apply(defaults); syncEditors(); status('پیش‌فرض انتخاب شد؛ برای نگهداری، ذخیره تنظیمات را بزنید.');
            }
        });
        new MutationObserver(records => {
            if (!records.some(r => [...r.addedNodes].some(n => n.nodeType === Node.ELEMENT_NODE))) return;
            clearTimeout(timer);
            timer = setTimeout(() => {
                const hasEditor = !!document.querySelector('[data-appearance-editor]');
                if (hadEditor && !hasEditor) apply(saved);
                else resizeText();
                hadEditor = hasEditor;
                syncEditors();
            }, 80);
        }).observe(document.body, { childList: true, subtree: true });
        window.addEventListener('resize', () => { clearTimeout(timer); timer = setTimeout(resizeText, 180); });
        window.addEventListener('beforeprint', () => { printing = true; restoreSizes(); });
        window.addEventListener('afterprint', () => { printing = false; resizeText(); });
        // A route change discards an unsaved preview, but keeps the saved account preference.
        document.addEventListener('enhancedload', () => { apply(saved); syncEditors(); });
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init, { once: true });
    else init();
})();
