// «دفتري» (0.26, spec 2026-11-30 Mark IV §4.1; owner 30/11 «الدفتر إلها»): her diary, one day at a time — her page in
// paragraphs, her short notes with their times, «كتبتها الصبح» on a caught-up day — with prev/next and a picker of the days
// that exist; «شو تغيّر فيني» (empty until 0.27); «وقت تفكيري باليوم» (0–60 by 5, «مطفي» at 0) and today's minutes. He reads,
// never changes: no edit, no delete, nothing editable. The settings app reads her box itself (mind-journal-*); text via
// textContent only.
import { h, title, sub, section, group, note, row, select } from '../controls.js';
import { card, chip, chips, meta } from '../mind-ui.js';
import { toArabicIndic } from '../digits.js';
import { getLang } from '../i18n.js';
import '../strings/life.js';

const state = { day: null };   // the day on screen survives a re-render (a budget change draws the page again)

export function away() { state.day = null; }

const num = (s) => (getLang() === 'ar' ? toArabicIndic(String(s)) : String(s));

/** «فكّرت اليوم ٧ دقايق من ٢٠» — her thinking minutes today against his limit, in her words (also on «شو عملت اليوم»). */
export function minutesLine(tx, usedSeconds, limitMinutes) {
  const y = Number(limitMinutes) || 0;
  if (y <= 0) return tx('lifeOff');
  const n = Math.max(0, Math.round((Number(usedSeconds) || 0) / 60));
  const vars = { n: num(n), y: num(y) };
  if (n === 0) return tx(y <= 10 ? 'lifeUsed0Few' : 'lifeUsed0Many', vars);
  if (n === 1) return tx('lifeUsed1', vars);
  if (n === 2) return tx('lifeUsed2', vars);
  return tx(n <= 10 ? 'lifeUsedFew' : 'lifeUsedMany', vars);
}

/** The time as she lived it ("…T14:05:00+03:00" → «١٤:٠٥»): the wall clock written in the stamp, whatever the zone now. */
function timeOf(iso) {
  const m = /T(\d\d:\d\d)/.exec(String(iso || ''));
  return m ? num(m[1]) : '';
}

/** «الأربعاء ١٠ كانون الأول ٢٠٢٦» / "Wednesday 10 December 2026" for "2026-12-10". */
function dayName(day) {
  const [y, m, d] = String(day).split('-').map(Number);
  const date = new Date(Date.UTC(y, (m || 1) - 1, d || 1));
  try {
    return new Intl.DateTimeFormat(getLang() === 'ar' ? 'ar-SY-u-nu-arab' : 'en-GB', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' }).format(date);
  } catch { return num(day); }
}

/** Her page as paragraphs (a blank line between them); a single line break stays inside its paragraph. */
function paragraphs(text) {
  return String(text).split(/\n\s*\n/).map((p) => p.trim()).filter((p) => p.length > 0).map((p) => h('p', { class: 'jr-p', text: p }));
}

function budgetControl(tx, minutes, set, rerender) {
  const options = [];
  for (let n = 0; n <= 60; n += 5) options.push([String(n), n === 0 ? tx('journalBudgetOff') : tx(n <= 10 ? 'lifeMinFew' : 'lifeMinMany', { n: num(n) })]);
  const el = select('journal-budget', options, String(minutes), async (v) => {
    const res = await set('mindLifeMinutes', Number(v));
    if (res && res.ok !== false) rerender(true);
  });
  return row(tx('journalBudget'), el, { desc: tx('journalBudgetHint'), forId: 'journal-budget', labelId: 'journal-budget-label' });
}

export async function render({ S, tx, ask, set, render: rerender }) {
  const [daysR, lifeR] = [await ask('mind-journal-days'), await ask('mind-life')];
  const days = ((daysR.ok && daysR.days) || []).map((d) => d.day).filter((d) => /^\d{4}-\d\d-\d\d$/.test(d)).sort().reverse();   // newest first
  const life = (lifeR.ok && lifeR) || { usedSeconds: 0, limitMinutes: Number(S?.value?.mindLifeMinutes ?? 20), changes: [] };
  const limit = Number(S?.value?.mindLifeMinutes ?? life.limitMinutes ?? 20);
  if (!days.includes(state.day)) state.day = days[0] || null;

  let book;
  if (!state.day) {
    book = card(h('p', { class: 'note jr-empty', id: 'journal-empty', text: tx('journalEmpty') }));
  } else {
    const i = days.indexOf(state.day);
    const go = (d) => { state.day = d; rerender(true); };
    const nav = h('div', { class: 'jr-nav', role: 'group', 'aria-label': tx('journalPick') },
      h('button', { class: 'ghost hv', type: 'button', id: 'journal-prev', text: `‹ ${tx('journalPrev')}`, disabled: i >= days.length - 1, onclick: () => go(days[i + 1]) }),
      select('journal-pick', days.map((d) => [d, dayName(d)]), state.day, (v) => go(v)),
      h('button', { class: 'ghost hv', type: 'button', id: 'journal-next', text: `${tx('journalNext')} ›`, disabled: i <= 0, onclick: () => go(days[i - 1]) }));
    nav.children[1].setAttribute('aria-label', tx('journalPick'));

    const r = await ask('mind-journal-day', { day: state.day });
    const d = r.ok ? r : null;
    const parts = [];
    parts.push(h('div', { class: 'jr-head' },
      h('h2', { class: 'jr-day', id: 'journal-day', text: dayName(state.day) }),
      d && d.catchUp ? chips(chip(tx('journalCatchUp'), 'accent')) : null));
    if (d && d.opening) parts.push(h('p', { class: 'jr-opening', id: 'journal-opening', text: d.opening }));
    if (d && d.entry) {
      parts.push(h('div', { class: 'jr-entry', id: 'journal-entry' }, ...paragraphs(d.entry)));
      if (d.writtenAt) parts.push(meta(tx('journalWritten', { time: timeOf(d.writtenAt) }), { id: 'journal-written' }));
    } else if (d && (d.notes || []).length) {
      parts.push(h('p', { class: 'note', text: tx('journalNoPage') }));
    }
    const notes = (d && d.notes) || [];
    if (notes.length) {
      parts.push(h('h3', { class: 'jr-notes-title', text: tx('journalNotes') }));
      parts.push(h('ul', { class: 'jr-notes', id: 'journal-notes' },
        ...notes.map((n, k) => h('li', { class: 'jr-note', id: `journal-note-${k}` }, h('span', { class: 'jr-time tnum', text: timeOf(n.at) }), h('span', { class: 'jr-note-text', text: n.text })))));
    }
    book = card(nav, h('article', { class: 'jr-page', 'aria-labelledby': 'journal-day' }, ...parts));
  }

  const changes = life.changes || [];
  const changed = changes.length
    ? group(...changes.map((c, k) => h('div', { class: 'jr-change', id: `journal-change-${k}` }, h('span', { class: 'label', text: c.line }), meta(timeOf(c.at)))))
    : group(note(tx('journalChangesEmpty')));
  changed.id = 'journal-changes';

  return [   // (no null in the list: app.js appends each item as it is)
    title(tx('journalTitle')),
    sub(tx('journalSub')),
    book,
    section(tx('journalChanges')),
    changed,
    section(tx('journalThinking')),
    group(budgetControl(tx, limit, set, rerender),
      h('p', { class: 'desc jr-used', id: 'journal-used', role: 'status', text: minutesLine(tx, life.usedSeconds, limit) })),
  ].filter(Boolean);
}
