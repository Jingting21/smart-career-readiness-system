// Run with node --test SmartCareer.Web.Tests/assessment-navigation.test.cjs
const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const flush = () => new Promise(resolve => setImmediate(resolve));

const source = fs.readFileSync(path.join(__dirname, '../SmartCareer.Web/wwwroot/js/assessment.js'), 'utf8');

function setup(fetch) {
    const elements = new Map();
    function element(selector) {
        if (!elements.has(selector)) elements.set(selector, {
            addEventListener(type, handler) { this[type] = handler; },
            setAttribute() {}, focus() {}
        });
        return elements.get(selector);
    }
    const form = element('form[data-auto-save="true"]');
    form.querySelector = element;
    form.action = '/Assessments/Move';
    const radio = element('input[name="response"]:checked');
    radio.name = 'response';
    radio.checked = true;
    radio.value = '4';
    const visits = [];
    const window = { ...element('window'), location: { href: '/Assessments', replace: url => visits.push(url) } };
    class FormData extends Map {
        constructor() { super([['revision', '1'], ['response', radio.value], ['__RequestVerificationToken', 'token']]); }
    }
    vm.runInNewContext(source, {
        document: { querySelector: element }, window, FormData, fetch, AbortController, setTimeout, clearTimeout
    });
    return { choices: element('fieldset'), radio, visits, retry: element('[data-retry]'), reload: element('[data-reload]') };
}

test('rapid clicks create one protected request and wait for a matching receipt', async () => {
    let resolve;
    const calls = [];
    const ui = setup((url, request) => {
        calls.push(request);
        return new Promise(done => { resolve = done; });
    });
    const event = { target: ui.radio };
    ui.choices.click(event);
    ui.choices.change(event);
    ui.choices.click(event);
    assert.equal(calls.length, 1);
    assert.equal(calls[0].body.get('command'), 'next');
    assert.equal(calls[0].body.get('__RequestVerificationToken'), 'token');
    assert.equal(ui.choices.inert, true);
    assert.equal(ui.visits.length, 0);
    resolve({ ok: true, json: async () => ({ saved: true, revision: 2 }) });
    await flush();
    assert.deepEqual(ui.visits, ['/Assessments']);
});

test('failed save retains the selection and retry can advance', async () => {
    let count = 0;
    const ui = setup(async () => ++count === 1 ? { ok: false, status: 503 }
        : { ok: true, json: async () => ({ saved: true, revision: 2 }) });
    ui.choices.change({ target: ui.radio });
    await flush();
    assert.equal(ui.radio.checked, true);
    assert.equal(ui.retry.hidden, false);
    assert.equal(ui.visits.length, 0);
    await ui.retry.click();
    assert.equal(ui.visits.length, 1);
});

test('stale revision and mismatched receipts never advance', async () => {
    for (const reply of [{ status: 409 }, { ok: true, json: async () => ({ saved: true, revision: 8 }) }]) {
        const ui = setup(async () => reply);
        ui.choices.change({ target: ui.radio });
        await flush();
        assert.equal(ui.visits.length, 0);
        assert.equal(ui.reload.hidden, false);
    }
});
