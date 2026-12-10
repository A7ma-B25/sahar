// 0.27 «هيرمز» (spec §10, §11; final fix wave S1, I2): Hermes' settings as one section (js/hermes-ui.js) on «العقل أونلاين» —
// the kill switch (its own op, never «set»), the two key fields (cleared once sent, never shown back), the relay copy, today's
// budget, and the last fixed check PER PROFILE with «افحص هلق» — on a tiny DOM.
import { test, mock } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.hidden = false; this.className = ''; this.textContent = ''; this.value = ''; this.dataset = {}; this.disabled = false; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k.startsWith('data-')) this.dataset[k.slice(5)] = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  removeAttribute(k) { delete this.attrs[k]; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = [...c]; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  async fire(t) { for (const f of this.listeners[t] || []) await f(); }
  click() { return this.fire('click'); }
  remove() {}
  select() {}
  focus() {}
  get classList() { return { add: (c) => { this.className += ' ' + c; }, contains: (c) => this.className.split(' ').includes(c), toggle() {} }; }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} }, body: new El('body') };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };

const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const hermes = await import('../../src/Sahar.Settings/web/js/hermes-ui.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const text = (e) => [...walk(e)].map((x) => x.textContent ?? x.text ?? '').join('');
const whole = (roots) => roots.map(text).join('\n');
const tx = (k, vars) => { let s = strings.ar[k] ?? k; for (const [a, b] of Object.entries(vars || {})) s = s.replace(`{${a}}`, b); return s; };
const INDIC = /[٠-٩۰-۹]/;
const turn = () => new Promise((r) => setImmediate(r));

const STATUS = { ok: true, engine: true, mind: true, facts: true, enabled: true, budget: 25, used: 12, checks: { online: 'ok', local: null }, keys: { online: true, local: false } };

async function draw({ status = STATUS, value = { hermesEnabled: true, hermesDailyBudget: 25 }, reply = {}, caps = { pages: ['online', 'jobs'] } } = {}) {
  const asks = [];
  const reloads = [];
  const S = { value: { ...value }, caps };
  const ask = async (type, body) => {
    asks.push([type, body]);
    if (reply[type]) return reply[type](body, S);
    if (type === 'hermes.status') return status;
    if (type === 'hermes.enabled') { S.value = { ...S.value, hermesEnabled: body.value }; return { ok: true, value: S.value }; }
    if (type === 'hermes.budget.set') { S.value = { ...S.value, hermesDailyBudget: body.value }; return { ok: true, value: S.value }; }
    return { ok: true };
  };
  const roots = await hermes.hermesSection({ S, tx, ask, reload: () => reloads.push(1) });
  await new Promise((r) => setTimeout(r, 5));   // the sidebar ask is deferred past the draw
  hermes.hermesLeave();
  return { roots, asks, S, reloads };
}

/** The section with its poll running on a fake clock (the window is «visible»). */
async function live(script, start = { ...STATUS, mind: false, facts: false, checks: { online: null, local: null }, used: null }) {
  document.visibilityState = 'visible';
  mock.timers.enable({ apis: ['setInterval', 'setTimeout'] });
  const asks = [];
  const state = { status: start };
  const ask = async (type, body) => { asks.push([type, body]); return type === 'hermes.status' ? state.status : { ok: true }; };
  const S = { value: { hermesEnabled: true, hermesDailyBudget: 25 }, caps: { pages: ['online', 'jobs'] } };
  const roots = await hermes.hermesSection({ S, tx, ask, reload: () => {} });
  try { await script({ roots, asks, state, tick: async (ms) => { mock.timers.tick(ms); for (let i = 0; i < 6; i++) await turn(); } }); }
  finally { hermes.hermesLeave(); mock.timers.reset(); document.visibilityState = 'hidden'; }
}

test('hermes: the switch is its own op (never «set») and shows the state', async () => {
  const { roots, asks } = await draw();
  const sw = byId(roots, 'hm-switch');
  assert.equal(sw.getAttribute('aria-checked'), 'true');
  await sw.click();
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.enabled'), ['hermes.enabled', { value: false }]);
  assert.ok(!asks.some((a) => a[0] === 'set'));
});

test('hermes: the switch off at load is shown off', async () => {
  const { roots } = await draw({ status: { ...STATUS, enabled: false }, value: { hermesEnabled: false, hermesDailyBudget: 25 } });
  assert.equal(byId(roots, 'hm-switch').getAttribute('aria-checked'), 'false');
});

test('hermes: a key field is cleared after save, sends its own profile, and the key is never shown', async () => {
  const { roots, asks } = await draw();
  const box = byId(roots, 'hm-key-online');
  assert.equal(box.getAttribute('type'), 'password');
  box.value = '  SECRET-KEY-123  ';
  await byId(roots, 'hm-save-online').click();
  assert.equal(box.value, '');
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.key.set'), ['hermes.key.set', { profile: 'online', key: 'SECRET-KEY-123' }]);
  assert.doesNotMatch(whole(roots), /SECRET-KEY-123/);
  const local = byId(roots, 'hm-key-local');
  local.value = 'LOCAL-KEY';
  await byId(roots, 'hm-save-local').click();
  assert.equal(local.value, '');
  assert.deepEqual(asks.filter((a) => a[0] === 'hermes.key.set').at(-1), ['hermes.key.set', { profile: 'local', key: 'LOCAL-KEY' }]);
});

test('hermes: an empty key field sends nothing; a refused key says so without echoing it', async () => {
  const { roots, asks } = await draw({ reply: { 'hermes.key.set': () => ({ ok: false, error: 'bad-key' }) } });
  await byId(roots, 'hm-save-online').click();
  assert.ok(!asks.some((a) => a[0] === 'hermes.key.set'));
  byId(roots, 'hm-key-online').value = 'BAD KEY';
  await byId(roots, 'hm-save-online').click();
  assert.equal(text(byId(roots, 'hm-result-online')), tx('hmKeyBad'));
  assert.equal(byId(roots, 'hm-key-online').value, '');
  assert.doesNotMatch(whole(roots), /BAD KEY/);
});

test('hermes: yes/no per profile only', async () => {
  const { roots } = await draw();
  assert.equal(text(byId(roots, 'hm-keystate-online')), tx('hmKeySaved'));
  assert.equal(text(byId(roots, 'hm-keystate-local')), tx('hmKeyNone'));
});

test('hermes: the budget is its own op, 5 to 50 by the field; a refused one goes back', async () => {
  const { roots, asks } = await draw();
  const box = byId(roots, 'hm-budget');
  box.value = '30';
  await box.fire('change');
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.budget.set'), ['hermes.budget.set', { value: 30 }]);
  const refused = await draw({ reply: { 'hermes.budget.set': () => ({ ok: false, error: 'bad-value' }) } });
  const b2 = byId(refused.roots, 'hm-budget');
  b2.value = '51';
  await b2.fire('change');
  assert.equal(b2.value, '25');
  assert.equal(text(byId(refused.roots, 'hm-budget-note')), tx('hmBudgetBad'));
});

test('hermes: the engine off is said, never an empty page', async () => {
  const { roots } = await draw({ status: { ok: true, engine: false, enabled: true, budget: 25, used: 0, checks: { online: null, local: null }, keys: { online: false, local: false } } });
  assert.ok(byId(roots, 'hm-switch'));
  assert.equal(text(byId(roots, 'hm-engine-off')), tx('hmEngineOff'));
});

test('hermes: a budget the Mind does not know is not shown as 0', async () => {
  const { roots } = await draw({ status: { ...STATUS, used: null } });
  assert.equal(text(byId(roots, 'hm-today')), '');
  assert.match(text(byId(roots, 'hm-check-online')), /✔/);
});

test('hermes: unknown keys (the box unreadable) say nothing, not «no key»', async () => {
  const { roots } = await draw({ status: { ...STATUS, keys: null } });
  assert.equal(text(byId(roots, 'hm-keystate-online')), '');
});

test('hermes: a sent key says «انبعت», and «انحفظ» only once the status shows the key', async () => {
  const { roots } = await draw({ status: { ...STATUS, keys: { online: false, local: false } } });
  byId(roots, 'hm-key-online').value = 'KEY1';
  await byId(roots, 'hm-save-online').click();
  assert.equal(text(byId(roots, 'hm-result-online')), tx('hmKeySent'));
  assert.notEqual(tx('hmKeySent'), tx('hmKeyStored'));
});

test('relay copy: the button asks hermes.relay.copy with no body, and says «انتسخ» on success', async () => {
  const { roots, asks } = await draw();
  await byId(roots, 'hm-relay-copy').click();
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.relay.copy'), ['hermes.relay.copy', undefined]);
  assert.equal(text(byId(roots, 'hm-relay-result')), tx('hmRelayCopied'));
  assert.match(tx('hmRelayCopied'), /خلال دقيقة/);
});

test('relay copy: a code is said plainly, and the page never holds a key', async () => {
  for (const [error, key] of [['locked', 'hmRelayLocked'], ['no-clipboard', 'hmRelayNoClip'], ['something-new', 'hmRelayFailed'], ['engine-off', 'hmEngineOff']]) {
    const { roots } = await draw({ reply: { 'hermes.relay.copy': () => ({ ok: false, error }) } });
    await byId(roots, 'hm-relay-copy').click();
    assert.equal(text(byId(roots, 'hm-relay-result')), tx(key), error);
  }
  const { roots } = await draw({ reply: { 'hermes.relay.copy': () => ({ ok: true, key: 'LEAKED-KEY' }) } });
  await byId(roots, 'hm-relay-copy').click();
  assert.doesNotMatch(whole(roots), /LEAKED-KEY/);
});

test('relay copy: ar and en strings exist, Western digits', () => {
  for (const k of ['hmRelayCopy', 'hmRelayCopied', 'hmRelayLocked', 'hmRelayNoClip', 'hmRelayFailed', 'hmRelayNote']) {
    assert.ok(strings.ar[k], k);
    assert.ok(strings.en[k], k);
    assert.doesNotMatch(strings.ar[k], INDIC);
  }
  assert.equal(strings.ar.hmRelayCopy, 'انسخ مفتاح الوصلة المحلية');
  assert.equal(strings.en.hmRelayCopy, 'Copy the local link key');
});

test('hermes: today\'s budget (used / total) and the last fixed check per profile (I2)', async () => {
  const { roots } = await draw();
  assert.match(text(byId(roots, 'hm-today')), /12/);
  assert.match(text(byId(roots, 'hm-today')), /25/);
  assert.match(text(byId(roots, 'hm-check-online')), /✔/);
  assert.equal(text(byId(roots, 'hm-check-local')), '');   // no local key: nothing to check, never «not checked yet»
  const bad = await draw({ status: { ...STATUS, checks: { online: 'key-bad', local: 'ok' }, keys: { online: true, local: true } } });
  assert.equal(text(byId(bad.roots, 'hm-check-online')), tx('hmCheck_key-bad'));
  assert.equal(text(byId(bad.roots, 'hm-check-local')), tx('hmCheck_ok'));
  const none = await draw({ status: { ...STATUS, checks: { online: null, local: null } } });
  assert.equal(text(byId(none.roots, 'hm-check-online')), tx('hmCheck_none'));
  const odd = await draw({ status: { ...STATUS, checks: { online: 'http-500', local: null } } });
  assert.equal(text(byId(odd.roots, 'hm-check-online')), tx('hmCheck_other'));
  assert.doesNotMatch(whole(bad.roots), INDIC);
});

test('hermes: «افحص هلق» asks hermes.check (nothing else travels) and reads the result back from the status', async () => {
  const { roots, asks } = await draw();
  assert.equal(text(byId(roots, 'hm-check-now')), 'افحص هلق');
  await byId(roots, 'hm-check-now').click();
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.check'), ['hermes.check', undefined]);
  assert.equal(text(byId(roots, 'hm-check-note')), tx('hmCheckAsked'));
  const off = await draw({ reply: { 'hermes.check': () => ({ ok: false, error: 'engine-off' }) } });
  await byId(off.roots, 'hm-check-now').click();
  assert.equal(text(byId(off.roots, 'hm-check-note')), tx('hmEngineOff'));
});

test('mind asleep: no check, no budget numbers — one neutral line — but the keys (read from the box) are still shown', async () => {
  const { roots } = await draw({ status: { ok: true, engine: true, mind: false, enabled: true, budget: 25, used: null, checks: { online: null, local: null }, keys: { online: true, local: false } } });
  assert.equal(text(byId(roots, 'hm-mind-off')), tx('jbMindOff'));
  assert.equal(text(byId(roots, 'hm-today')), '');
  assert.equal(text(byId(roots, 'hm-check-online')), '');
  assert.equal(text(byId(roots, 'hm-keystate-online')), tx('hmKeySaved'));
  assert.equal(text(byId(roots, 'hm-keystate-local')), tx('hmKeyNone'));
});

test('hermes: no facts from her Mind yet is blank, «not checked yet» only once facts arrived', async () => {
  const a = await draw({ status: { ...STATUS, facts: false, checks: { online: null, local: null } } });
  assert.equal(text(byId(a.roots, 'hm-check-online')), '');
  const b = await draw({ status: { ...STATUS, facts: true, checks: { online: null, local: null } } });
  assert.equal(text(byId(b.roots, 'hm-check-online')), tx('hmCheck_none'));
});

test('hermes: the status is asked once on open, then by its own slow poll', async () => {
  const { asks } = await draw();
  assert.equal(asks.filter((a) => a[0] === 'hermes.status').length, 1);
  assert.ok(hermes.STATUS_MS >= 5000);
});

test('hermes: her Mind wakes or finishes a check while the section is open — the poll shows it', () => live(async ({ roots, asks, state, tick }) => {
  const count = () => asks.filter((a) => a[0] === 'hermes.status').length;
  const before = count();
  assert.equal(text(byId(roots, 'hm-check-online')), '');
  state.status = { ...STATUS, facts: true, checks: { online: 'ok', local: null } };
  await tick(hermes.STATUS_MS);
  assert.ok(count() > before);
  assert.match(text(byId(roots, 'hm-check-online')), /✔/);
}));

test('stored note survives the reload', () => live(async ({ roots, state, tick }) => {
  state.status = { ...STATUS, mind: true, keys: { online: false, local: false } };
  byId(roots, 'hm-key-online').value = 'KEY1';
  await byId(roots, 'hm-save-online').click();
  state.status = { ...STATUS, keys: { online: true, local: false } };
  await tick(hermes.STATUS_MS);
  assert.equal(text(byId(roots, 'hm-result-online')), tx('hmKeyStored'));
  // the app's reload redraws the section from scratch: the note must still be there
  const ask = async (type) => (type === 'hermes.status' ? state.status : { ok: true });
  const S = { value: { hermesEnabled: true, hermesDailyBudget: 25 }, caps: { pages: ['online', 'jobs'] } };
  const again = await hermes.hermesSection({ S, tx, ask, reload: () => {} });
  assert.equal(text(byId(again, 'hm-result-online')), tx('hmKeyStored'));
  assert.equal(text(byId(again, 'hm-result-local')), '');
}));

test('stored note: gone after away() then a redraw; kept when the page only redraws', () => live(async ({ roots, state, tick }) => {
  state.status = { ...STATUS, mind: true, keys: { online: false, local: false } };
  byId(roots, 'hm-key-online').value = 'KEY1';
  await byId(roots, 'hm-save-online').click();
  state.status = { ...STATUS, keys: { online: true, local: false } };
  await tick(hermes.STATUS_MS);
  const ask = async (type) => (type === 'hermes.status' ? state.status : { ok: true });
  const S = { value: { hermesEnabled: true, hermesDailyBudget: 25 }, caps: { pages: ['online', 'jobs'] } };
  assert.equal(text(byId(await hermes.hermesSection({ S, tx, ask, reload: () => {} }), 'hm-result-online')), tx('hmKeyStored'));
  hermes.hermesAway();
  assert.equal(text(byId(await hermes.hermesSection({ S, tx, ask, reload: () => {} }), 'hm-result-online')), '');
}));

test('stored note: dropped when the status shows the key gone', () => live(async ({ roots, state, tick }) => {
  state.status = { ...STATUS, mind: true, keys: { online: false, local: false } };
  byId(roots, 'hm-key-online').value = 'KEY1';
  await byId(roots, 'hm-save-online').click();
  state.status = { ...STATUS, keys: { online: true, local: false } };
  await tick(hermes.STATUS_MS);
  state.status = { ...STATUS, keys: { online: false, local: false } };
  await tick(hermes.STATUS_MS);
  state.status = { ...STATUS, keys: { online: true, local: false } };   // a key again, not sent by him this time
  const ask = async (type) => (type === 'hermes.status' ? state.status : { ok: true });
  const S = { value: { hermesEnabled: true, hermesDailyBudget: 25 }, caps: { pages: ['online', 'jobs'] } };
  assert.equal(text(byId(await hermes.hermesSection({ S, tx, ask, reload: () => {} }), 'hm-result-online')), '');
}));

test('S1: the first key shows while «شغلي» is not in the sidebar — the app is asked once to read its pages again', async () => {
  const first = await draw({ caps: { pages: ['online'] } });
  assert.equal(first.reloads.length, 1);
  const again = await draw({ caps: { pages: ['online'] } });
  assert.equal(again.reloads.length, 0);              // once per page life: never a loop
  const listed = await draw({ caps: { pages: ['online', 'jobs'] } });
  assert.equal(listed.reloads.length, 0);
});

// ---- 0.30 «بتوصلني من برا» ----
const REACH = { ok: true, engine: true, mind: true, last: 'ok', at: 1764800000 };

test('reach: off by default, its own op, says what leaves and that Telegram carries it', async () => {
  const { roots, asks } = await draw({ reply: { 'hermes.reach.status': () => ({ ...REACH, last: null, at: 0 }) } });
  const sw = byId(roots, 'hm-reach-switch');
  assert.equal(sw.getAttribute('aria-checked'), 'false');
  assert.equal(byId(roots, 'hm-reach-test').disabled, true);
  assert.match(whole(roots), /تيليغرام/);
  assert.match(whole(roots), /مو مشفّرة/);
  await sw.click();
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.reach.enabled'), ['hermes.reach.enabled', { value: true }]);
  assert.ok(!asks.some((a) => a[0] === 'set'));
  assert.equal(byId(roots, 'hm-reach-test').disabled, false);
});

test('reach: a refused switch goes back', async () => {
  const { roots } = await draw({ reply: { 'hermes.reach.status': () => REACH, 'hermes.reach.enabled': () => ({ ok: false }) } });
  await byId(roots, 'hm-reach-switch').click();
  assert.equal(byId(roots, 'hm-reach-switch').getAttribute('aria-checked'), 'false');
});

test('reach: «جرّب» sends nothing of its own and shows how it went, in words', async () => {
  const on = { hermesEnabled: true, hermesDailyBudget: 25, reachEnabled: true };
  let last = 'sending';
  const { roots, asks } = await draw({ value: on, reply: { 'hermes.reach.status': () => ({ ...REACH, last }) } });
  assert.equal(text(byId(roots, 'hm-reach-last')), tx('hmReach_sending'));
  await byId(roots, 'hm-reach-test').click();
  assert.deepEqual(asks.find((a) => a[0] === 'hermes.reach.test'), ['hermes.reach.test', undefined]);
  for (last of ['ok', 'no-hermes', 'failed', 'timeout']) {
    const d = await draw({ value: on, reply: { 'hermes.reach.status': () => ({ ...REACH, last }) } });
    assert.equal(text(byId(d.roots, 'hm-reach-last')), tx(`hmReach_${last}`));
    assert.notEqual(tx(`hmReach_${last}`), `hmReach_${last}`);
  }
});

test('reach: with her brain off it says so too', async () => {
  const { roots } = await draw({ value: { hermesEnabled: true, hermesDailyBudget: 25, reachEnabled: true, mindEnabled: false }, reply: { 'hermes.reach.status': () => REACH } });
  assert.equal(byId(roots, 'hm-reach-needs').hidden, false);
  assert.equal(byId(roots, 'hm-reach-test').disabled, true);
});

test('reach: under «محلي فقط» it says so too', async () => {
  const { roots } = await draw({ value: { hermesEnabled: true, hermesDailyBudget: 25, reachEnabled: true, mindLocalOnly: true }, reply: { 'hermes.reach.status': () => REACH } });
  assert.equal(byId(roots, 'hm-reach-needs').hidden, false);
  assert.equal(byId(roots, 'hm-reach-test').disabled, true);
});

test('reach: with Hermes off it says so', async () => {
  const { roots } = await draw({ status: { ...STATUS, enabled: false }, value: { hermesEnabled: false, hermesDailyBudget: 25, reachEnabled: true } });
  assert.equal(byId(roots, 'hm-reach-needs').hidden, false);
  assert.equal(byId(roots, 'hm-reach-test').disabled, true);
});

test('hermes: «مين أول بالبحث» offers two labels and writes researchLocalFirst through the page\'s set', async () => {
  const sets = [];
  const S = { value: { hermesEnabled: true, hermesDailyBudget: 25 }, caps: { pages: ['online', 'jobs'] } };
  const set = async (k, v) => { sets.push([k, v]); S.value = { ...S.value, [k]: v }; return { ok: true }; };
  const roots = await hermes.hermesSection({ S, tx, ask: async (t) => (t === 'hermes.status' ? STATUS : { ok: true }), reload: () => {}, set });
  hermes.hermesLeave();
  assert.equal(text(byId(roots, 'hm-first-label')), 'مين أول بالبحث');
  const online = byId(roots, 'hm-first-0'), local = byId(roots, 'hm-first-1');
  assert.equal(online.attrs.text ?? online.textContent, 'الأونلاين أول');
  assert.equal(local.attrs.text ?? local.textContent, 'العقل المحلي الكبير أول');
  assert.equal(online.getAttribute('aria-checked'), 'true');
  await local.click();
  assert.deepEqual(sets, [['researchLocalFirst', true]]);
  assert.equal(local.getAttribute('aria-checked'), 'true');
});
