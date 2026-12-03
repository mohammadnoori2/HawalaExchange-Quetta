import test from 'node:test';
import assert from 'node:assert/strict';
import { observe, disconnect } from '../../HawalaExchange.Web/wwwroot/js/hawala-scroll-loader.js';

test('scroll proximity requests one page and rearming can request the next page', () => {
    let current;
    globalThis.IntersectionObserver = class {
        constructor(callback, options) { this.callback = callback; this.options = options; current = this; }
        observe() {}
        disconnect() { this.detached = true; }
    };
    const element = {};
    let calls = 0;
    const reference = { invokeMethodAsync: async name => {
        assert.equal(name, 'LoadVisiblePage');
        calls++;
    } };
    observe(element, reference, true);
    const first = current;
    assert.equal(first.options.rootMargin, '0px 0px 1000px 0px');
    first.callback([{ isIntersecting: false }]);
    assert.equal(calls, 0);
    first.callback([{ isIntersecting: true }]);
    first.callback([{ isIntersecting: true }]);
    assert.equal(calls, 1);
    assert.equal(first.detached, true);
    observe(element, reference, true);
    current.callback([{ isIntersecting: true }]);
    assert.equal(calls, 2);
    disconnect(element);
});
