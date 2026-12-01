// «شغلي» and «هيرمز» (0.27 spec §10, §11): the research jobs (his question, state, steps, requests, time; «وقّف», «اكتب يلي عندك»,
// «افتح النتيجة», each its own op by job id) and Hermes' settings — the kill switch (its own op, never «set»), the two profile keys
// (sealed by her Mind, cleared from the field once sent, only «في مفتاح» / «ما في مفتاح» shown back), today's budget and the last
// fixed check as a code with fixed words. Western digits; text via textContent only; nothing Hermes wrote is ever shown.
import { h, title, sub, section, group, note, ghost, switchRow } from '../controls.js';
import { card, chip, meta } from '../mind-ui.js';
import { getLang } from '../i18n.js';
import { shown } from '../digits.js';
import { startPoll, stopPoll } from '../poll.js';
import '../strings/jobs.js';

let gen = 0;
export function leave() {
  gen++;
  stopPoll('jobs');
}

const num = (n) => (getLang() === 'ar' ? shown(String(n)) : String(n));
const STOPPABLE = new Set(['queued', 'running', 'verifying', 'paused-quota']);
const OPENABLE = new Set(['ready', 'decided', 'failed', 'paused-quota']);
const CHECKS = new Set(['ok', 'key-bad', 'missing-profile', 'tools-extra', 'tools-empty', 'no-runs', 'down']);
const ERRORS = new Set(['loop', 'velocity', 'approval', 'killed', 'interrupted', 'bad-report', 'bad-output', 'timeout', 'local-failed', 'quota']);

