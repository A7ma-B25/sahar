// 2أ «المقر»: the page round the living island — the news every 1.5 s, her line, the still picture with the same facts as plain
// buttons, what a press does, and one island a visit however often the page is drawn again. On a tiny DOM, with a stand-in island.
import { test, mock } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.hidden = false; this.className = ''; this.textContent = ''; this.dataset = {}; this.parent = null; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k === 'hidden') this.hidden = true; if (k.startsWith('data-')) this.dataset[k.slice(5)] = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  append(...c) { for (const x of c) { if (x instanceof El) { x.remove(); x.parent = this; } this.children.push(x); } }
  prepend(...c) { for (const x of c) { x.remove(); x.parent = this; } this.children.unshift(...c); }
  replaceChildren(...c) { for (const x of this.children) if (x instanceof El) x.parent = null; this.children = []; this.append(...c); }
  remove() { if (this.parent) this.parent.children = this.parent.children.filter((x) => x !== this); this.parent = null; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  async fire(t, e = {}) { for (const f of this.listeners[t] || []) await f({ detail: 1, ...e }); }
  click(e) { return this.fire('click', e); }
  focus() { El.focused = this.id; }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (text) => ({ text }), visibilityState: 'visible', documentElement: { dataset: {} }, body: new El('body') };
const navs = [], told = [];
globalThis.window = { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: { nav: (p) => { navs.push(p); return true; } } };
globalThis.chrome = { webview: { addEventListener() {}, postMessage: (j) => told.push(JSON.parse(j)) } };   // where bridge.js tells the window
mock.timers.enable({ apis: ['setInterval'] });
const kept = new Map();   // what the page leaves on the disk
Object.defineProperty(globalThis, 'localStorage', { configurable: true, value: { getItem: (k) => kept.get(k) ?? null, setItem: (k, v) => kept.set(k, String(v)), clear: () => kept.clear() } });

const { strings, t, setLang } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/hq.js');
const { pages } = await import('../../src/Sahar.Settings/web/js/pages/registry.js');
const { ICONS } = await import('../../src/Sahar.Settings/web/js/icons.js');
const { polling } = await import('../../src/Sahar.Settings/web/js/poll.js');

