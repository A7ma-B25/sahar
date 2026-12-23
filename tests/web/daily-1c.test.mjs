// 1ج: the settings window and the chat card in his day — a slow page never draws over the one he moved to, the page shows
// before the count beside «الصندوق», a long move of the big files is waited for, disabled buttons look disabled, and what
// he is typing on the department's card survives her next line. app.js runs here on a tiny DOM and a fake host.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.className = ''; this.text = ''; this.value = ''; this.dataset = {}; this.style = { setProperty() {} }; this.scrollTop = 0; }
  set textContent(v) { this.text = String(v); this.children = []; }
  get textContent() { return this.text + this.children.map((c) => (typeof c === 'string' ? c : c.textContent ?? '')).join(''); }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k === 'class') this.className = String(v); if (k.startsWith('data-')) this.dataset[k.slice(5)] = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  removeAttribute(k) { delete this.attrs[k]; }
  append(...c) { for (const x of c) { if (x && typeof x === 'object') x.parent = this; this.children.push(x); } }
  appendChild(c) { this.append(c); return c; }
  replaceChildren(...c) { this.children = []; this.append(...c); }
  remove() { if (this.parent) this.parent.children = this.parent.children.filter((c) => c !== this); }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  removeEventListener() {}
  querySelector() { return new El('g'); }   // her drawing's parts
  closest() { return null; }
  getBoundingClientRect() { return { left: 0, top: 0, width: 0, height: 0 }; }
  querySelectorAll() { return []; }
  contains() { return false; }
  focus() {}
  get classList() { const s = this; return { add: (...c) => { s.className += ' ' + c.join(' '); }, remove() {}, toggle() {}, contains: (c) => s.className.split(/\s+/).includes(c) }; }
}
const walk = function* (n) { if (!n || typeof n !== 'object' || !n.children) return; yield n; for (const c of n.children) yield* walk(c); };
const body = new El('body');
const byId = (id) => [...walk(body)].find((e) => e.id === id) ?? null;
globalThis.document = {
  createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ textContent: t }), getElementById: byId,
  querySelector: () => null, body, activeElement: null, visibilityState: 'hidden', documentElement: new El('html'), addEventListener() {}, removeEventListener() {},
};
globalThis.document.importNode = (n) => n;
globalThis.DOMParser = class { parseFromString() { return { documentElement: new El('svg') }; } };
globalThis.fetch = async () => ({ ok: true, text: async () => '<svg/>' });   // her picture on the first page
globalThis.requestAnimationFrame = () => 0;
globalThis.cancelAnimationFrame = () => {};
globalThis.matchMedia = () => ({ matches: false, addEventListener() {} });
globalThis.window = Object.assign(globalThis, { addEventListener() {} });

// the host: answers at once, except a held type (answered when released)
const held = new Map();   // type → [ids waiting]
const hold = (type) => held.set(type, []);
const answers = {
  get: { type: 'settings', value: {}, caps: { pages: ['sahar', 'heart', 'about', 'approvals', 'general'], version: '1' }, pairs: [] },
  approvals: { ok: true, engine: true, count: 3, items: [] },
};
let onMessage = null;
const reply = (id, type) => onMessage({ data: JSON.stringify({ id, ok: type in answers, ...answers[type], ...(answers[type]?.type ? {} : { type }) }) });
globalThis.chrome = {
  webview: {
    addEventListener: (_, f) => { onMessage = f; },
    postMessage: (raw) => { const m = JSON.parse(raw); if (m.id == null) return; if (held.has(m.type)) held.get(m.type).push(m.id); else queueMicrotask(() => reply(m.id, m.type)); },
  },
};
const release = (type) => { const ids = held.get(type); held.delete(type); for (const id of ids) reply(id, type); };
const settle = async () => { for (let i = 0; i < 20; i++) await new Promise((r) => setImmediate(r)); };
const page = () => byId('page')?.dataset.page;

hold('approvals');
const started = import('../../src/Sahar.Settings/web/js/app.js');   // not awaited: it must draw while the count is still asked
started.catch((e) => { throw e; });
await settle();

test('the first page shows before the count beside «الصندوق» (she may be slow or off)', async () => {
  assert.equal(page(), 'sahar');
  assert.equal(byId('nav-approvals-count'), null);
  release('approvals');
  await settle();
  assert.equal(byId('nav-approvals-count')?.textContent, '3');
});

