// «شو عملت اليوم» (0.14 stream C, mockup PSettingsToday): every action she ran, asked about or refused — today,
// yesterday or the last 30 days (she keeps the rest too) — with «رجّعيها» while the undo still applies, and «منيح» / «مش منيح».
// The lines come from her (mind-log); when she is off the settings app reads the encrypted log itself.
import { h, title, sub, group, segmented, ghost, newId } from '../controls.js';
import { chip, chips, item, meta, hand, HAND } from '../mind-ui.js';
import { shown } from '../digits.js';
import { getLang } from '../i18n.js';
import '../strings/mind-autonomy.js';
import { minutesLine } from './journal.js';   // 0.26: «فكّرت اليوم X دقيقة من Y»

const DAYS = ['today', 'yesterday', 'all'];
let day = 0;   // the chosen tab survives a re-render (the page is drawn again after a save)

/** A count in her words: «6 شغلات», «سألتك مرتين». */
export function countText(tx, n, keys) {
  const num = getLang() === 'ar' ? shown(n) : String(n);
  if (n === 1) return tx(keys[0]);
  if (n === 2) return tx(keys[1]);
  return tx(n > 10 && keys[3] ? keys[3] : keys[2], { n: num });
}

/** The line under an entry: when, and who asked or why (mockup: «10:12 · إنت طلبت: «…»»). */
export function metaLine(tx, e, showDay = false) {
  const ar = getLang() === 'ar';
  const when = (showDay ? `${e.day} ` : '') + e.time;
  let why;
  if (e.tool === 'claude.permission') why = tx('todayClaude');
  else if (e.outcome === 'asked-no') why = tx('todaySaidNo');
  else if (e.outcome === 'asked-yes') why = tx('todaySaidYes');
  else if (e.outcome === 'asked') why = tx('todayWaiting');
  else if (e.outcome === 'refused') why = tx(e.source === 'user' ? 'todayRefusedYou' : 'todayRefusedSelf');
  else if (e.outcome === 'failed') why = tx('todayFailed');
  else if (e.outcome === 'undone') why = tx('todayUndone');
  else if (e.source === 'user') why = e.why ? tx('todayYouAskedQ', { why: e.why }) : tx('todayYouAsked');
  else why = e.why ? tx('todaySelfWhy', { why: e.why }) : tx('todaySelf');
  return `${ar ? shown(when) : when} · ${why}`;
}

/** The icon for an entry (the mockup's set): asks wear the shield, Claude Code the terminal. */
export function iconFor(e) {
  if (e.tool === 'claude.permission') return HAND.terminal;
  if (e.outcome.startsWith('asked')) return HAND.shield;
  if (e.tool.startsWith('timer') || e.tool.startsWith('reminder')) return HAND.timer;
  if (e.tool.startsWith('music')) return HAND.mic;
  if (e.tool.startsWith('note')) return HAND.note;
  if (e.tool === 'settings.set') return HAND.plus;
  if (e.outcome === 'refused') return HAND.blocked;
  return HAND.bulb;
}

/** One line of her log: icon, words, when and why, «رجّعيها» while it applies, «منيح» / «مش منيح» (0.31: «استقلاليتي» too). */
export function logRow({ tx, ask, rerender, status }, e, { showDay = false, judged = true } = {}) {
  const feedbackButton = (value) => {
    const on = e.feedback === value;
    const btn = h('button', {
      class: 'm-icon-btn hv', type: 'button', 'aria-label': tx(value > 0 ? 'todayGood' : 'todayBad'), 'aria-pressed': on ? 'true' : 'false',
      id: `fb-${value > 0 ? 'up' : 'down'}-${e.id}`,
    }, hand(value > 0 ? HAND.up : HAND.down, 17));
    btn.addEventListener('click', async () => {
      const next = e.feedback === value ? 0 : value;
      const res = await ask('mind-feedback', { entry: e.id, value: next });
      if (res.ok) { e.feedback = next; rerender(true); }
    });
    return btn;
  };
  const end = [];
  if (e.undo) {
    end.push(ghost(tx(e.tool === 'note.save' ? 'todayUndoNote' : 'todayUndo'), async () => {
      const res = await ask('mind-undo', { entry: e.id });
      if (res.ok) rerender(true);
      else status.textContent = tx(res.error === 'engine-off' ? 'todayOff' : 'todayTooLate');
    }, { id: `undo-${e.id}` }));
  }
  if (judged) end.push(feedbackButton(1), feedbackButton(-1));
  return item({
    icon: iconFor(e), line: e.summary,
    under: meta(metaLine(tx, e, showDay)),
    end: end.length ? h('span', { class: 't-actions' }, ...end) : [],
  });
}

export async function render({ tx, ask, render: rerender }) {
  const r = await ask('mind-log', { day: DAYS[day] });
  const life = await ask('mind-life');   // 0.26: her thinking minutes today (her diary's budget)
  const log = (r.ok && r.log) || { entries: [], counts: { all: 0, asked: 0, refused: 0 } };
  const engine = !!r.engine;
  const labelId = newId('days');
  const days = segmented(labelId, tx('todayDays'), day, (i) => { day = i; rerender(true); }, 'today-days');
  days.removeAttribute('aria-labelledby');
  days.setAttribute('aria-label', tx('todayDaysLabel'));

  const c = log.counts;
  const counts = chips(
    chip(c.all === 0 ? tx('todayCount0') : countText(tx, c.all, ['todayCount1', 'todayCount2', 'todayCountFew', 'todayCountMany']), 'accent'),
    c.asked > 0 ? chip(countText(tx, c.asked, ['todayAsked1', 'todayAsked2', 'todayAskedN'])) : null,
    c.refused > 0 ? chip(countText(tx, c.refused, ['todayRefused1', 'todayRefused2', 'todayRefusedN'])) : null);
  counts.setAttribute('role', 'group');
  counts.setAttribute('aria-label', tx('todayCountLabel'));
  counts.id = 'today-counts';

  const status = h('p', { class: 'desc t-status', role: 'status', 'aria-live': 'polite', id: 'today-status', text: engine ? '' : tx('todayOff') });

  const rows = log.entries.map((e) => logRow({ tx, ask, rerender, status }, e, { showDay: DAYS[day] === 'all' }));
  const list = group(...(rows.length ? rows : [h('p', { class: 'note', text: tx('todayEmpty') })]));
  list.setAttribute('aria-label', tx('todayLogLabel'));
  list.id = 'today-log';

  return [
    title(tx('pageToday')),
    sub(tx('todaySub')),
    h('div', { class: 't-bar' }, counts, days),
    life && life.ok ? h('p', { class: 'desc t-life', id: 'today-life', text: minutesLine(tx, life.usedSeconds, life.limitMinutes) }) : null,
    list,
    status,
    h('p', { class: 'note pr t-note', text: tx('todayNote') }),
  ].filter(Boolean);   // 0.26: the minutes line is there only when her box answered
}
