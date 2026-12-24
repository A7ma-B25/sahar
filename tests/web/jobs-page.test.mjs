// 0.27 «شغلي» (spec §10, §11): the jobs list with its buttons (each its own op) — on a tiny DOM. Final fix wave S1: «هيرمز»'s
// settings moved to «العقل أونلاين» (tests/web/hermes-section.test.mjs); this page only says where they are.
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

async function draw({ jobs = [], status = STATUS, value = { hermesEnabled: true, hermesDailyBudget: 25 }, reply = {}, caps } = {}) {
  const asks = [];
  const S = { value: { ...value }, ...(caps ? { caps } : {}) };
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

test('jobs page: an open department run (team=1) is its label and «وقّف» only — no numbers, no brain, no «اكتب يلي عندك» (final fix wave F1)', async () => {
  const run = { id: 'abcdef012345', state: 'running', brain: null, steps: 0, used: 0, reserved: 0, minutes: 0, confirmed: 0, options: 0, error: null, question: 'قسم البحث — عم يشتغل', team: 1 };
  const { roots, asks } = await draw({ jobs: [run] });
  assert.equal(text(byId(roots, 'jb-q-abcdef012345')), 'قسم البحث — عم يشتغل');
  for (const k of ['finish', 'open', 'steps', 'req', 'time']) assert.equal(byId(roots, `jb-${k}-abcdef012345`), undefined, k);
  await byId(roots, 'jb-stop-abcdef012345').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.stop'), [['jobs.stop', { job: 'abcdef012345' }]]);
});

test('jobs page: a failed job names its code in her words, never Hermes text', async () => {
  const { roots } = await draw({ jobs: [job('aaaaaaaaaaaa', 'failed', { error: 'key-bad' })] });
  assert.equal(text(byId(roots, 'jb-why-aaaaaaaaaaaa')), tx('hmCheck_key-bad'));
});

test('jobs page: «local-only», «no-brain» and «local-busy» have their own words in ar and en, on a failed and on a waiting job', async () => {
  const words = { 'local-only': ['«محلي فقط» شغّال، وناقصني عقلي الكبير', 'Local only is on, and my big brain is missing'], 'no-brain': ['بدها مفتاح أونلاين أو عقلي الكبير', 'It needs an online key or my big brain'],
    'local-busy': ['ناطرة رام', 'Waiting for memory'] };
  for (const [code, [ar, en]] of Object.entries(words)) {
    assert.equal(strings.ar[`jbErr_${code}`], ar);
    assert.equal(strings.en[`jbErr_${code}`], en);
    for (const state of ['failed', 'queued']) {
      const { roots } = await draw({ jobs: [job('aaaaaaaaaaaa', state, { error: code })] });
      assert.equal(text(byId(roots, 'jb-why-aaaaaaaaaaaa')), ar);
    }
  }
  const { roots } = await draw({ jobs: [job('aaaaaaaaaaaa', 'queued', { error: 'down' }), job('bbbbbbbbbbbb', 'queued')] });
  assert.equal(byId(roots, 'jb-why-aaaaaaaaaaaa'), undefined);   // the other waits stay as they were
  assert.equal(byId(roots, 'jb-why-bbbbbbbbbbbb'), undefined);
});

test('jobs strings: ar and en mirror each other, no Arabic-Indic digits', async () => {
  const ar = Object.keys(strings.ar).filter((k) => /^(jb|hm)|^pageJobs$/.test(k)).sort();
  const en = Object.keys(strings.en).filter((k) => /^(jb|hm)|^pageJobs$/.test(k)).sort();
  assert.ok(ar.length > 20);
  assert.deepEqual(ar, en);
  for (const k of ar) { assert.doesNotMatch(strings.ar[k], INDIC, k); assert.doesNotMatch(strings.en[k], INDIC, k); }
  for (const k of ar) assert.doesNotMatch(strings.ar[k], /ينطبق/, k);   // final fix wave F6: his Syrian, not «ينطبق»
});

test('mind asleep: no list means «unknown», never «no jobs»', async () => {
  const { roots } = await draw({ reply: { 'jobs.list': () => ({ ok: true, engine: true, mind: false, jobs: [] }) } });
  assert.equal(text(byId(roots, 'jb-mind-off')), tx('jbMindOff'));
  assert.equal(byId(roots, 'jb-empty'), undefined);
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

test('jobs page: no Hermes settings here — one line says they are on «العقل أونلاين»; the status is never asked (S1)', async () => {
  const { roots, asks } = await draw();
  assert.equal(byId(roots, 'hm-switch'), undefined);
  assert.equal(byId(roots, 'hm-key-online'), undefined);
  assert.match(whole(roots), /العقل أونلاين/);
  assert.ok(!asks.some((a) => a[0] === 'hermes.status'));
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.list'), [['jobs.list', { refresh: 'true' }]]);   // her Mind resends once on open
});

test('M1: her Mind up but its list answer lost — asked again with refresh, at most every 3rd poll, until it comes', () => live(async ({ roots, asks, state, tick }) => {
  state.jobs = { ok: true, engine: true, mind: true, listed: false, jobs: [] };
  await tick(3000);   // woke: asked again at once
  const refreshes = () => asks.filter((a) => a[0] === 'jobs.list' && a[1]?.refresh === 'true').length;
  const afterWake = refreshes();
  await tick(3000);
  await tick(3000);
  assert.equal(refreshes(), afterWake);              // not on every poll
  await tick(3000);
  assert.equal(refreshes(), afterWake + 1);          // the 3rd poll still unlisted: asked again
  assert.equal(text(byId(roots, 'jb-loading')), tx('jbLoading'));
  state.jobs = { ok: true, engine: true, mind: true, listed: true, jobs: [] };
  await tick(3000);
  assert.equal(text(byId(roots, 'jb-empty')), tx('jbEmpty'));
  await tick(9000);
  assert.equal(refreshes(), afterWake + 1);          // answered: no more asks
}));

// ---- 2د: the leaders' meeting rows and the exam button ----
const sw = (roots, key) => all(roots).find((e) => e.dataset?.key === key);

test('meeting: the switch is on and the day is Friday by default; seven Arabic day names, values 0-6', async () => {
  const { roots } = await draw();
  assert.equal(sw(roots, 'meetingOn').attrs['aria-checked'], 'true');
  const day = byId(roots, 'jb-meet-day');
  assert.equal(day.value, '5');
  const opts = day.children.map((o) => [o.attrs.value, text(o)]);
  assert.deepEqual(opts, [['0', 'الأحد'], ['1', 'الاثنين'], ['2', 'الثلاثاء'], ['3', 'الأربعاء'], ['4', 'الخميس'], ['5', 'الجمعة'], ['6', 'السبت']]);
  assert.doesNotMatch(whole(roots), INDIC);
});

test('meeting: the stored values show, the switch and the day write meetingOn / meetingDay', async () => {
  const sets = [];
  const S = { value: { meetingOn: false, meetingDay: 2 } };
  const roots = await page.render({ S, tx, ask: async (t) => (t === 'jobs.list' ? { ok: true, engine: true, mind: true, listed: true, jobs: [] } : { ok: true }), set: async (k, v) => { sets.push([k, v]); return { ok: true }; }, render: () => {} });
  page.leave();
  assert.equal(sw(roots, 'meetingOn').attrs['aria-checked'], 'false');
  assert.equal(byId(roots, 'jb-meet-day').value, '2');
  await sw(roots, 'meetingOn').click();
  assert.deepEqual(sets.at(-1), ['meetingOn', true]);
  const day = byId(roots, 'jb-meet-day');
  day.value = '6';
  await day.fire('change');
  assert.deepEqual(sets.at(-1), ['meetingDay', 6]);
});

test('exam: the button asks jobs.exam with nothing else; the note says asked, or failed', async () => {
  const { roots, asks } = await draw();
  await byId(roots, 'jb-exam').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.exam'), [['jobs.exam', undefined]]);
  assert.equal(text(byId(roots, 'jb-exam-note')), tx('jbExamAsked'));
  const bad = await draw({ reply: { 'jobs.exam': () => ({ ok: false, error: 'engine-off' }) } });
  await byId(bad.roots, 'jb-exam').click();
  assert.equal(text(byId(bad.roots, 'jb-exam-note')), tx('jbExamFailed'));
});

test('jobs: security exam button sends dept', async () => {
  const { roots, asks } = await draw();
  assert.ok(text(roots.find((r) => text(r) === tx('jbSecSection'))), 'the section «قسم الأمن» is there');
  assert.equal(text(byId(roots, 'jb-sec-exam')), tx('jbSecExam'));
  assert.equal(tx('jbSecExam'), 'امتحني قسم الأمن');
  await byId(roots, 'jb-sec-exam').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.exam'), [['jobs.exam', { dept: 'security' }]]);
  assert.equal(text(byId(roots, 'jb-sec-note')), tx('jbExamAsked'));
  // the research button is untouched: still nothing else
  await byId(roots, 'jb-exam').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.exam').at(-1), ['jobs.exam', undefined]);
  const bad = await draw({ reply: { 'jobs.exam': () => ({ ok: false, error: 'engine-off' }) } });
  await byId(bad.roots, 'jb-sec-exam').click();
  assert.equal(text(byId(bad.roots, 'jb-sec-note')), tx('jbExamFailed'));
});

test('jobs: memory exam button sends dept', async () => {
  const { roots, asks } = await draw();
  assert.ok(roots.some((r) => text(r) === tx('jbMemSection')), 'the section «قسم الذاكرة» is there');
  assert.equal(text(byId(roots, 'jb-mem-exam')), tx('jbMemExam'));
  assert.equal(tx('jbMemExam'), 'امتحني قسم الذاكرة');
  await byId(roots, 'jb-mem-exam').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.exam'), [['jobs.exam', { dept: 'memory' }]]);
  assert.equal(text(byId(roots, 'jb-mem-note')), tx('jbExamAsked'));
  // the other two buttons are untouched: each sends only its own department
  await byId(roots, 'jb-sec-exam').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.exam').at(-1), ['jobs.exam', { dept: 'security' }]);
  await byId(roots, 'jb-exam').click();
  assert.deepEqual(asks.filter((a) => a[0] === 'jobs.exam').at(-1), ['jobs.exam', undefined]);
  const bad = await draw({ reply: { 'jobs.exam': () => ({ ok: false, error: 'engine-off' }) } });
  await byId(bad.roots, 'jb-mem-exam').click();
  assert.equal(text(byId(bad.roots, 'jb-mem-note')), tx('jbExamFailed'));
});

test('jobs: the last memory mark shows only when there is one, as n/10 in Western digits', async () => {
  const none = await draw();
  assert.equal(text(byId(none.roots, 'jb-mem-score')), '');
  const withScore = await draw({ reply: { 'jobs.list': () => ({ ok: true, engine: true, mind: true, listed: true, jobs: [], memoryScore: 6, securityScore: 9 }) } });
  assert.equal(tx('jbMemScore', { n: 6 }), 'آخر علامة: 6/10');
  assert.equal(text(byId(withScore.roots, 'jb-mem-score')), 'آخر علامة: 6/10');
  assert.equal(text(byId(withScore.roots, 'jb-sec-score')), 'آخر علامة: 9/10');   // separate marks
  assert.doesNotMatch(text(byId(withScore.roots, 'jb-mem-score')), INDIC);
  const noHermes = await draw({ caps: { hermes: false } });
  assert.ok(byId(noHermes.roots, 'jb-mem-exam'), 'the memory department stays without Hermes (it needs only her local brain)');
});

test('jobs: the last security mark shows only when there is one, as n/10 in Western digits', async () => {
  const none = await draw();
  assert.equal(text(byId(none.roots, 'jb-sec-score')), '');
  const withScore = await draw({ reply: { 'jobs.list': () => ({ ok: true, engine: true, mind: true, listed: true, jobs: [], securityScore: 7 }) } });
  assert.equal(tx('jbSecScore', { n: 7 }), 'آخر علامة: 7/10');
  assert.equal(text(byId(withScore.roots, 'jb-sec-score')), 'آخر علامة: 7/10');
  assert.doesNotMatch(text(byId(withScore.roots, 'jb-sec-score')), INDIC);
});

test('jobs: no hermes hides research exam', async () => {
  const { roots } = await draw({ caps: { hermes: false } });
  assert.equal(byId(roots, 'jb-exam'), undefined);
  assert.equal(byId(roots, 'jb-exam-note'), undefined);
  assert.equal(byId(roots, 'jb-list'), undefined);
  assert.equal(byId(roots, 'jb-note'), undefined);
  assert.doesNotMatch(whole(roots), /العقل أونلاين/);   // jbHermesWhere
  assert.ok(byId(roots, 'jb-sec-exam'), 'the security department stays');
  const on = await draw({ caps: { hermes: true } });
  assert.ok(byId(on.roots, 'jb-exam'));
  assert.ok(byId(on.roots, 'jb-list'));
  assert.match(whole(on.roots), /العقل أونلاين/);
});

test('jobs: meeting switch shown without hermes', async () => {
  const { roots } = await draw({ caps: { hermes: false } });
  assert.ok(all(roots).some((e) => text(e).includes(tx('jbMeetOn'))), 'the meeting switch');
  assert.ok(byId(roots, 'jb-meet-day'), 'its day');
  assert.ok(roots.some((r) => text(r) === tx('jbMeetSection')));
  assert.ok(roots.some((r) => text(r) === tx('jbSecSection')), '«قسم الأمن»');
  assert.ok(byId(roots, 'jb-sec-score'));
});

// Ahmed's decision 7: under «قسم الذاكرة», one line only when it stands still — learning off, or no brain on the computer.
test('jobs: the memory department says why it stands still, and its exam stays', async () => {
  const list = (memoryState) => ({ 'jobs.list': () => ({ ok: true, engine: true, mind: true, listed: true, jobs: [], memoryState }) });
  const learning = await draw({ reply: list('off-learning') });
  assert.equal(text(byId(learning.roots, 'jb-mem-state')), 'واقف هلق: التعلّم مطفي');
  assert.equal(strings.en.jbMemOffLearning, 'Stopped for now: learning is off');
  const brain = await draw({ reply: list('off-brain') });
  assert.equal(text(byId(brain.roots, 'jb-mem-state')), 'واقف هلق: ما في عقل على الجهاز');
  assert.equal(strings.en.jbMemOffBrain, 'Stopped for now: there is no brain on this computer');
  const order = brain.roots.map((r) => r.id ?? text(r));
  assert.equal(order.indexOf('jb-mem-state'), order.indexOf(tx('jbMemSection')) + 1, 'right under the section name');
  await byId(brain.roots, 'jb-mem-exam').click();   // the exam stays: it runs on made-up memories
  assert.deepEqual(brain.asks.filter((a) => a[0] === 'jobs.exam'), [['jobs.exam', { dept: 'memory' }]]);
  for (const s of ['on', 'unknown', undefined]) {
    const on = await draw({ reply: list(s) });
    assert.equal(text(byId(on.roots, 'jb-mem-state')), '', `no line when ${s}`);
    assert.equal(byId(on.roots, 'jb-mem-state').hidden, true);
  }
});