test('a slow page never draws over the page he moved to', async () => {
  window.sahar.nav('general');
  await settle();
  const type = 'mind-heart';
  hold(type);
  window.sahar.nav('heart');
  await settle();
  assert.equal(held.get(type).length, 1, 'the slow page is asking');
  window.sahar.nav('about');
  await settle();
  assert.equal(page(), 'about');
  const shown = byId('page').textContent;
  release(type);
  await settle();
  assert.equal(page(), 'about');
  assert.equal(byId('page').textContent, shown, 'the late page did not replace it');
});

test('«عنك»: an open editor closes when he leaves the page, not on every redraw of it', async () => {
  const you = await import('../../src/Sahar.Settings/web/js/pages/you.js');
  assert.equal(typeof you.away, 'function');
  assert.equal(you.leave, undefined);
});

test('moving her big files waits as long as a slow disk needs', async () => {
  const { waitFor } = await import('../../src/Sahar.Settings/web/js/bridge.js');
  assert.ok(waitFor('mind-big-folder') >= 30 * 60000);
});

test('the example of the big folder is a whole path', async () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/models.js', import.meta.url), 'utf8');
  assert.ok(src.includes("placeholder: 'D:\\\\Sahar'"));
});

test('«جرّبيني» is on the model she uses only (it is the one it tries)', async () => {
  const models = await import('../../src/Sahar.Settings/web/js/pages/models.js');
  const model = (id) => ({ id, name: id, role: 'default', installed: true, origin: 'Local', ability: 'Tools', quant: 'Q4', bytes: 3e9 });
  const ask = async (type) => (type === 'mind-status' ? { ok: true, models: { active: 'a', models: [model('a'), model('b')] } } : { ok: true });
  const roots = await models.render({ tx: (k) => k, ask, render: () => {} });
  models.leave();
  const ids = roots.flatMap((r) => [...walk(r)]).map((e) => e.id);
  assert.ok(ids.includes('bench-a'));
  assert.ok(!ids.includes('bench-b'));
  assert.ok(ids.includes('use-b'));
});

test('a disabled button looks disabled', () => {
  const css = readFileSync(new URL('../../src/Sahar.Settings/web/css/app.css', import.meta.url), 'utf8');
  assert.match(css, /\.pri:disabled, \.ghost:disabled, \.dng:disabled \{[^}]*opacity: \.\d+;[^}]*cursor: default;/);
  assert.match(css, /\.pri:hover:not\(:disabled\)/);
  assert.match(css, /\.dng:hover:not\(:disabled\)/);
});

test('team card: his cursor stays in that field too', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/surfaces/chat.js', import.meta.url), 'utf8');
  assert.match(src, /String\(focused\)\.startsWith\('why-'\)/);
});

test('team card: what he typed in «شو الغلط؟» stays when the chat redraws, and goes once sent', async () => {
  const { chatView } = await import('../../src/Sahar.Settings/web/surfaces/chatviews.js');
  const { find } = await import('../../src/Sahar.Settings/web/surfaces/h.js');
  const labels = { label: 'قسم البحث', open: 'افتح', wrong: 'في غلط', why: 'شو الغلط؟', send: 'ابعت', sent: 'انبعتت', noted: 'تمام' };
  const model = (run) => ({ kind: 'chat', view: 'thread', labels: {}, brain: {}, empty: { starters: [] }, list: { sections: [] },
    days: [{ label: 'اليوم', groups: [{ who: 'her', time: '10:00', msgs: [{ id: 'm3', kind: 'team', text: 'خلص', team: { run, msg: 'm3', whyMax: 300, wrong: true, summary: [], labels } }] }] }] });
  const events = [];
  const draw = (run) => chatView(model(run), {}, (k, v) => events.push([k, v]));
  const input = (t) => find(t, (n) => n.tag === 'input' && n.attrs['data-id'] === 'why-m3');
  input(draw('one')).attrs.on.input({ target: { value: 'السعر غلط' } });
  const again = draw('one');
  assert.equal(input(again).attrs.value, 'السعر غلط');
  assert.equal(input(draw('two')).attrs.value, '', 'another report keeps nothing of it');
  find(again, (n) => n.attrs['data-id'] === 'send-m3').attrs.on.click();
  assert.deepEqual(events, [['team', 'm3:why:السعر غلط']]);
  assert.equal(input(draw('one')).attrs.value, '');
});
