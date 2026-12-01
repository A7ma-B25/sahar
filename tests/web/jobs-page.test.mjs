// 0.27 «شغلي» and «هيرمز» (spec §10, §11): the jobs list with its buttons (each its own op), the kill switch (its own op,
// never «set»), the two key fields (cleared once sent, never shown back), today's budget and the last fixed check — on a tiny DOM.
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
const page = await import('../../src/Sahar.Settings/web/js/pages/jobs.js');
const { pages } = await import('../../src/Sahar.Settings/web/js/pages/registry.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const text = (e) => [...walk(e)].map((x) => x.textContent ?? x.text ?? '').join('');
const whole = (roots) => roots.map(text).join('\n');
const tx = (k, vars) => { let s = strings.ar[k] ?? k; for (const [a, b] of Object.entries(vars || {})) s = s.replace(`{${a}}`, b); return s; };
const INDIC = /[٠-٩۰-۹]/;
const sleep = () => new Promise((r) => setTimeout(r, 0));

const job = (id, state, extra = {}) => ({ id, state, brain: 'online', steps: 7, used: 9, reserved: 12, minutes: 10, confirmed: 0, options: 0, error: null, question: 'أحسن لابتوب للبرمجة؟', ...extra });
const STATUS = { ok: true, engine: true, mind: true, facts: true, enabled: true, budget: 25, used: 12, check: 'ok', keys: { online: true, local: false } };

async function draw({ jobs = [], status = STATUS, value = { hermesEnabled: true, hermesDailyBudget: 25 }, reply = {} } = {}) {
  const asks = [];
  const S = { value: { ...value } };
  const ask = async (type, body) => {
    asks.push([type, body]);
    if (reply[type]) return reply[type](body, S);
    if (type === 'jobs.list') return { ok: true, engine: true, mind: true, listed: true, jobs };
    if (type === 'hermes.status') return status;
    if (type === 'hermes.enabled') { S.value = { ...S.value, hermesEnabled: body.value }; return { ok: true, value: S.value }; }
    if (type === 'hermes.budget.set') { S.value = { ...S.value, hermesDailyBudget: body.value }; return { ok: true, value: S.value }; }
    return { ok: true };
  };
  const set = async () => { asks.push(['set']); return { ok: true }; };
  const roots = await page.render({ S, tx, ask, set, render: () => {} });
  page.leave();
  return { roots, asks, S };
}

test('registry: «شغلي» is in group 2 with the briefcase icon and its fallback', () => {
  const p = pages.find((x) => x.id === 'jobs');
  assert.ok(p);
  assert.equal(p.group, 2);
  assert.equal(p.icon, 'briefcase');
  assert.equal(p.title, 'pageJobs');
  assert.deepEqual(p.fallback, { ar: 'شغلي', en: 'My work' });
  assert.equal(p.available, true);
});

test('jobs page: every job shows its question, state, steps, requests and time, with Western digits', async () => {
  const { roots } = await draw({ jobs: [job('aaaaaaaaaaaa', 'running'), job('bbbbbbbbbbbb', 'ready', { steps: 12, used: 12, confirmed: 2, options: 3 })] });
  const row = byId(roots, 'jb-row-aaaaaaaaaaaa');
  assert.ok(row);
  assert.match(text(byId(roots, 'jb-q-aaaaaaaaaaaa')), /أحسن لابتوب للبرمجة؟/);
  assert.equal(text(byId(roots, 'jb-state-aaaaaaaaaaaa')), tx('jbState_running'));
  assert.match(text(byId(roots, 'jb-steps-aaaaaaaaaaaa')), /7/);
  assert.match(text(byId(roots, 'jb-req-aaaaaaaaaaaa')), /9/);
  assert.match(text(byId(roots, 'jb-time-aaaaaaaaaaaa')), /10/);
  assert.equal(text(byId(roots, 'jb-state-bbbbbbbbbbbb')), tx('jbState_ready'));
  assert.doesNotMatch(whole(roots), INDIC);
});

test('jobs page: a question he asked in Arabic digits is shown with Western digits', async () => {
  const { roots } = await draw({ jobs: [job('aaaaaaaaaaaa', 'running', { question: 'بـ ٣٠٠ دولار' })] });
  assert.match(text(byId(roots, 'jb-q-aaaaaaaaaaaa')), /300/);
  assert.doesNotMatch(whole(roots), INDIC);
});

test('jobs page: no jobs says so', async () => {
  const { roots } = await draw({ jobs: [] });
  assert.equal(text(byId(roots, 'jb-empty')), tx('jbEmpty'));
});

test('jobs page: «وقّف» and «اكتب يلي عندك» and «افتح النتيجة» send their own ops with the job id (as «job»: «id» is the request own)', async () => {
  const { roots, asks } = await draw({ jobs: [job('aaaaaaaaaaaa', 'running'), job('bbbbbbbbbbbb', 'ready')] });
  assert.equal(text(byId(roots, 'jb-stop-aaaaaaaaaaaa')), 'وقّف');
  assert.equal(text(byId(roots, 'jb-finish-aaaaaaaaaaaa')), 'اكتب يلي عندك');
  assert.equal(text(byId(roots, 'jb-open-bbbbbbbbbbbb')), 'افتح النتيجة');
  await byId(roots, 'jb-stop-aaaaaaaaaaaa').click();
  await byId(roots, 'jb-finish-aaaaaaaaaaaa').click();
  await byId(roots, 'jb-open-bbbbbbbbbbbb').click();
  assert.deepEqual(asks.filter((a) => a[0].startsWith('jobs.') && a[0] !== 'jobs.list'),
    [['jobs.stop', { job: 'aaaaaaaaaaaa' }], ['jobs.finish', { job: 'aaaaaaaaaaaa' }], ['jobs.open', { job: 'bbbbbbbbbbbb' }]]);
  assert.ok(!asks.some((a) => a[0] === 'set'));
});

test('jobs page: only the buttons that mean something for the state', async () => {
  const states = ['queued', 'running', 'verifying', 'ready', 'decided', 'failed', 'stopped', 'paused-quota'];
  const { roots } = await draw({ jobs: states.map((s, i) => job(String(i).repeat(12), s)) });
  const has = (i, k) => !!byId(roots, `jb-${k}-${String(i).repeat(12)}`);
  const buttons = (i) => ['stop', 'finish', 'open'].filter((k) => has(i, k));
  assert.deepEqual(buttons(0), ['stop']);                 // queued
  assert.deepEqual(buttons(1), ['stop', 'finish']);       // running
  assert.deepEqual(buttons(2), ['stop']);                 // verifying
  assert.deepEqual(buttons(3), ['open']);                 // ready
  assert.deepEqual(buttons(4), ['open']);                 // decided
  assert.deepEqual(buttons(5), ['open']);                 // failed (its card holds «فشلت لأنو…»)
  assert.deepEqual(buttons(6), []);                       // stopped
  assert.deepEqual(buttons(7), ['stop', 'open']);         // paused-quota (the «بكرا؟» card)
});

test('jobs page: a failed job names its code in her words, never Hermes text', async () => {
  const { roots } = await draw({ jobs: [job('aaaaaaaaaaaa', 'failed', { error: 'key-bad' })] });
  assert.equal(text(byId(roots, 'jb-why-aaaaaaaaaaaa')), tx('hmCheck_key-bad'));
});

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

test('hermes: today\'s budget (used / total) and the last fixed check', async () => {
  const { roots } = await draw();
  assert.match(text(byId(roots, 'hm-today')), /12/);
  assert.match(text(byId(roots, 'hm-today')), /25/);
  assert.match(text(byId(roots, 'hm-check')), /✔/);
  const bad = await draw({ status: { ...STATUS, check: 'key-bad' } });
  assert.equal(text(byId(bad.roots, 'hm-check')), tx('hmCheck_key-bad'));
  const none = await draw({ status: { ...STATUS, check: null } });
  assert.equal(text(byId(none.roots, 'hm-check')), tx('hmCheck_none'));
  assert.doesNotMatch(whole(bad.roots), INDIC);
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
  const { roots } = await draw({ status: { ok: true, engine: false, enabled: true, budget: 25, used: 0, check: null, keys: { online: false, local: false } } });
  assert.ok(byId(roots, 'hm-switch'));
  assert.equal(text(byId(roots, 'hm-engine-off')), tx('hmEngineOff'));
});

test('jobs strings: ar and en mirror each other, no Arabic-Indic digits', async () => {
  const ar = Object.keys(strings.ar).filter((k) => /^(jb|hm)|^pageJobs$/.test(k)).sort();
  const en = Object.keys(strings.en).filter((k) => /^(jb|hm)|^pageJobs$/.test(k)).sort();
  assert.ok(ar.length > 20);
  assert.deepEqual(ar, en);
  for (const k of ar) { assert.doesNotMatch(strings.ar[k], INDIC, k); assert.doesNotMatch(strings.en[k], INDIC, k); }
});

test('mind asleep: no list means «unknown», never «no jobs»', async () => {
  const { roots } = await draw({ reply: { 'jobs.list': () => ({ ok: true, engine: true, mind: false, jobs: [] }) } });
  assert.equal(text(byId(roots, 'jb-mind-off')), tx('jbMindOff'));
  assert.equal(byId(roots, 'jb-empty'), undefined);
});

test('mind asleep: no check, no budget numbers — one neutral line — but the keys (read from the box) are still shown', async () => {
  const { roots } = await draw({ status: { ok: true, engine: true, mind: false, enabled: true, budget: 25, used: null, check: null, keys: { online: true, local: false } } });
  assert.equal(text(byId(roots, 'hm-mind-off')), tx('jbMindOff'));
  assert.equal(text(byId(roots, 'hm-today')), '');
  assert.equal(text(byId(roots, 'hm-check')), '');
  assert.equal(text(byId(roots, 'hm-keystate-online')), tx('hmKeySaved'));
  assert.equal(text(byId(roots, 'hm-keystate-local')), tx('hmKeyNone'));
});

test('hermes: a budget the Mind does not know is not shown as 0', async () => {
  const { roots } = await draw({ status: { ...STATUS, used: null } });
  assert.equal(text(byId(roots, 'hm-today')), '');
  assert.match(text(byId(roots, 'hm-check')), /✔/);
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

test('hermes: the status is asked once on open (not by every poll); jobs.list asks her Mind to resend once', async () => {
  const { asks } = await draw();
  assert.equal(asks.filter((a) => a[0] === 'hermes.status').length, 1);
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.list'), [['jobs.list', { refresh: 'true' }]]);
});

const turn = () => new Promise((r) => setImmediate(r));

async function live(script) {
  // the page with its poll running on a fake clock (the window is «visible»)
  document.visibilityState = 'visible';
  mock.timers.enable({ apis: ['setInterval', 'setTimeout'] });
  const asks = [];
  const state = { jobs: { ok: true, engine: true, mind: false, listed: false, jobs: [] }, status: { ...STATUS, mind: false, facts: false, check: null, used: null } };
  const ask = async (type, body) => { asks.push([type, body]); return type === 'jobs.list' ? state.jobs : type === 'hermes.status' ? state.status : { ok: true }; };
  const S = { value: { hermesEnabled: true, hermesDailyBudget: 25 } };
  const roots = await page.render({ S, tx, ask, set: async () => ({ ok: true }), render: () => {} });
  try { await script({ roots, asks, state, tick: async (ms) => { mock.timers.tick(ms); for (let i = 0; i < 6; i++) await turn(); } }); }
  finally { page.leave(); mock.timers.reset(); document.visibilityState = 'hidden'; }
}

test('mind wakes while the page is open: the list is asked again with refresh, and «loading» shows until the list answer arrives', () => live(async ({ roots, asks, state, tick }) => {
  assert.ok(byId(roots, 'jb-mind-off'));
  state.jobs = { ok: true, engine: true, mind: true, listed: false, jobs: [] };
  await tick(3000);
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.list').at(-1), ['jobs.list', { refresh: 'true' }]);
  assert.equal(byId(roots, 'jb-empty'), undefined);
  assert.equal(text(byId(roots, 'jb-loading') ?? byId(page_list(roots), 'jb-loading')), tx('jbLoading'));
  state.jobs = { ok: true, engine: true, mind: true, listed: true, jobs: [] };
  await tick(3000);
  assert.equal(text(byId(roots, 'jb-empty')), tx('jbEmpty'));
}));

function page_list(roots) { return byId(roots, 'jb-list'); }

test('an empty board with her Mind up but no list answer yet is never «no research»', async () => {
  const { roots } = await draw({ reply: { 'jobs.list': () => ({ ok: true, engine: true, mind: true, listed: false, jobs: [] }) } });
  assert.equal(byId(roots, 'jb-empty'), undefined);
  assert.equal(text(byId(roots, 'jb-loading')), tx('jbLoading'));
});

test('after the Mind wakes the status is asked again once more, not left on «not checked yet»', () => live(async ({ roots, asks, state, tick }) => {
  const count = () => asks.filter((a) => a[0] === 'hermes.status').length;
  const before = count();
  state.jobs = { ok: true, engine: true, mind: true, listed: true, jobs: [] };
  state.status = { ...STATUS, mind: true, facts: false, check: null };
  await tick(3000);
  const afterFlip = count();
  assert.ok(afterFlip > before);
  assert.equal(text(byId(roots, 'hm-check')), '');   // no facts yet: unknown, blank
  state.status = { ...STATUS, facts: true, check: 'ok' };
  await tick(1500);
  assert.ok(count() > afterFlip);
  assert.match(text(byId(roots, 'hm-check')), /✔/);
}));

test('hermes: no facts from her Mind yet is blank, «not checked yet» only once facts arrived', async () => {
  const a = await draw({ status: { ...STATUS, facts: false, check: null } });
  assert.equal(text(byId(a.roots, 'hm-check')), '');
  const b = await draw({ status: { ...STATUS, facts: true, check: null } });
  assert.equal(text(byId(b.roots, 'hm-check')), tx('hmCheck_none'));
});

// ---- 0.27 Task 21 (ruling 1): «انسخ مفتاح الوصلة المحلية» ----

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
