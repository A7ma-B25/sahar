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
  if (e.kind === 'question' && e.state === 'done') return tx('apStSaidYes');
  if (e.kind === 'question' && e.state === 'refused') return tx('apStSaidNo');
  if (e.kind === 'fix' && e.state === 'done') return tx('apStPicked');
  const key = {
    approved: 'apStApproved', done: 'apStApproved', expired: 'apStExpired', dropped: 'apStDropped', pending: 'apStPending',
  }[e.state];
  if (key) return tx(key);
  if (e.state === 'failed') return tx(e.reason === 'stale' ? 'apStStale' : 'apStFailed');
  if (e.state === 'refused') return tx(e.reason === 'guard' ? 'apStGuard' : e.reason === 'changed' ? 'apStChanged' : 'apStRefused');
  return tx('apStRefused');
}

const isAsk = (x) => x.kind === 'question' || x.kind === 'fix';
/** The box list split in two: [questions (kind «question», text only, and kind «fix», a question with option buttons), the tool asks]. */
export const splitQuestions = (items) => [items.filter(isAsk), items.filter((x) => !isAsk(x))];

/** Why an answer did not go through, by the bridge's error code. */
export function whyWord(tx, why) {
  const key = {
    answered: 'apWhyAnswered', front: 'apWhyFront', caller: 'apWhyFront', link: 'apWhyLink', token: 'apWhyToken',
    stale: 'apWhyStale', changed: 'apWhyChanged',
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
  const [questions, pending] = splitQuestions((engine && r.pending) || []);
  const recent = (engine && r.recent) || [];
  S.approvals = pending.length + questions.length;   // the sidebar's small count
  const now = new Date();
  const said = takeNote();
  const status = h('p', { class: 'desc t-status', role: 'status', 'aria-live': 'polite', id: 'approvals-status', text: engine ? said : tx('todayOff') });

  const answer = (a, yes, buttons) => async () => {
    buttons.forEach((b) => { b.disabled = true; });
    const res = await ask('approvals-answer', { approval: a.id, yes, token: a.token });
    answerNote(tx, res);
    rerender(true);
  };
  const row = (a) => {
    const yes = pri(tx('apYes'), null, { id: `ap-yes-${a.id}` });
    const no = ghost(tx('apNo'), null, { id: `ap-no-${a.id}` });
    yes.onclick = answer(a, true, [yes, no]);
    no.onclick = answer(a, false, [yes, no]);
    return item({
      icon: iconFor({ tool: a.tool, outcome: 'done' }), line: a.question,
      under: meta(`${agoText(tx, a.askedAt, now)} · ${leftText(tx, a.expiresAt, now)}`),
      end: h('span', { class: 't-actions' }, yes, no),
    });
  };
  // A memory fix: one button per option (his pick, by its index, runs exactly that change); all go dead after one tap.
  // The question and the labels are her words about his memory: set as text by h(), never as HTML.
  const fixRow = (a) => {
    const buttons = (a.options || []).map((label, n) => ghost(label, null, { id: `ap-pick-${a.id}-${n}` }));
    buttons.forEach((b, n) => {
      b.onclick = async () => {
        buttons.forEach((x) => { x.disabled = true; });
        const res = await ask('approvals-answer', { approval: a.id, pick: n, token: a.token });
        answerNote(tx, res);
        rerender(true);
      };
    });
    return item({
      icon: iconFor({ tool: a.tool, outcome: 'done' }), line: a.question,
      under: meta(`${agoText(tx, a.askedAt, now)} · ${leftText(tx, a.expiresAt, now)}`),
      end: h('span', { class: 't-actions' }, ...buttons),
    });
  };
  const rows = pending.map(row);
  const waiting = group(...(rows.length ? rows : [h('p', { class: 'note', text: tx('apNone') })]));
  waiting.setAttribute('aria-label', tx('apListLabel'));
  waiting.id = 'approvals-pending';

  // Questions: plain text (h() sets textContent), his yes/no is only recorded.
  const qRows = questions.map((a) => (a.kind === 'fix' ? fixRow(a) : row(a)));
  const asked = group(...(qRows.length ? qRows : [h('p', { class: 'note', text: tx('apNoQuestions') })]));
  asked.id = 'approvals-questions';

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
    section(tx('apQuestions', { n: getLang() === 'ar' ? shown(questions.length) : String(questions.length) })),
    asked,
    section(tx('apHistory')),
    history,
  ];
}
