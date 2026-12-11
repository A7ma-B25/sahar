// «هيرمز» (0.27 spec §10, §11; final fix wave S1, I2): Hermes' settings as one section, on «العقل أونلاين» — always reachable,
// before Hermes is set up too («شغلي» shows in the sidebar only once a profile key is saved). The kill switch (its own op, never
// «set»), the two profile keys (sealed by her Mind, cleared from the field once sent, only «في مفتاح» / «ما في مفتاح» shown back),
// the local link key's copy button, today's budget, and the last fixed check PER PROFILE with «افحص هلق» (I2) — codes with fixed
// words. Western digits; text via textContent only; nothing Hermes wrote is ever shown, no key ever comes back to the page.
import { h, section, group, note, ghost, switchRow, segmented } from './controls.js';
import { card, chip } from './mind-ui.js';
import { getLang } from './i18n.js';
import { shown } from './digits.js';
import { startPoll, stopPoll } from './poll.js';
import './strings/jobs.js';

let gen = 0;
let sidebarAsked = false;   // S1: the sidebar is asked again once per page life after the first key shows (never a loop)

// «انحفظ» is kept here, not per draw: S1's reload redraws the section and would lose it. It is cleared when he really goes to
// another page (hermesAway, from the host page's away(): app.js go()); hermesLeave runs on every redraw, so it cannot.
const keyStored = new Set();
export function hermesAway() { keyStored.clear(); }

export function hermesLeave() {
  gen++;
  stopPoll('hermes');
}

const num = (n) => (getLang() === 'ar' ? shown(String(n)) : String(n));
export const CHECKS = new Set(['ok', 'key-bad', 'missing-profile', 'tools-extra', 'tools-empty', 'no-runs', 'down']);
/** The status is read on open, after a change, and every few seconds while the section is on screen (her Mind may wake or
 * finish a check meanwhile; the status op never keeps her brain loaded). */
export const STATUS_MS = 5000;
const REACHES = new Set(['ok', 'sending', 'no-hermes', 'failed', 'timeout']);