export async function render({ S, tx, ask }) {
  leave();
  const myGen = gen;
  const first = await Promise.all([ask('jobs.list', { refresh: 'true' }), ask('hermes.status')]);   // once: her Mind sends every job again
  let jobs = first[0], st = first[1];
  const budgetNow = () => (st.ok && st.budget ? st.budget : S.value.hermesDailyBudget || 25);

  // ---- the jobs ----
  const list = h('div', { class: 'jb-list', id: 'jb-list' });
  const jobNote = h('p', { class: 'jb-note', id: 'jb-note', role: 'status', 'aria-live': 'polite' });

  const act = (op, id) => async () => {
    jobNote.textContent = '';
    const r = await ask(`jobs.${op}`, { job: id });   // «id» is the request's own: the job travels as «job»
    if (!r.ok) jobNote.textContent = r.error === 'no-card' ? tx('jbOpenFailed') : tx('jbActFailed');
    await refresh();
  };

  function whyText(code) {
    if (CHECKS.has(code)) return tx(`hmCheck_${code}`);
    return ERRORS.has(code) ? tx(`jbErr_${code}`) : tx('jbErr_other', { code });
  }

  function jobRow(j) {
    const id = j.id;
    const buttons = [];
    if (STOPPABLE.has(j.state)) buttons.push(ghost(tx('jbStop'), act('stop', id), { id: `jb-stop-${id}` }));
    if (j.state === 'running') buttons.push(ghost(tx('jbFinish'), act('finish', id), { id: `jb-finish-${id}` }));
    if (OPENABLE.has(j.state)) buttons.push(ghost(tx('jbOpen'), act('open', id), { id: `jb-open-${id}` }));
    const stateKey = `jbState_${j.state}`;
    const facts = h('div', { class: 'jb-facts' },
      meta(tx('jbSteps', { n: num(j.steps ?? 0) }), { id: `jb-steps-${id}` }),
      meta(tx('jbReq', { n: num(j.used ?? 0) }), { id: `jb-req-${id}` }),
      meta(tx('jbTime', { n: num(j.minutes ?? 0) }), { id: `jb-time-${id}` }));
    const stateChip = chip(tx(stateKey) === stateKey ? j.state : tx(stateKey), j.state === 'failed' ? 'warn' : j.state === 'ready' || j.state === 'decided' ? 'accent' : null);
    stateChip.id = `jb-state-${id}`;
    const head = h('div', { class: 'jb-head' },
      h('p', { class: 'jb-q', id: `jb-q-${id}`, dir: 'auto', text: shown(j.question || '') }),
      h('span', { class: 'm-chips' }, stateChip, j.brain ? chip(tx(`jbBrain_${j.brain}`)) : null));
    const row = card(head, facts,
      j.state === 'failed' && j.error ? h('p', { class: 'jb-why', id: `jb-why-${id}`, text: whyText(j.error) }) : null,
      buttons.length ? h('div', { class: 'jb-actions' }, ...buttons) : null);
    row.classList.add('jb-row');
    row.id = `jb-row-${id}`;
    return row;
  }

  function drawJobs() {
    const rows = jobs.ok && Array.isArray(jobs.jobs) ? jobs.jobs : [];
    const kids = rows.map(jobRow);
    if (!rows.length) {
      // never «none» for «unknown»: with her Mind asleep an empty list says nothing about her jobs
      if (jobs.ok && jobs.engine !== false && jobs.mind === false) kids.push(h('p', { class: 'note', id: 'jb-mind-off', text: tx('jbMindOff') }));
      else if (jobs.ok && jobs.engine !== false && jobs.mind === true && jobs.listed === false) kids.push(h('p', { class: 'note', id: 'jb-loading', text: tx('jbLoading') }));   // asked, not answered yet: never «none»
      else kids.push(h('p', { class: 'note', id: 'jb-empty', text: jobs.ok && jobs.engine === false ? tx('jbEngineOff') : tx('jbEmpty') }));
    }
    list.replaceChildren(...kids);
  }
  drawJobs();

  // ---- Hermes ----
  const stateText = h('span', { class: 'hm-state', id: 'hm-state' });
  const enabledNow = () => (st.ok ? st.enabled !== false : S.value.hermesEnabled !== false);
  const drawState = () => { stateText.textContent = enabledNow() ? tx('hmOn') : tx('hmOff'); };
  const sw = switchRow(tx('hmSwitch'), tx('hmSwitchHint'), enabledNow(), async (on) => {
    const r = await ask('hermes.enabled', { value: on });   // its own op: nothing else writes the switch
    if (!r.ok) sw.set(!on);
    else st = { ...st, enabled: on };
    drawState();
  }, 'hermesEnabled');
  sw.id = 'hm-switch';
  drawState();
  const engineOff = h('p', { class: 'note', id: 'hm-engine-off', text: tx('hmEngineOff') });
  engineOff.hidden = !st.ok || st.engine !== false ? true : false;

  const keyState = {}, keyResult = {}, keyBox = {}, sent = {};
  function keyRow(profile, labelKey) {
    const box = h('input', { class: 'input', id: `hm-key-${profile}`, type: 'password', placeholder: tx('hmKeyPlaceholder'), 'aria-label': tx(labelKey),
      autocomplete: 'off', spellcheck: 'false', dir: 'ltr' });
    const state = chip(tx('hmKeyNone'));
    state.id = `hm-keystate-${profile}`;
    const result = h('span', { class: 'hm-note', id: `hm-result-${profile}`, role: 'status', 'aria-live': 'polite' });
    const save = ghost(tx('hmKeySave'), async () => {
      const key = box.value.trim();
      box.value = '';   // never kept in the page once sent
      if (!key) return;
      result.textContent = '';
      const r = await ask('hermes.key.set', { profile, key });
      result.textContent = r.ok ? tx('hmKeySent') : r.error === 'engine-off' ? tx('hmEngineOff') : tx('hmKeyBad');
      sent[profile] = r.ok;   // «انحفظ» only once the status shows the key (her Mind seals it a moment later)
      if (r.ok) for (const ms of [600, 2500, 5000, 9000]) setTimeout(() => { if (myGen === gen) refreshStatus(); }, ms);
    }, { id: `hm-save-${profile}` });
    keyState[profile] = state;
    keyResult[profile] = result;
    keyBox[profile] = box;
    const el = card(
      h('div', { class: 'hm-line' }, h('span', { class: 'label', text: tx(labelKey) }), state),
      h('div', { class: 'hm-keyline' }, box, save),
      result);
    el.classList.add('hm-key');
    return el;
  }
  // 0.27 Task 21: the local link key goes to the clipboard from her engine; this page sees only a code
  const relayResult = h('span', { class: 'hm-note', id: 'hm-relay-result', role: 'status', 'aria-live': 'polite' });
  const relayCopy = ghost(tx('hmRelayCopy'), async () => {
    relayResult.textContent = '';
    const r = await ask('hermes.relay.copy');
    relayResult.textContent = r.ok ? tx('hmRelayCopied')
      : r.error === 'engine-off' ? tx('hmEngineOff') : r.error === 'locked' ? tx('hmRelayLocked') : r.error === 'no-clipboard' ? tx('hmRelayNoClip') : tx('hmRelayFailed');
  }, { id: 'hm-relay-copy' });
  const relayCard = card(h('div', { class: 'hm-keyline' }, relayCopy), relayResult);
  relayCard.classList.add('hm-key');
  const keyOnline = keyRow('online', 'hmKeyOnline');
  const keyLocal = keyRow('local', 'hmKeyLocal');
  const drawKeys = () => {
    for (const p of ['online', 'local']) {
      const known = st.ok && st.keys;   // from the box's names: yes or no; unknown says nothing
      const has = !!(known && st.keys[p]);
      keyState[p].textContent = !known ? '' : has ? tx('hmKeySaved') : tx('hmKeyNone');
      keyState[p].classList.toggle('accent', has);
      if (has && sent[p]) { sent[p] = false; keyResult[p].textContent = tx('hmKeyStored'); }
    }
  };
  drawKeys();

  const mindOff = h('p', { class: 'note', id: 'hm-mind-off', text: tx('jbMindOff') });
  const today = h('span', { class: 'label', id: 'hm-today' });
  const check = h('span', { class: 'label', id: 'hm-check' });
  const budgetNote = h('p', { class: 'hm-note', id: 'hm-budget-note', role: 'status', 'aria-live': 'polite' });
  const budget = h('input', { class: 'input hm-budget', id: 'hm-budget', type: 'number', min: '5', max: '50', step: '1', value: String(budgetNow()),
    'aria-label': tx('hmBudget'), dir: 'ltr' });
  budget.addEventListener('change', async () => {
    const n = Number(budget.value);
    budgetNote.textContent = '';
    const r = Number.isInteger(n) ? await ask('hermes.budget.set', { value: n }) : { ok: false };
    if (!r.ok) { budget.value = String(budgetNow()); budgetNote.textContent = tx('hmBudgetBad'); return; }
    st = { ...st, budget: n };
    drawToday();
  });
  function drawToday() {
    const asleep = st.ok && st.engine !== false && st.mind === false;
    mindOff.hidden = !asleep;
    // unknown is not «none» / 0: while her Mind sleeps, or the budget is unreadable, the numbers say nothing
    today.textContent = st.ok && !asleep && st.engine !== false && typeof st.used === 'number' ? tx('hmToday', { used: num(st.used), total: num(budgetNow()) }) : '';
    const code = st.ok && st.check ? (CHECKS.has(st.check) ? st.check : 'other') : 'none';
    check.textContent = asleep || st.engine === false || !st.ok || st.facts === false ? '' : tx(`hmCheck_${code}`);   // no facts yet: unknown, blank
  }
  drawToday();
  const budgetCard = card(
    h('div', { class: 'hm-line' }, h('span', { class: 'label', text: tx('hmBudget') }), budget),
    h('p', { class: 'desc', text: tx('hmBudgetHint') }),
    budgetNote);
  budgetCard.classList.add('hm-stat');
  const statCard = card(
    h('div', { class: 'hm-line' }, today),
    h('div', { class: 'hm-line' }, h('span', { class: 'desc', text: tx('hmCheckLabel') }), check));
  statCard.classList.add('hm-stat');

  // ---- the poll: the jobs (slowly); Hermes' facts once on open, after a change, and when her Mind wakes or sleeps ----
  async function refreshStatus() {
    if (myGen !== gen) return;
    const next = await ask('hermes.status');
    if (myGen !== gen || !next.ok) return;
    st = next;
    sw.set(enabledNow());
    drawState();
    drawKeys();
    drawToday();
    engineOff.hidden = st.engine !== false;
    if (document.activeElement !== budget) budget.value = String(budgetNow());
  }
  async function refresh() {
    if (myGen !== gen) return;
    let next = await ask('jobs.list');
    if (myGen !== gen) return;
    const woke = next.ok && jobs.ok && next.mind === true && jobs.mind !== true;
    const flipped = next.ok && jobs.ok && next.mind !== jobs.mind;
    if (woke) {
      // her Mind woke while the page is open: its list must be asked for again (it had nothing to send before)
      const again = await ask('jobs.list', { refresh: 'true' });
      if (myGen !== gen) return;
      if (again.ok) next = again;
    }
    jobs = next;
    drawJobs();
    if (flipped) {
      await refreshStatus();
      setTimeout(() => { if (myGen === gen) refreshStatus(); }, 1500);   // she may not have answered yet
    }
  }
  if (myGen === gen) startPoll('jobs', refresh, 3000);

  return [title(tx('pageJobs')), sub(tx('jbSub')),
    section(tx('jbList')), list, jobNote,
    section(tx('hmTitle')), note(tx('hmSub')),
    group(sw), stateText, engineOff,
    section(tx('hmGroupKeys')), keyOnline, keyLocal, note(tx('hmKeyNote')), relayCard, note(tx('hmRelayNote')),
    section(tx('hmGroupToday')), mindOff, statCard, budgetCard];
}
