// 2هـ-2 Task 2: «الأرشيف» on «شو فهمت عنك»: what was struck is listed (never removed), with «رجّعيها».
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.className = ''; this.textContent = ''; this.value = ''; }
  set innerHTML(v) { globalThis.__html.push(v); }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = c; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  fire(t) { return Promise.all((this.listeners[t] || []).map((f) => f())); }
  focus() {}
  querySelector() { return new El('span'); }
  get classList() {
    const self = this;
    return { add: (c) => { self.className = `${self.className} ${c}`.trim(); }, contains: (c) => self.className.split(/\s+/).includes(c), toggle() {} };
  }
}
globalThis.__html = [];
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };
globalThis.queueMicrotask ??= (f) => f();

const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
await import('../../src/Sahar.Settings/web/js/strings/mind-memory.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/you.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const textOf = (e) => [...walk(e)].map((x) => x.textContent || '').join(' ');
const tx = (k, v = {}) => { const s = strings.ar[k] ?? k; return typeof s === 'string' ? s.replace(/\{(\w+)\}/g, (_, n) => v[n] ?? '') : s; };

const struck = [
  { id: 'a1', text: 'بتحب الشاي', memory: false, struckAt: '2026-03-12T10:00:00+03:00', by: 'him', rejected: false },
  { id: 'm1', text: '<img src=x onerror=alert(1)>', memory: true, struckAt: '2026-03-13T10:00:00+03:00', by: 'tidy', rejected: false },
  { id: 'a2', text: 'بتحب الجاز', memory: false, struckAt: '2026-03-14T10:00:00+03:00', by: 'days', rejected: true },
];

async function draw(archive, calls = []) {
  const roots = (await page.render({
    S: { value: { mindEpisodeDays: 30 } }, tx,
    set: async () => ({ ok: true }),
    ask: async (type, body) => { calls.push([type, body]); return type === 'mind-archive' ? archive : { ok: false }; },
    render: () => {},
  })).filter(Boolean);
  return roots;
}

test('you: archive lists struck rows', async () => {
  const roots = await draw({ ok: true, items: struck, oldSamples: 0, oldListens: 0 });
  const box = byId(roots, 'you-archive');
  assert.ok(box, 'the archive');
  const rows = all([box]).filter((e) => e.id?.startsWith('you-archive-row-'));
  assert.equal(rows.length, 3);
  const first = textOf(rows[0]);
  assert.match(first, /بتحب الشاي/);
  assert.match(first, /إنت/);
  assert.match(first, /12\/3|١٢\/٣/);
  assert.match(textOf(rows[1]), /الترتيب/);
  assert.match(textOf(rows[2]), /الأيام/);
  assert.ok(byId(roots, 'you-restore-a1'));
  assert.equal(byId(roots, 'you-restore-a1').textContent, 'رجّعيها');
  assert.equal(strings.en.youRestore, 'Bring it back');
  assert.ok(!byId(roots, 'you-archive-none'));
});

test('you: archive empty says so, and old samples and songs are counted', async () => {
  let roots = await draw({ ok: true, items: [], oldSamples: 0, oldListens: 0 });
  assert.equal(byId(roots, 'you-archive-none').textContent, 'الأرشيف فاضي.');
  assert.equal(strings.en.youArchiveNone, 'The archive is empty.');
  assert.ok(!byId(roots, 'you-archive-old'));
  roots = await draw({ ok: true, items: [], oldSamples: 4, oldListens: 2 });
  assert.match(byId(roots, 'you-archive-old').textContent, /4|٤/);
  assert.match(byId(roots, 'you-archive-old').textContent, /30|٣٠/);
  assert.match(strings.en.youArchiveOld, /\{n\} writing samples and \{m\} songs older than \{d\} days are kept\./);
  assert.match(strings.ar.youArchiveOld, /كتابتك/);
});

test('you: archive shows old chats line', async () => {
  let roots = await draw({ ok: true, items: [], oldSamples: 0, oldListens: 0 });
  assert.ok(!byId(roots, 'you-archive-old-chats'));
  roots = await draw({ ok: true, items: [], oldSamples: 0, oldListens: 0, oldChats: 3 });
  assert.match(byId(roots, 'you-archive-old-chats').textContent, /3|٣/);
  assert.match(byId(roots, 'you-archive-old-chats').textContent, /30|٣٠/);
  assert.match(strings.en.youArchiveOldChats, /\{n\} chats older than \{d\} days are kept in the archive\./);
  assert.match(strings.ar.youArchiveOldChats, /محادثات أقدم من/);
});

test('you: restore button sends mind-restore', async () => {
  const calls = [];
  const roots = await draw({ ok: true, items: struck, oldSamples: 0, oldListens: 0 }, calls);
  await byId(roots, 'you-restore-m1').fire('click');
  assert.deepEqual(calls.find(([t]) => t === 'mind-restore'), ['mind-restore', { item: 'm1' }]);
});

test('you: archive text is not html', async () => {
  globalThis.__html.length = 0;
  const roots = await draw({ ok: true, items: struck, oldSamples: 0, oldListens: 0 });
  const row = byId(roots, 'you-archive-row-1');
  assert.match(textOf(row), /<img src=x onerror=alert\(1\)>/);
  assert.equal(globalThis.__html.length, 0, 'innerHTML never used');
  assert.ok(!all(roots).some((e) => e.tagName === 'IMG'));
});

test('you: archive that could not be read is not «empty»', async () => {
  const roots = await draw({ ok: false, error: 'busy' });
  assert.ok(!byId(roots, 'you-archive-none'), 'a failure is not an empty archive');
  assert.equal(byId(roots, 'you-archive-failed').textContent, strings.ar.youFailed);   // the page's own failure line
});

// Ahmed's decision 2: a deleted conversation sits in the archive by its own title, marked «من حكينا», and comes back.
test('you: a struck chat is in the archive by its title, and restore sends its id', async () => {
  const calls = [];
  const chat = { id: 'chat:abc123', text: 'سفرة حلب <b>الصيف</b>', memory: false, chat: true, struckAt: '2026-03-15T10:00:00+03:00', by: 'him', rejected: false };
  const roots = await draw({ ok: true, items: [chat, struck[0]], oldSamples: 0, oldListens: 0 }, calls);
  const row = byId(roots, 'you-archive-row-0');
  assert.match(textOf(row), /سفرة حلب <b>الصيف<\/b>/);
  assert.match(textOf(row), /من حكينا/);
  assert.doesNotMatch(textOf(byId(roots, 'you-archive-row-1')), /من حكينا/);
  await byId(roots, 'you-restore-chat:abc123').fire('click');
  assert.deepEqual(calls.find(([t]) => t === 'mind-restore'), ['mind-restore', { item: 'chat:abc123' }]);
});

// 0.41 «امسح نهائياً»: a danger button per archive row; «أكيد؟» in place; only then mind-purge; busy and failure say so.
async function drawPurge(purge) {
  const calls = [];
  let roots;
  const redraw = async () => { roots.splice(0, roots.length, ...(await page.render(opts)).filter(Boolean)); };
  const opts = {
    S: { value: { mindEpisodeDays: 30 } }, tx, set: async () => ({ ok: true }),
    ask: async (type, body) => { calls.push([type, body]); return type === 'mind-archive' ? { ok: true, items: struck, oldSamples: 0, oldListens: 0 } : type === 'mind-purge' ? purge : { ok: false }; },
    render: () => { redraw(); },
  };
  roots = (await page.render(opts)).filter(Boolean);
  return { roots: () => roots, calls };
}
const tick = () => new Promise((r) => setTimeout(r, 0));

test('you: «امسح نهائياً» asks first, then purges that row', async () => {
  const p = await drawPurge({ ok: true, items: [] });
  const btn = byId(p.roots(), 'you-purge-a1');
  assert.ok(btn, 'a purge button on the row');
  assert.equal(btn.textContent, 'امسح نهائياً');
  assert.match(btn.className, /dng/);
  assert.ok(!p.calls.some(([t]) => t === 'mind-purge'));
  btn.fire('click');
  await tick(); await tick();
  assert.match(byId(p.roots(), 'you-purge-confirm').textContent, /وما بترجع/);
  byId(p.roots(), 'you-purge-yes').fire('click');
  await tick(); await tick();
  assert.deepEqual(p.calls.find(([t]) => t === 'mind-purge'), ['mind-purge', { item: 'a1' }]);
});

test('you: «امسح نهائياً» busy says try again later', async () => {
  const p = await drawPurge({ ok: false, error: 'busy' });
  byId(p.roots(), 'you-purge-m1').fire('click');
  await tick(); await tick();
  byId(p.roots(), 'you-purge-yes').fire('click');
  await tick(); await tick(); await tick();
  assert.equal(byId(p.roots(), 'you-purge-status').textContent, 'مشغولة هلق، جرّب بعد شوي.');
  assert.equal(strings.en.youPurge, 'Delete for good');
});
