// 0.26 «انسي كل شي» (owner 30/11): the dialog keeps its words and adds one plain line — her diary goes with it.
// 0.41: it lives on «الخصوصية» now («المسح النهائي»), same ids and words; «فضّي الأرشيف» sits above it.
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.className = ''; this.textContent = ''; this.value = ''; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = c; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  fire(t) { for (const f of this.listeners[t] || []) f(); }
  focus() {}
  querySelector() { return new El('span'); }
  get classList() {
    const self = this;
    return { add: (c) => { self.className = `${self.className} ${c}`.trim(); }, contains: (c) => self.className.split(/\s+/).includes(c), toggle() {} };
  }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };
globalThis.queueMicrotask ??= (f) => f();

const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
await import('../../src/Sahar.Settings/web/js/strings/mind-memory.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/privacy.js');   // 0.41: «انسي كل شي» moved to «الخصوصية»

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const byId = (roots, id) => roots.flatMap((r) => [...walk(r)]).find((e) => e.id === id);
const texts = (roots) => roots.flatMap((r) => [...walk(r)]).map((e) => e.textContent || e.attrs?.text || '').join('\n');

test('forget: the old words stay, and one plain line says the diary goes too', async () => {
  assert.equal(strings.ar.youForgetConfirm, 'رح انسى كل شي فهمته عنك. ما في رجعة.');
  assert.equal(strings.en.youForgetConfirm, 'I’ll forget everything I understood about you. There’s no undo.');
  assert.equal(strings.ar.youForgetDiary, 'ودفتري كمان بيروح معو.');
  assert.equal(strings.en.youForgetDiary, 'My diary goes with it too.');
  assert.equal(strings.ar.youForgetWork, 'وتذكيراتي وأبحاثي، وتسجيلات صوتك والكلمات يلي تعلّمتها منها.');
  assert.equal(strings.en.youForgetWork, 'My reminders and research, the recordings of your voice, and the words I learned from them.');
  assert.match(strings.ar.eraseConfirmMind, /تسجيلات صوتك، ملفات التجارب/);   // the whole diag folder goes with «امسح كل شي عني»
  assert.match(strings.en.eraseConfirmMind, /the trial files/);
  const tx = (k) => strings.ar[k] ?? k;
  const roots = [page.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask: async () => ({ ok: false }), reload: () => {} })].flat().filter(Boolean);
  const ask = byId(roots, 'forget-ask');
  assert.ok(ask, 'the forget button');
  ask.fire('click');
  const all = texts(roots);
  assert.match(all, /رح انسى كل شي فهمته عنك/);
  assert.match(all, /ودفتري كمان بيروح معو/);
  assert.ok(byId(roots, 'forget-work'), 'the reminders and research line');   // 0.32 (owner decision 4)
  assert.match(all, /وتسجيلات صوتك والكلمات يلي تعلّمتها منها/);
});

// 2أ «المقر»: the page keeps the number of the last report he opened; both ways to forget take whatever the pages kept.
for (const id of ['forget', 'erase']) test(`${id}: nothing the pages kept on the disk stays, even when a file was busy`, async () => {
  let left = 1;
  Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: { clear: () => { left = 0; } } });
  const roots = [page.render({ S: { value: {}, caps: {} }, tx: (k) => strings.ar[k] ?? k, set: async () => ({ ok: true }), ask: async () => ({ ok: false }), reload: () => {} })].flat().filter(Boolean);
  byId(roots, `${id}-ask`).fire('click');
  assert.equal(left, 1, 'before he said yes');
  byId(roots, `${id}-yes`).fire('click');
  await new Promise((r) => setTimeout(r, 20));
  assert.equal(left, 0);
});

const you = await import('../../src/Sahar.Settings/web/js/pages/you.js');

test('forget: it is not on «عنك» any more', async () => {
  const tx = (k) => strings.ar[k] ?? k;
  const roots = (await you.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask: async () => ({ ok: false }), render: () => {} })).filter(Boolean);
  assert.ok(!byId(roots, 'forget-ask'));
});

// 0.41 «فضّي الأرشيف»: it names what goes, by kind (non-zero kinds only), before it asks; nothing to go → it says so and deletes nothing.
const tick = () => new Promise((r) => setTimeout(r, 0));
async function purgeAll(counts, done) {
  const calls = [];
  const tx = (k, v = {}) => { const s = strings.ar[k] ?? k; return typeof s === 'string' ? s.replace(/\{(\w+)\}/g, (_, n) => v[n] ?? '') : s; };
  const ask = async (type) => { calls.push(type); return type === 'mind-purge-counts' ? counts : type === 'mind-purge-all' ? done : { ok: false }; };
  const roots = [page.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask, reload: () => {} })].flat().filter(Boolean);
  byId(roots, 'purge-all-ask').fire('click');
  await tick();
  return { roots, calls };
}