const walk = function* (n) { if (!(n instanceof El)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const seen = (n) => { for (let x = n; x; x = x.parent) if (x.hidden) return false; return true; };
const text = (e) => [...walk(e)].filter(seen).map((x) => [x.textContent, ...x.children.map((c) => c.text ?? '')].join('')).filter(Boolean).join(' ');
const settle = async () => { for (let i = 0; i < 8; i++) await new Promise((r) => setImmediate(r)); };

const NAMES = ['مركّب الأبحاث', 'المؤرّخ', 'الجغرافي', 'عالم الأنثروبولوجيا', 'عالم السرد', 'عالم النفس', 'الإحصائي'];
const news = (rev, over = {}, staff = {}) => ({ ok: true, rev, mind: true, dept: 'البحث', run: null, approvals: 0, ...over,
  staff: NAMES.map((name, i) => ({ id: i + 1, name, line: `جملة ${name}`, leader: i === 0, state: 'rest', doing: null, job: null, ...staff[i + 1] })) });
const RUN = { id: 'abcdef012345', q: 'أحسن تلسكوب للمبتدئين؟', state: 'working', report: false };

/** One visit: `says` answers `hq`; the stand-in island keeps what it was told and lets the test press on it. */
function visit({ says = () => news(1), reduced = false, open = null, answers = {} } = {}) {
  const v = { asks: [], islands: [], reduced, says, answers, roots: null };
  const ask = async (type, body) => { v.asks.push([type, body]); if (type === 'hq') return v.says(body); return v.answers[type] ?? { ok: true }; };
  const parts = {
    island: async () => ({ file: 'research.glb', still: 'research.jpg' }),
    open: open ?? (async (host, island, o) => { const me = { host, o, told: [], closed: 0, homes: 0, tell: (n) => me.told.push(n), close: () => { me.closed++; }, home: () => { me.homes++; }, numbers: () => ({ frames: 900, p95: 7, calls: 80, triangles: 390000 }) }; v.islands.push(me); return me; }),
  };
  v.draw = async () => { page.leave(); v.roots = await page.render({ S: { value: {} }, tx: t, ask, set: async () => ({ ok: true }), reduced: () => v.reduced, render: () => {}, parts }); await settle(); return v; };
  v.poll = async (n = 1) => { for (let i = 0; i < n; i++) { mock.timers.tick(1500); await settle(); } };
  v.id = (id) => all(v.roots).find((e) => e.id === id);
  v.line = () => text(v.id('hq-line'));
  v.mode = () => v.id('hq').dataset.mode;
  v.leave = () => { page.away(); page.leave(); };
  return v;
}
const opened = async (o) => { setLang('ar'); told.length = 0; navs.length = 0; const v = await visit(o).draw(); return v; };

test('registry: «المقر» stands after «شغلي», with an icon and both names', () => {
  const i = pages.findIndex((p) => p.id === 'hq');
  assert.equal(pages[i - 1].id, 'jobs');
  assert.deepEqual([pages[i].group, pages[i].available, pages[i].title], [2, true, 'pageHq']);
  assert.deepEqual(pages[i].fallback, { ar: 'المقر', en: 'Headquarters' });
  assert.ok(ICONS[pages[i].icon]?.length > 50);
});

test('words: every state and step has its word in both languages; the approved ones are word for word', () => {
  for (const l of ['ar', 'en']) for (const k of ['hqSt_rest', 'hqSt_wait', 'hqSt_done', 'hqDo_work', 'hqDo_plan', 'hqDo_search', 'hqDo_read', 'hqDo_check', 'hqDo_write'])
    assert.ok(strings[l][k]?.length > 2, `${l}.${k}`);
  assert.deepEqual(['hqDo_search', 'hqDo_read', 'hqDo_write', 'hqSt_wait'].map((k) => strings.ar[k]), ['عم يدوّر', 'عم يقرا', 'عم يكتب', 'ناطر دورو']);
  assert.equal(strings.ar.hqBack, 'المنظر الأول');
});

test('news: asked at once, then every 1.5 s with the last number; «same» changes nothing; the island gets each change', async () => {
  const v = await opened();
  assert.deepEqual(v.asks, [['hq', { since: 0 }]]);
  v.says = () => ({ ok: true, rev: 1, same: true });
  await v.poll(2);
  assert.deepEqual(v.asks.slice(1), [['hq', { since: 1 }], ['hq', { since: 1 }]]);
  assert.equal(v.line(), strings.ar.hqIdle);
  v.says = () => news(2, { run: RUN }, { 2: { state: 'work', doing: 'search' } });
  await v.poll();
  assert.equal(v.line(), RUN.q);
  assert.equal(v.islands[0].told.at(-1).rev, 2);
  v.leave();
  assert.equal(polling(), 0);
  await v.poll(3);
  assert.equal(v.asks.length, 4, 'it still asks after he left');
});

test('her line: asleep, nothing to do, his question; a late answer keeps what is shown, no answer for long says so — and back by itself', async () => {
  const v = await opened({ says: () => news(1, { mind: false, run: RUN }) });
  assert.equal(v.line(), strings.ar.hqAsleep);          // the last request is still in the news: asleep, nobody works on it
  v.says = () => news(2, { run: { ...RUN, state: 'done', report: true } }); await v.poll();
  assert.equal(v.line(), strings.ar.hqIdle);            // it is over: the question is not «now»
  v.says = () => news(3, { run: { ...RUN, q: 'امتحان القسم' } }, { 1: { state: 'wait' } }); await v.poll();
  assert.equal(v.line(), 'امتحان القسم');
  v.says = () => ({ ok: false, error: 'failed' }); await v.poll(3);
  assert.equal(v.line(), 'امتحان القسم', 'an engine that is late is not trouble');
  assert.equal(v.islands[0].told.at(-1).rev, 3);
  await v.poll();
  assert.equal(v.line(), strings.ar.hqNoNews);
  assert.deepEqual(v.islands[0].told.at(-1).staff, [], 'nobody is shown at work when she does not know');
  v.says = (b) => (b.since === 0 ? news(3, { run: RUN }) : { ok: true, rev: 3, same: true }); await v.poll();
  assert.equal(v.line(), RUN.q);
  v.leave();
});

test('«حركة أقل»: the still picture, never the drawing; the same facts as plain buttons', async () => {
  const v = await opened({ reduced: true, says: () => news(1, { approvals: 3, run: { ...RUN, state: 'done', report: true } }, { 2: { state: 'work', doing: 'read' }, 3: { state: 'done' } }) });
  assert.equal(v.islands.length, 0);
  assert.equal(v.mode(), 'still');
  const img = all(v.roots).find((e) => e.tagName === 'IMG');
  assert.equal(img.getAttribute('src'), 'hq/research.jpg');
  assert.ok(img.getAttribute('alt').length > 2);
  assert.ok(v.id('hq-back').hidden, 'a view button with no view');
  const list = v.id('hq-list'), buttons = all([list]).filter((e) => e.tagName === 'BUTTON' && seen(e));
  assert.equal(buttons.length, 2 + 7);
  assert.equal(text(v.id('hq-who-2')), 'المؤرّخ عم يقرا');
  assert.equal(text(v.id('hq-who-3')), 'الجغرافي خلّص');
  assert.equal(text(v.id('hq-who-4')), 'عالم الأنثروبولوجيا مرتاح');
  assert.doesNotMatch(v.roots.map(text).join(' '), /[0-9٠-٩]/, 'the page turned into a board of numbers');
  assert.equal(v.id('hq-who-2').getAttribute('aria-expanded'), 'false');
  await v.id('hq-who-2').click();                      // his sentence opens under his name
  assert.equal(v.id('hq-who-2').getAttribute('aria-expanded'), 'true');
  assert.match(text(list), /جملة المؤرّخ/);
  await v.id('hq-who-2').click();
  assert.doesNotMatch(text(list), /جملة المؤرّخ/);
  v.leave();
});

test('no 3D, or a file that is missing: the still picture and the buttons, and nothing thrown', async () => {
  const v = await opened({ open: async () => { throw new Error('no WebGL'); } });
  assert.equal(v.mode(), 'still');
  assert.equal(v.line(), strings.ar.hqIdle);
  await v.draw();
  assert.equal(v.mode(), 'still');
  v.leave();
});

test('the living island: the picture stays until its first frame; too slow or lost: back to the picture, closed, its numbers told once', async () => {
  for (const why of ['slow', 'lost']) {
    const v = await opened();
    const [i] = v.islands;
    assert.equal(v.mode(), 'coming');
    i.o.on.alive();
    assert.equal(v.mode(), 'live');
    assert.ok(!v.id('hq-back').hidden);
    await v.id('hq-back').click();
    assert.equal(i.homes, 1);
    i.o.on.stop(why);
    assert.equal(v.mode(), 'still');
    assert.equal(i.closed, 1);
    assert.deepEqual(told.filter((m) => m.type === 'hq-frames'), [{ type: 'hq-frames', frames: 900, p95: 7, calls: 80, triangles: 390000, end: why }]);
    await v.draw();                                     // the window came to the front: no second try in the same visit
    assert.equal(v.islands.length, 1);
    assert.equal(v.mode(), 'still');
    v.leave();
    assert.equal(told.filter((m) => m.type === 'hq-frames').length, 1);
  }
});

test('one island a visit: drawing the page again (every time the window comes to the front) keeps it; leaving ends it; coming back opens a new one', async () => {
  const v = await opened();
  v.islands[0].o.on.alive();
  await v.draw(); await v.draw();
  assert.equal(v.islands.length, 1);
  assert.equal(v.mode(), 'live');
  assert.ok(all(v.roots).includes(v.islands[0].host), 'the island is not in the new page');
  assert.equal(v.islands[0].closed, 0);
  assert.equal(polling(), 1);
  v.leave();
  assert.equal(v.islands[0].closed, 1);
  assert.equal(told.filter((m) => m.type === 'hq-frames').length, 1);
  assert.equal(told.at(-1).end, 'left');
  await v.draw();
  assert.equal(v.islands.length, 2);
  v.leave();
});

test('he left while it was still opening: the late island is closed at once; the window closing tells the numbers', async () => {
  let give; const late = { closed: 0, tell() {}, close() { this.closed++; }, numbers: () => ({ frames: 0, p95: 0, calls: 0, triangles: 0 }) };
  const v = await opened({ open: () => new Promise((r) => { give = () => r(late); }) });
  v.leave();
  give(); await settle();
  assert.equal(late.closed, 1);
  const w = await opened();
  w.islands[0].o.on.alive();
  await page.flush();
  assert.equal(told.filter((m) => m.type === 'hq-frames').length, 1);
  w.leave();
});

test('an answer that comes after he left is dropped: the next visit asks for everything', async () => {
  let give;
  const v = await opened({ says: () => new Promise((r) => { give = () => r(news(9, { run: RUN })); }) });
  v.leave();
  give(); await settle();
  v.says = () => news(9);
  await v.draw();
  assert.deepEqual(v.asks.at(-1), ['hq', { since: 0 }]);
  v.leave();
});

test('«حركة أقل» turned on while the island lives: it closes, the picture stays; turned off: it lives again', async () => {
  const v = await opened();
  v.islands[0].o.on.alive();
  v.reduced = true; await v.draw();
  assert.equal(v.islands[0].closed, 1);
  assert.equal(v.mode(), 'still');
  assert.ok(!all(v.roots).includes(v.islands[0].host));
  v.reduced = false; await v.draw();
  assert.equal(v.islands.length, 2);
  v.leave();
});

test('he left before the first picture: there are no numbers to tell', async () => {
  const v = await opened();
  const i = v.islands[0];
  i.numbers = () => ({ frames: 0, p95: 0, calls: 0, triangles: 0 });
  v.leave();
  assert.equal(i.closed, 1);
  assert.equal(told.filter((m) => m.type === 'hq-frames').length, 0);
});

test('presses on the island: the approvals page, the report by its own request, a member’s card that follows the news', async () => {
  const v = await opened({ says: () => news(1, { approvals: 1, run: { ...RUN, state: 'done', report: true } }, { 2: { state: 'work', doing: 'search' } }) });
  const press = async (p) => { v.islands[0].o.on.pick(p); await settle(); };
  v.islands[0].o.on.alive();
  await press({ kind: 'ask' });
  assert.deepEqual(navs, ['approvals']);
  await press({ kind: 'report' });
  assert.deepEqual(v.asks.at(-1), ['jobs.open', { job: RUN.id }]);
  assert.equal(v.line(), strings.ar.hqIdle);
  v.answers['jobs.open'] = { ok: false, error: 'no-card' };
  await press({ kind: 'report' });
  assert.equal(v.line(), strings.ar.jbOpenFailed);      // said, never swallowed
  v.says = () => ({ ok: true, rev: 1, same: true });
  await v.poll(2);
  assert.equal(v.line(), strings.ar.jbOpenFailed);
  await v.poll(4);
  assert.equal(v.line(), strings.ar.hqIdle);            // and not for ever
  assert.ok(v.id('hq-card').hidden);
  await press({ kind: 'staff', id: 2 });
  assert.equal(text(v.id('hq-card')), 'المؤرّخ جملة المؤرّخ عم يدوّر ×');
  v.says = () => news(2, {}, { 2: { state: 'work', doing: 'write' } }); await v.poll();
  assert.match(text(v.id('hq-card')), /عم يكتب/);
  await v.draw();
  assert.ok(!v.id('hq-card').hidden, 'a re-draw closed his card');
  await press(null);
  assert.ok(v.id('hq-card').hidden);
  await press({ kind: 'staff', id: 5 });
  await press({ kind: 'staff', id: 5 });                 // the same one again closes it
  assert.ok(v.id('hq-card').hidden);
  await press({ kind: 'staff', id: 5 });
  await v.id('hq-close').click();
  assert.ok(v.id('hq-card').hidden);
  v.leave();
});

test('a report once opened is quiet from then on, after a re-draw and another visit too; a newer one is not', async () => {
  kept.clear();
  const v = await opened({ says: () => news(1, { ready: RUN.id }), answers: { 'jobs.open': { ok: false, error: 'no-card' } } });
  const press = async () => { v.islands.at(-1).o.on.pick({ kind: 'report' }); await settle(); };
  const report = () => v.islands.at(-1).told.at(-1).report;
  assert.equal(report(), 'new');
  await press();
  assert.equal(report(), 'new', 'it did not open, so it still waits for him');
  assert.equal(kept.size, 0);
  v.answers['jobs.open'] = { ok: true };
  await press();
  assert.equal(report(), 'opened');
  assert.deepEqual([...kept.values()], [RUN.id], 'only the number stays, never a word of his question');
  assert.ok(seen(v.id('hq-report')), 'the plain button still opens it');
  v.leave();
  await v.draw();
  assert.equal(report(), 'opened');
  v.says = () => news(2, { ready: 'bbbbbbbbbbbb' }); await v.poll();
  assert.equal(report(), 'new');
  v.leave();
});

test('the report that is ready is its own thing: a new request does not hide it, and a press opens that one', async () => {
  kept.clear();
  const v = await opened({ says: () => news(1, { ready: 'cccccccccccc', run: RUN }, { 1: { state: 'work' } }) });
  assert.equal(v.islands[0].told.at(-1).report, 'new');
  assert.ok(seen(v.id('hq-report')));
  await v.id('hq-report').click();
  assert.deepEqual(v.asks.at(-1), ['jobs.open', { job: 'cccccccccccc' }]);
  v.says = () => news(2, { ready: null, run: { ...RUN, state: 'done', report: true } }); await v.poll();
  assert.equal(v.islands[0].told.at(-1).report, null, 'she says none is ready');
  assert.ok(!seen(v.id('hq-report')));
  v.says = () => news(3, { run: { ...RUN, state: 'done', report: true } }); await v.poll();   // an older engine: no such field
  assert.equal(v.islands[0].told.at(-1).report, 'new');
  await v.id('hq-report').click();
  assert.deepEqual(v.asks.at(-1), ['jobs.open', { job: RUN.id }]);
  v.leave();
});

test('the same presses from the keyboard list', async () => {
  const v = await opened({ says: () => news(1, { approvals: 1, run: { ...RUN, state: 'done', report: true } }) });
  await v.id('hq-ask').click();
  assert.deepEqual(navs, ['approvals']);
  await v.id('hq-report').click();
  assert.deepEqual(v.asks.at(-1), ['jobs.open', { job: RUN.id }]);
  v.says = () => news(2); await v.poll();
  assert.ok(!seen(v.id('hq-ask')) && !seen(v.id('hq-report')));
  v.leave();
});

test('the words the island shows are the page’s, in the page’s language', async () => {
  const v = await opened();
  const { words } = v.islands[0].o;
  assert.equal(words.staff({ state: 'work', doing: 'read' }), 'عم يقرا');
  assert.equal(words.staff({ state: 'rest' }), null);
  assert.deepEqual([words.ask, words.report], ['موافقة ناطرة', 'افتح التقرير']);
  setLang('en');
  assert.equal(words.staff({ state: 'work', doing: 'read' }), strings.en.hqDo_read);
  assert.equal(words.report, strings.en.hqReport);
  setLang('ar');
  v.leave();
});

test('the heavy drawing files come only when the page opens: no page of the settings loads them by itself', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/hq.js', import.meta.url), 'utf8');
  assert.doesNotMatch(src, /^import .*(scene|vendor)/m);
  const html = readFileSync(new URL('../../src/Sahar.Settings/web/index.html', import.meta.url), 'utf8');
  assert.doesNotMatch(html, /blob:|unsafe-eval|three/);           // the page's safety line stays as closed as it was
  assert.match(html, /css\/hq\.css/);
});
