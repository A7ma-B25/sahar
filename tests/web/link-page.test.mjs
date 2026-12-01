// 0.21 «باب Claude»: three levels with a sentence each (its own message, never a settings key), the countdown,
// «متصل هلق», the never list, and the setup block from the host (his real path) — on a tiny DOM.
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.hidden = false; this.className = ''; this.textContent = ''; this.value = ''; this.dataset = {}; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k.startsWith('data-')) this.dataset[k.slice(5)] = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  removeAttribute(k) { delete this.attrs[k]; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = [...c]; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  click() { for (const f of this.listeners.click || []) f(); }
  remove() {}
  select() {}
  get classList() { return { add: (c) => { this.className += ' ' + c; }, contains: (c) => this.className.split(' ').includes(c), toggle() {} }; }
}
globalThis.document = { createElement: (t) => new El(t), createTextNode: (t) => ({ text: t }), visibilityState: 'hidden', documentElement: { dataset: {} }, body: new El('body'), execCommand: () => false };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };

const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/claude.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const text = (e) => [...walk(e)].map((x) => x.textContent ?? x.text ?? '').join('');
const tx = (k, vars) => { let s = strings.ar[k] ?? k; for (const [a, b] of Object.entries(vars || {})) s = s.replace(`{${a}}`, b); return s; };
const CONFIG = '{\n  "mcpServers": {\n    "sahar": {\n      "command": "C:\\\\Users\\\\سامر\\\\Sahar\\\\Sahar.Link.exe"\n    }\n  }\n}';

async function draw(value, status, applied = true) {
  const asks = [];
  const S = { value: { ...value } };
  const ask = async (type, body) => {
    asks.push([type, body]);
    if (type === 'link-status') return { ok: true, engine: true, ...status };
    if (type === 'link-level') return { ok: true, applied, value: { ...S.value, linkLevel: body.level[0].toUpperCase() + body.level.slice(1) } };
    return { ok: true };
  };
  const roots = await page.render({ S, tx, ask });
  page.leave();
  return { roots, asks, S };
}

test('link page: three levels, each with its sentence; the chosen one is checked', async () => {
  const { roots } = await draw({ linkLevel: 'See' }, { connected: false, config: CONFIG });
  for (const [id, label, hint] of [['off', 'lkOff', 'lkOffHint'], ['see', 'lkSee', 'lkSeeHint'], ['try', 'lkTry', 'lkTryHint']]) {
    const row = byId(roots, `lk-level-${id}`);
    assert.ok(row, id);
    assert.match(text(row), new RegExp(tx(label)));
    assert.match(text(row), new RegExp(tx(hint).slice(0, 12)));
  }
  assert.equal(byId(roots, 'lk-level-see').getAttribute('aria-checked'), 'true');
  assert.equal(byId(roots, 'lk-level-off').getAttribute('aria-checked'), 'false');
});

test('link page: choosing a level is its own message (never «set»)', async () => {
  const { roots, asks, S } = await draw({ linkLevel: 'Off' }, { connected: false, config: CONFIG });
  byId(roots, 'lk-level-try').click();
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(asks.find((a) => a[0] === 'link-level'), ['link-level', { level: 'try' }]);
  assert.ok(!asks.some((a) => a[0] === 'set'));
  assert.equal(S.value.linkLevel, 'Try');
});

test('link page: connected, the countdown, the never list and the setup block', async () => {
  const until = new Date(Date.now() + 105 * 60000).toISOString();
  const { roots } = await draw({ linkLevel: 'Try', linkTryUntil: until }, { connected: true, config: CONFIG });
  assert.match(text(byId(roots, 'lk-live')), new RegExp(tx('lkConnected')));
  assert.match(text(byId(roots, 'lk-left')), /\u20661:45\u2069/);
  assert.equal(byId(roots, 'lk-never').children.length, 8);
  assert.equal(text(byId(roots, 'lk-json')), CONFIG);
  assert.ok(byId(roots, 'lk-copy'));
});

test('link page: off shows no state; without Sahar.Link.exe there is no copy button (hidden, not greyed)', async () => {
  const { roots } = await draw({ linkLevel: 'Off' }, { connected: false });
  assert.equal(byId(roots, 'lk-live').hidden, true);
  assert.ok(!byId(roots, 'lk-copy'));
  assert.ok(all(roots).some((e) => e.textContent === tx('lkNoExe')));
});

test('link page: countdown words', () => {
  const now = Date.parse('2026-11-29T10:00:00Z');
  assert.equal(page.left('2026-11-29T10:12:00Z', now), '12 دقيقة');
  assert.equal(page.left('2026-11-29T09:00:00Z', now), null);
  assert.equal(page.left(null, now), null);
});