test('purge-all: the confirmation names what goes, and yes empties it', async () => {
  const { roots, calls } = await purgeAll({ ok: true, items: 2, chats: 0, messages: 5, samples: 0, songs: 1 },
    { ok: true, items: 2, chats: 0, messages: 5, samples: 0, songs: 1 });
  const list = byId(roots, 'purge-all-counts').textContent;
  assert.match(list, /ذكريات ومعلومات: (2|٢)/);
  assert.match(list, /رسائل قديمة: (5|٥)/);
  assert.match(list, /أغاني: (1|١)/);
  assert.doesNotMatch(list, /محادثات|أمثلة/);
  assert.ok(!calls.includes('mind-purge-all'), 'nothing goes before «أكيد؟»');
  byId(roots, 'purge-all-yes').fire('click');
  await tick();
  assert.ok(calls.includes('mind-purge-all'));
  assert.match(byId(roots, 'purge-all-status').textContent, /مسحت/);
});

test('purge-all: an empty archive says so and asks nothing', async () => {
  const { roots, calls } = await purgeAll({ ok: true, items: 0, chats: 0, messages: 0, samples: 0, songs: 0 }, { ok: false });
  assert.ok(!byId(roots, 'purge-all-yes'));
  assert.equal(byId(roots, 'purge-all-status').textContent, strings.ar.purgeEmpty);
  assert.ok(!calls.includes('mind-purge-all'));
});

test('purge-all: an empty archive shows a closed button from the start (privacy review note 4)', async () => {
  const tx = (k) => strings.ar[k] ?? k;
  const ask = async (type) => (type === 'mind-purge-counts' ? { ok: true, items: 0, chats: 0, messages: 0, samples: 0, songs: 0 } : { ok: false });
  const roots = [page.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask, reload: () => {} })].flat().filter(Boolean);
  await tick();
  assert.equal(byId(roots, 'purge-all-ask').getAttribute('disabled'), '');
  assert.equal(byId(roots, 'purge-all-status').textContent, strings.ar.purgeEmpty);
});

test('purge-all: an archive with something in it keeps the button open', async () => {
  const tx = (k) => strings.ar[k] ?? k;
  const ask = async (type) => (type === 'mind-purge-counts' ? { ok: true, items: 1, chats: 0, messages: 0, samples: 0, songs: 0 } : { ok: false });
  const roots = [page.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask, reload: () => {} })].flat().filter(Boolean);
  await tick();
  assert.equal(byId(roots, 'purge-all-ask').getAttribute('disabled'), null);
});

test('purge-all: a failure says it could not', async () => {
  const { roots } = await purgeAll({ ok: true, items: 1, chats: 0, messages: 0, samples: 0, songs: 0 }, { ok: false, error: 'failed' });
  byId(roots, 'purge-all-yes').fire('click');
  await tick();
  assert.equal(byId(roots, 'purge-all-status').textContent, strings.ar.purgeFailed);
});

test('purge-all: busy and a partial result say so', async () => {
  let p = await purgeAll({ ok: true, items: 1, chats: 0, messages: 0, samples: 0, songs: 0 }, { ok: false, error: 'busy' });
  byId(p.roots, 'purge-all-yes').fire('click');
  await tick();
  assert.equal(byId(p.roots, 'purge-all-status').textContent, strings.ar.youPurgeBusy);
  p = await purgeAll({ ok: true, items: 1, chats: 2, messages: 0, samples: 0, songs: 0 }, { ok: false, error: 'failed', items: 0, chats: 2, messages: 0, samples: 0, songs: 0 });
  byId(p.roots, 'purge-all-yes').fire('click');
  await tick();
  assert.match(byId(p.roots, 'purge-all-status').textContent, /مسحت بس: محادثات: (2|٢)/);
});

test('purge-all: yes sends what was shown; changed meanwhile → the new counts and «أكيد؟» again', async () => {
  const sent = [];
  let counts = { ok: true, items: 1, chats: 0, messages: 0, samples: 0, songs: 0 };
  const tx = (k, v = {}) => { const s = strings.ar[k] ?? k; return typeof s === 'string' ? s.replace(/\{(\w+)\}/g, (_, n) => v[n] ?? '') : s; };
  const ask = async (type, body) => {
    if (type === 'mind-purge-counts') return counts;
    if (type === 'mind-purge-all') { sent.push(body); counts = { ok: true, items: 3, chats: 0, messages: 0, samples: 0, songs: 0 }; return { ok: false, error: 'changed' }; }
    return { ok: false };
  };
  const roots = [page.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask, reload: () => {} })].flat().filter(Boolean);
  byId(roots, 'purge-all-ask').fire('click');
  await tick();
  byId(roots, 'purge-all-yes').fire('click');
  await tick(); await tick();
  assert.deepEqual(sent[0], { items: 1, chats: 0, messages: 0, samples: 0, songs: 0 });
  assert.match(byId(roots, 'purge-all-counts').textContent, /ذكريات ومعلومات: (3|٣)/);
  assert.ok(byId(roots, 'purge-all-yes'), '«أكيد؟» again');
});