/** The section's nodes. `reload` (the app's): asked once after the first key shows, so «شغلي» joins the sidebar. */
export async function hermesSection({ S, tx, ask, reload, set }) {
  hermesLeave();
  const myGen = gen;
  let st = await ask('hermes.status');
  const budgetNow = () => (st.ok && st.budget ? st.budget : S.value.hermesDailyBudget || 25);

  const stateText = h('span', { class: 'hm-state', id: 'hm-state' });
  const enabledNow = () => (st.ok ? st.enabled !== false : S.value.hermesEnabled !== false);
  const drawState = () => { stateText.textContent = enabledNow() ? tx('hmOn') : tx('hmOff'); };
  const sw = switchRow(tx('hmSwitch'), tx('hmSwitchHint'), enabledNow(), async (on) => {
    const r = await ask('hermes.enabled', { value: on });   // its own op: nothing else writes the switch
    if (!r.ok) sw.set(!on);
    else st = { ...st, enabled: on };
    drawState();
    drawReach();
  }, 'hermesEnabled');
  sw.id = 'hm-switch';
  drawState();
  const engineOff = h('p', { class: 'note', id: 'hm-engine-off', text: tx('hmEngineOff') });
  engineOff.hidden = !st.ok || st.engine !== false;

  // 0.30 «بتوصلني من برا»: off until he turns it on; its own op. «جرّب» sends one fixed line; the state is a code with fixed words.
  let reach = await ask('hermes.reach.status');
  let reachOn = S.value.reachEnabled === true;
  const reachCan = () => enabledNow() && S.value.mindEnabled !== false && S.value.mindLocalOnly !== true;
  const reachLast = h('span', { class: 'hm-note', id: 'hm-reach-last', role: 'status', 'aria-live': 'polite' });
  const reachNeeds = h('p', { class: 'note', id: 'hm-reach-needs', text: tx('hmReachNeeds') });
  const reachTest = ghost(tx('hmReachTest'), async () => {
    const r = await ask('hermes.reach.test');
    reachLast.textContent = r.ok ? tx('hmReach_sending') : r.error === 'engine-off' ? tx('hmEngineOff') : tx('hmReach_failed');
    if (r.ok) soon();
  }, { id: 'hm-reach-test' });
  const drawReach = () => {
    reachNeeds.hidden = !reachOn || reachCan();
    reachTest.disabled = !reachOn || !reachCan();
    reachLast.textContent = reachOn && reach.ok && REACHES.has(reach.last) ? tx(`hmReach_${reach.last}`) : '';
  };
  const reachSw = switchRow(tx('hmReachSwitch'), tx('hmReachHint'), reachOn, async (on) => {
    const r = await ask('hermes.reach.enabled', { value: on });
    if (r.ok) reachOn = on;
    else reachSw.set(!on);
    drawReach();
  }, 'reachEnabled');
  reachSw.id = 'hm-reach-switch';
  drawReach();
  const reachCard = card(h('div', { class: 'hm-keyline' }, reachTest), reachLast);
  reachCard.classList.add('hm-key');

  const keyState = {}, keyResult = {}, sent = {};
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
      keyStored.delete(profile);   // a new key is on its way: «انحفظ» is said again once the status shows it
      const r = await ask('hermes.key.set', { profile, key });
      result.textContent = r.ok ? tx('hmKeySent') : r.error === 'engine-off' ? tx('hmEngineOff') : tx('hmKeyBad');
      sent[profile] = r.ok;   // «انحفظ» only once the status shows the key (her Mind seals it a moment later, then checks it)
      if (r.ok) soon();
    }, { id: `hm-save-${profile}` });
    keyState[profile] = state;
    keyResult[profile] = result;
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
  const hasKey = (p) => !!(st.ok && st.keys && st.keys[p]);
  const drawKeys = () => {
    for (const p of ['online', 'local']) {
      const known = st.ok && st.keys;   // from the box's names: yes or no; unknown says nothing
      keyState[p].textContent = !known ? '' : hasKey(p) ? tx('hmKeySaved') : tx('hmKeyNone');
      keyState[p].classList.toggle('accent', hasKey(p));
      if (hasKey(p) && sent[p]) { sent[p] = false; keyStored.add(p); }
      if (known && !hasKey(p)) keyStored.delete(p);   // the key is gone: the note goes with it
      if (keyStored.has(p)) keyResult[p].textContent = tx('hmKeyStored');
    }
    // S1: the first key is there and the sidebar does not have «شغلي» yet: ask the app once to read its pages again
    const listed = S.caps?.hermes ?? (Array.isArray(S.caps?.pages) && S.caps.pages.includes('jobs'));   // 2هـ-1: «شغلي» is always listed; caps.hermes says its research parts show
    if ((hasKey('online') || hasKey('local')) && S.caps && !listed && !sidebarAsked && typeof reload === 'function') {
      sidebarAsked = true;
      setTimeout(() => { if (myGen === gen) reload(); }, 0);
    }
  };
  drawKeys();

  const mindOff = h('p', { class: 'note', id: 'hm-mind-off', text: tx('jbMindOff') });
  const today = h('span', { class: 'label', id: 'hm-today' });
  const checks = { online: h('span', { class: 'label', id: 'hm-check-online' }), local: h('span', { class: 'label', id: 'hm-check-local' }) };
  const checkNote = h('p', { class: 'hm-note', id: 'hm-check-note', role: 'status', 'aria-live': 'polite' });
  const checkNow = ghost(tx('hmCheckNow'), async () => {
    checkNote.textContent = '';
    const r = await ask('hermes.check');   // her Mind checks each profile with a key; the result comes back through the status
    checkNote.textContent = r.ok ? tx('hmCheckAsked') : r.error === 'engine-off' ? tx('hmEngineOff') : tx('jbActFailed');
    if (r.ok) soon();
  }, { id: 'hm-check-now' });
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
    const facts = st.ok && !asleep && st.engine !== false && st.facts !== false;   // no facts yet: unknown, blank
    for (const p of ['online', 'local']) {
      const c = st.checks && typeof st.checks === 'object' ? st.checks[p] : null;
      const code = c ? (CHECKS.has(c) ? c : 'other') : 'none';
      // a profile without a key has nothing to check: blank, never «not checked yet»
      checks[p].textContent = facts && (c || hasKey(p)) ? tx(`hmCheck_${code}`) : '';
    }
  }
  drawToday();
  const budgetCard = card(
    h('div', { class: 'hm-line' }, h('span', { class: 'label', text: tx('hmBudget') }), budget),
    h('p', { class: 'desc', text: tx('hmBudgetHint') }),
    budgetNote);
  budgetCard.classList.add('hm-stat');
  const statCard = card(
    h('div', { class: 'hm-line' }, today),
    h('div', { class: 'hm-line' }, h('span', { class: 'desc', text: tx('hmCheckOnline') }), checks.online),
    h('div', { class: 'hm-line' }, h('span', { class: 'desc', text: tx('hmCheckLocal') }), checks.local),
    h('div', { class: 'hm-keyline' }, checkNow),
    checkNote);
  statCard.classList.add('hm-stat');
  // 2د «مين أول بالبحث»: a setting (the page's own `set`), for all research; online first is today's order
  const first = segmented('hm-first-label', [tx('hmFirstOnline'), tx('hmFirstLocal')], S.value.researchLocalFirst === true ? 1 : 0, async (i) => {
    if (typeof set !== 'function') return;
    const r = await set('researchLocalFirst', i === 1);
    if (r && r.ok === false) first.select(S.value.researchLocalFirst === true ? 1 : 0);
  }, 'hm-first');
  const firstCard = card(h('div', { class: 'hm-line' }, h('span', { class: 'label', id: 'hm-first-label', text: tx('hmFirst') }), first),
    h('p', { class: 'desc', text: tx('hmFirstHint') }));
  firstCard.classList.add('hm-stat');

  async function refreshStatus() {
    if (myGen !== gen) return;
    const next = await ask('hermes.status');
    if (myGen !== gen || !next.ok) return;
    st = next;
    const seen = await ask('hermes.reach.status');
    if (myGen !== gen) return;
    if (seen.ok) reach = seen;
    drawReach();
    sw.set(enabledNow());
    drawState();
    drawKeys();
    drawToday();
    engineOff.hidden = st.engine !== false;
    if (document.activeElement !== budget) budget.value = String(budgetNow());
  }
  // after a key or «افحص هلق»: her Mind seals / checks a moment later
  function soon() { for (const ms of [600, 2500, 5000, 9000]) setTimeout(() => { if (myGen === gen) refreshStatus(); }, ms); }
  if (myGen === gen) startPoll('hermes', refreshStatus, STATUS_MS);

  return [section(tx('hmTitle')), note(tx('hmSub')),
    group(sw), stateText, engineOff,
    section(tx('hmReachTitle')), group(reachSw), reachNeeds, reachCard, note(tx('hmReachNote')),
    section(tx('hmGroupKeys')), keyOnline, keyLocal, note(tx('hmKeyNote')), relayCard, note(tx('hmRelayNote')),
    section(tx('hmGroupToday')), mindOff, statCard, budgetCard, firstCard];
}