test('link page: the never list names the private pages; pictures follow «اسمح بتصويرها» (0.21 review I6, M5)', async () => {
  const { roots } = await draw({ linkLevel: 'See' }, { connected: false, config: CONFIG });
  const never = text(byId(roots, 'lk-never'));
  for (const k of ['pageSahar', 'pageTools', 'pagePrayer', 'pageYou', 'pageToday']) assert.match(never, new RegExp(`«${tx(k)}»`), k);
  const cap = byId(roots, 'lk-capture');
  assert.ok(cap);
  assert.match(text(cap), new RegExp(`«${tx('swCapture')}»`));
  assert.match(text(cap), new RegExp(`«${tx('pagePrivacy')}»`));
});

test('link page: a level she did not take now is told, never shown as done (0.21 review I8)', async () => {
  const { roots } = await draw({ linkLevel: 'See' }, { connected: false, config: CONFIG }, false);
  byId(roots, 'lk-level-off').click();
  await new Promise((r) => setTimeout(r, 0));
  assert.match(text(byId(roots, 'lk-applied')), new RegExp(tx('lkNotApplied').slice(0, 10)));
  const ok = await draw({ linkLevel: 'See' }, { connected: false, config: CONFIG }, true);
  byId(ok.roots, 'lk-level-off').click();
  await new Promise((r) => setTimeout(r, 0));
  assert.equal(text(byId(ok.roots, 'lk-applied')), '');
});

test('link page (0.21.1): «ضيف سحر لـ Claude» opens her Sahar.mcpb; the drag line shows it; the manual way is folded away', async () => {
  const { roots, asks } = await draw({ linkLevel: 'See' }, { connected: false, config: CONFIG, mcpb: true });
  const add = byId(roots, 'lk-add');
  assert.ok(add);
  assert.match(add.className, /\bpri\b/);
  assert.equal(add.textContent, 'ضيف سحر لـ Claude');
  add.click();
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(asks.find((a) => a[0] === 'link-mcpb'), ['link-mcpb', { action: 'open' }]);
  assert.equal(text(byId(roots, 'lk-drag')), 'أو اسحب الملف Sahar.mcpb لـ Claude ← الإعدادات ← Extensions');
  byId(roots, 'lk-show').click();
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(asks.filter((a) => a[0] === 'link-mcpb').map((a) => a[1].action), ['open', 'show']);
  assert.equal(text(byId(roots, 'lk-dup')), 'إذا كنت ضايف سحر بالطريقة اليدوية قبل، شيلها من ملف Claude لتجنّب نسختين');
  const manual = byId(roots, 'lk-manual');
  assert.equal(manual.tagName, 'DETAILS');
  assert.ok(!('open' in manual.attrs));   // folded
  assert.match(text(manual), /طريقة يدوية/);
  assert.ok([...walk(manual)].some((e) => e.id === 'lk-json'));
  assert.ok([...walk(manual)].some((e) => e.id === 'lk-copy'));
  assert.ok(!asks.some((a) => a[0] === 'set'));   // never a write anywhere
});

test('link page (0.21.1): without Sahar.mcpb beside her there is no add button (hidden, not greyed); a failed open is said', async () => {
  const none = await draw({ linkLevel: 'See' }, { connected: false, config: CONFIG, mcpb: false });
  assert.ok(!byId(none.roots, 'lk-add'));
  assert.ok(!byId(none.roots, 'lk-show'));
  assert.ok(all(none.roots).some((e) => e.textContent === tx('lkNoMcpb')));
  const S = { value: { linkLevel: 'See' } };
  const ask = async (type) => (type === 'link-status' ? { ok: true, engine: true, config: CONFIG, mcpb: true } : { ok: false });
  const roots = await page.render({ S, tx, ask });
  page.leave();
  byId(roots, 'lk-add').click();
  await new Promise((r) => setTimeout(r, 0));
  assert.equal(text(byId(roots, 'lk-add-said')), tx('lkAddFailed'));
});

test('link page: en mirrors every new word', () => {
  for (const k of ['lkNotApplied', 'lkCapture', 'lkNeverList', 'lkAdd', 'lkDrag', 'lkShow', 'lkDup', 'lkManual', 'lkNoMcpb', 'lkAddFailed', 'lkAdded']) assert.ok(strings.en[k], k);
  assert.equal(strings.en.lkNeverList.split('|').length, strings.ar.lkNeverList.split('|').length);
});
