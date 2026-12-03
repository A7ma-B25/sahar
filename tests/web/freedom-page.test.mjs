// 0.31 «استقلاليتي»: what he lets her do by herself (four kinds, his hand only), her suggestions, the fixed rules, what she decided alone.
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.className = ''; this.textContent = ''; this.style = {}; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  removeAttribute(k) { delete this.attrs[k]; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = c; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  async fire(t, e = {}) { for (const f of this.listeners[t] || []) await f(e); }
  focus() {}
  get classList() { return { add() {}, contains: () => false, toggle() {} }; }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };

const { strings, setLang, t } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/freedom.js');
const brain = await import('../../src/Sahar.Settings/web/js/pages/brain.js');
const { pages } = await import('../../src/Sahar.Settings/web/js/pages/registry.js');
const { ICONS } = await import('../../src/Sahar.Settings/web/js/icons.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const text = (roots) => all(roots).map((e) => e.textContent).join('\n');

const OWN = [
  { id: 'a', time: '9:40', day: '2026-12-03', tool: 'own.line', summary: 'حكيتلك: «صباح الخير»', source: 'self', why: 'الوقت كان مناسب', outcome: 'done', undo: false, feedback: 0 },
  { id: 'b', time: '9:10', day: '2026-12-02', tool: 'music.control', summary: 'وقّفت الموسيقى', source: 'self', why: 'بلّشت مكالمة', outcome: 'done', undo: true, feedback: 0 },
];
const VALUE = { mindSelfActions: true, mindInitiative: 'normal', mindTrustTime: 'alone', mindTrustMusic: 'ask', mindTrustPlay: 'no', mindTrustNotes: 'alone' };

async function draw({ saves = true, tab = 0, hints = [], entries = OWN, engine = true, value = VALUE, answer = {} } = {}) {
  setLang('ar');
  const asked = [], saved = []; let drawn = 0;
  const ask = async (type, args) => {
    asked.push([type, args]);
    if (answer[type]) return answer[type];
    if (type === 'mind-trust') return { ok: true, hints };
    if (type === 'mind-log') return { ok: true, engine, log: { entries, counts: { all: entries.length, asked: 0, refused: 0 } } };
    return { ok: true };
  };
  const set = async (k, v) => { saved.push([k, v]); return { ok: saves }; };
  const ctx = { S: { value }, tx: t, ask, set, render: () => { drawn++; } };
  await byId(await page.render(ctx), `own-days-${tab}`).fire('click');   // the chosen day survives a re-render
  asked.length = 0; drawn = 0;
  const roots = await page.render(ctx);
  assert.ok(roots.every(Boolean));
  return { roots, asked, saved, drawn: () => drawn };
}
const picked = (roots, id) => byId(roots, id).children.findIndex((b) => b.attrs['aria-checked'] === 'true');

test('freedom: the four kinds show what he chose, and a pick saves at once', async () => {
  const { roots, saved } = await draw();
  assert.deepEqual(['time', 'music', 'play', 'notes'].map((k) => picked(roots, `trust-${k}`)), [0, 1, 2, 0]);
  assert.deepEqual(byId(roots, 'trust-time').children.map((b) => b.textContent), ['لحالي', 'بسألك', 'لا']);
  await byId(roots, 'trust-music-2').fire('click');
  await byId(roots, 'initiative-3').fire('click');
  assert.deepEqual(saved, [['mindTrustMusic', 'no'], ['mindInitiative', 'off']]);
});

test('freedom: what could not be saved is not shown as chosen (review I2)', async () => {
  const { roots, drawn } = await draw({ saves: false });
  await byId(roots, 'trust-music-2').fire('click');
  await new Promise((r) => setTimeout(r));
  assert.equal(picked(roots, 'trust-music'), 1);
  await byId(roots, 'initiative-3').fire('click');
  await new Promise((r) => setTimeout(r));
  assert.equal(picked(roots, 'initiative'), 1);
  const master = byId(roots, 'free-self');
  await master.fire('click');
  await new Promise((r) => setTimeout(r));
  assert.equal(master.attrs['aria-checked'], 'true');
  assert.ok(byId(roots, 'own-status').textContent.length > 0);
  assert.equal(drawn(), 0);
});

test('freedom: an unknown saved value shows no lie — it falls to «لحالي» like her default', async () => {
  const { roots } = await draw({ value: { ...VALUE, mindTrustTime: undefined } });
  assert.equal(picked(roots, 'trust-time'), 0);
});

test('freedom: with the master switch off, the kinds say they wait', async () => {
  const off = await draw({ value: { ...VALUE, mindSelfActions: false } });
  assert.ok(byId(off.roots, 'trust-off').textContent.length > 0);
  const on = await draw();
  assert.equal(byId(on.roots, 'trust-off'), undefined);
});

test('freedom: a suggestion changes nothing until «إي»; «لا» is remembered', async () => {
  const hints = [{ kind: 'music', to: 'alone', count: 5 }, { kind: 'time', to: 'ask', count: 3 }];
  const { roots, saved, asked, drawn } = await draw({ hints });
  assert.match(text([byId(roots, 'hint-music')]), /5/);
  assert.notEqual(byId(roots, 'hint-time'), undefined);
  assert.deepEqual(saved, []);
  await byId(roots, 'hint-music-yes').fire('click');
  assert.deepEqual(saved, [['mindTrustMusic', 'alone']]);
  await byId(roots, 'hint-time-no').fire('click');
  assert.deepEqual(asked.at(-1), ['mind-trust-decline', { kind: 'time' }]);
  assert.equal(drawn(), 2);
});

test('freedom: a hint it does not know is not drawn; no hints, no card', async () => {
  const { roots } = await draw({ hints: [{ kind: 'money', to: 'alone', count: 9 }] });
  assert.equal(byId(roots, 'trust-hints'), undefined);
});

test('freedom: the «لا» that could not be kept says so', async () => {
  const { roots, drawn } = await draw({ hints: [{ kind: 'music', to: 'alone', count: 5 }], answer: { 'mind-trust-decline': { ok: false, error: 'busy' } } });
  await byId(roots, 'hint-music-no').fire('click');
  assert.ok(byId(roots, 'own-status').textContent.length > 0);
  assert.equal(drawn(), 0);
});

test('freedom: what she decided alone — newest first, why, undo; a word of hers is not judged', async () => {
  assert.ok((await draw()).asked.some(([a, b]) => a === 'mind-log' && b.day === 'own-today'));
  const { roots, asked } = await draw({ tab: 2 });
  assert.ok(asked.some(([a, b]) => a === 'mind-log' && b.day === 'own'));
  const words = text([byId(roots, 'own-log')]);
  assert.match(words, /حكيتلك[\s\S]*وقّفت الموسيقى/);
  assert.match(words, /لحالي: بلّشت مكالمة/);
  assert.match(words, /2026-12-02/);
  assert.ok(byId(roots, 'undo-b'));
  assert.ok(byId(roots, 'fb-up-b'));
  assert.equal(byId(roots, 'fb-up-a'), undefined);
});

test('freedom: nothing yet, and she is off: both are said', async () => {
  const { roots } = await draw({ entries: [], engine: false });
  assert.match(text([byId(roots, 'own-log')]), /لسا/);
  assert.ok(byId(roots, 'own-status').textContent.length > 0);
});

test('freedom: «عقلي» no longer has its own copy; the page is listed with an icon and both languages', async () => {
  const i = pages.findIndex((p) => p.id === 'freedom');
  assert.equal(pages[i + 1].id, 'today');
  assert.ok(ICONS[pages[i].icon]);
  assert.equal(strings.ar.pageFreedom, 'استقلاليتي');
  for (const k of Object.keys(strings.ar).filter((x) => x.startsWith('free'))) assert.ok(strings.en[k], k);
  assert.doesNotMatch(String(brain.render), /mindSelfActions|mindInitiative/);
});
