// «الصندوق» (phase 2ب, spec §8.5): what she asked and still waits for (إي / لأ), and the last 30 days of answers.
// The tokens come with each `approvals` reply and every call replaces them, so a click uses the latest list's token
// and the page is drawn again (re-fetched) after every answer, ok or not.
import { h, title, sub, group, section, pri, ghost } from '../controls.js';
import { item, meta } from '../mind-ui.js';
import { shown } from '../digits.js';
import { getLang } from '../i18n.js';
import '../strings/mind-autonomy.js';   // todayOff: her «she is off» line
import '../strings/approvals.js';
import { countText, iconFor } from './today.js';

let note = '';   // the last answer's refusal, in her words; shown once, by the re-draw that follows the click

/** A history entry's state in her words (state is lower-case; `reason` is no|changed|guard|stale|failed). */
export function stateWord(tx, e) {
  const key = {
    approved: 'apStApproved', done: 'apStApproved', expired: 'apStExpired', dropped: 'apStDropped', pending: 'apStPending',
  }[e.state];
  if (key) return tx(key);
  if (e.state === 'failed') return tx(e.reason === 'stale' ? 'apStStale' : 'apStFailed');
  if (e.state === 'refused') return tx(e.reason === 'guard' ? 'apStGuard' : e.reason === 'changed' ? 'apStChanged' : 'apStRefused');
  return tx('apStRefused');
}

/** Why an answer did not go through, by the bridge's error code. */
export function whyWord(tx, why) {
  const key = {
    answered: 'apWhyAnswered', front: 'apWhyFront', caller: 'apWhyFront', link: 'apWhyLink', token: 'apWhyToken',
    stale: 'apWhyStale',
  }[why];
  if (key) return tx(key);
  return why === 'engine-off' ? tx('todayOff') : tx('apWhyFailed');
}

/** A span of time in her words: «22 ساعة», «20 دقيقة»; under a minute «شوي». */
function span(tx, ms) {
  const mins = Math.floor(ms / 60000);
  if (mins < 1) return tx('apSoon');
  if (mins < 60) return countText(tx, mins, ['apMin1', 'apMin2', 'apMinFew', 'apMinMany']);
  return countText(tx, Math.floor(mins / 60), ['apHour1', 'apHour2', 'apHourFew', 'apHourMany']);
}

export const leftText = (tx, expiresAt, now = new Date()) => {
  const ms = new Date(expiresAt) - now;
  return ms <= 0 ? tx('apExpired') : tx('apLeft', { t: span(tx, ms) });
};
export const agoText = (tx, askedAt, now = new Date()) => tx('apFrom', { t: span(tx, now - new Date(askedAt)) });

/** When a history entry happened: «9:10» today, «امبارح 9:10» yesterday, else «12/3 9:10». */
export function whenText(tx, at, now = new Date()) {
  const d = new Date(at);
  const clock = `${d.getHours()}:${String(d.getMinutes()).padStart(2, '0')}`;
  const day = (x) => new Date(x.getFullYear(), x.getMonth(), x.getDate());
  const back = Math.round((day(now) - day(d)) / 86400000);
  const text = back <= 0 ? clock : back === 1 ? `${tx('apYesterday')} ${clock}` : `${d.getMonth() + 1}/${d.getDate()} ${clock}`;
  return getLang() === 'ar' ? shown(text) : text;
}

/** Remembers an answer's outcome for the next draw (ok clears it). */
export function answerNote(tx, res) { note = res.ok ? '' : whyWord(tx, res.error); }
/** The remembered line, once: the draw reads it and it is gone (app.js calls leave() before every draw, even of the same page). */
export function takeNote() { const n = note; note = ''; return n; }

export async function render({ tx, ask, render: rerender, S }) {
  const r = await ask('approvals');
  const engine = !!(r.ok && r.engine);
  const pending = (engine && r.pending) || [];
  const recent = (engine && r.recent) || [];
  S.approvals = pending.length;   // the sidebar's small count
  const now = new Date();
  const said = takeNote();
  const status = h('p', { class: 'desc t-status', role: 'status', 'aria-live': 'polite', id: 'approvals-status', text: engine ? said : tx('todayOff') });

  const answer = (a, yes, buttons) => async () => {
    buttons.forEach((b) => { b.disabled = true; });
    const res = await ask('approvals-answer', { approval: a.id, yes, token: a.token });
    answerNote(tx, res);
    rerender(true);
  };
  const rows = pending.map((a) => {
    const yes = pri(tx('apYes'), null, { id: `ap-yes-${a.id}` });
    const no = ghost(tx('apNo'), null, { id: `ap-no-${a.id}` });
    yes.onclick = answer(a, true, [yes, no]);
    no.onclick = answer(a, false, [yes, no]);
    return item({
      icon: iconFor({ tool: a.tool, outcome: 'done' }), line: a.question,
      under: meta(`${agoText(tx, a.askedAt, now)} · ${leftText(tx, a.expiresAt, now)}`),
      end: h('span', { class: 't-actions' }, yes, no),
    });
  });
  const waiting = group(...(rows.length ? rows : [h('p', { class: 'note', text: tx('apNone') })]));
  waiting.setAttribute('aria-label', tx('apListLabel'));
  waiting.id = 'approvals-pending';

  const past = recent.map((e) => item({
    icon: iconFor({ tool: e.tool, outcome: 'done' }), line: e.question,
    under: meta(`${stateWord(tx, e)} · ${whenText(tx, e.at, now)}`),
  }));
  const history = group(...(past.length ? past : [h('p', { class: 'note', text: tx('apHistoryEmpty') })]));
  history.setAttribute('aria-label', tx('apHistoryLabel'));
  history.id = 'approvals-history';

  const num = getLang() === 'ar' ? shown(pending.length) : String(pending.length);
  return [
    title(tx('pageApprovals')),
    sub(tx('apSub')),
    section(tx('apWaiting', { n: num })),
    waiting,
    status,
    h('p', { class: 'note pr t-note', id: 'approvals-staff', text: tx('apStaff') }),
    section(tx('apHistory')),
    history,
  ];
}
