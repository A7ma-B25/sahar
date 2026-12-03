// 0.31 «استقلاليتي»: what he lets her do by herself — the master switch, four kinds («لحالي / بسألك / لا»), how often she speaks
// on her own (moved from «عقلي»), her suggestions (only his «إي» changes a level), what never changes, and what she decided alone.
// Nothing here gives her more than her fixed rules: the levels only narrow them.
import { h, title, sub, section, group, switchRow, row, segmented, ghost, pri, newId } from '../controls.js';
import { HAND, item } from '../mind-ui.js';
import { getLang } from '../i18n.js';
import { shown } from '../digits.js';
import { logRow } from './today.js';
import '../strings/mind-runtime.js';
import '../strings/mind-autonomy.js';
import '../strings/freedom.js';

const lower = (v) => String(v ?? '').toLowerCase();
const LEVELS = ['often', 'normal', 'rare', 'off'];
const TRUST = ['alone', 'ask', 'no'];
const KINDS = { time: 'freeTime', music: 'freeMusic', play: 'freePlay', notes: 'freeNotes' };
const keyOf = (kind) => `mindTrust${kind[0].toUpperCase()}${kind.slice(1)}`;
const DAYS = ['own-today', 'own-yesterday', 'own'];
let day = 0;   // the chosen tab survives a re-render

export async function render({ S, tx, set, ask, render: rerender }) {
  const v = S.value;
  const [trust, r] = [await ask('mind-trust'), await ask('mind-log', { day: DAYS[day] })];
  const num = (n) => (getLang() === 'ar' ? shown(String(n)) : String(n));
  const log = (r.ok && r.log) || { entries: [] };
  const status = h('p', { class: 'desc t-status', role: 'status', 'aria-live': 'polite', id: 'own-status', text: r.engine ? '' : tx('todayOff') });
  // Saved: the page is drawn again (a suggestion may be gone). Not saved: the choice goes back to what is.
  const save = async (key, value, undo) => {
    const res = await set(key, value);
    if (res.ok) { rerender(true); return; }
    undo?.();
    status.textContent = tx('freeSaveFailed');
  };
  const pick = (labelId, labels, now, key, values, id) => {
    const track = segmented(labelId, labels, now, (i) => save(key, values[i], () => track.select(now)), id);
    return track;
  };

  const kindRow = (kind) => {
    const id = newId('tr');
    const now = Math.max(0, TRUST.indexOf(lower(v[keyOf(kind)])));
    return row(tx(KINDS[kind]), pick(id, tx('freeLevels'), now, keyOf(kind), TRUST, `trust-${kind}`), { desc: tx(`${KINDS[kind]}Hint`), labelId: id });
  };
  const master = switchRow(tx('swSelf'), tx('swSelfHint'), !!v.mindSelfActions, (on, btn) => save('mindSelfActions', on, () => btn.set(!on)), 'mindSelfActions');
  master.id = 'free-self';
  const initId = newId('ini');
  const level = Math.max(0, LEVELS.indexOf(lower(v.mindInitiative)));

  const hints = ((trust.ok && trust.hints) || []).filter((x) => KINDS[x.kind] && (x.to === 'alone' || x.to === 'ask'));
  const hintRow = (x) => {
    const card = item({
      icon: HAND.bulb, line: tx(x.to === 'alone' ? 'freeHintAlone' : 'freeHintAsk', { n: num(x.count), kind: tx(KINDS[x.kind]) }),
      end: h('span', { class: 't-actions' },
        pri(tx('freeYes'), () => save(keyOf(x.kind), x.to), { id: `hint-${x.kind}-yes` }),
        ghost(tx('freeNo'), async () => {
          const res = await ask('mind-trust-decline', { kind: x.kind });
          if (res.ok) rerender(true);
          else status.textContent = tx('freeNoFailed');
        }, { id: `hint-${x.kind}-no` })),
    });
    card.id = `hint-${x.kind}`;
    return card;
  };
  const hintGroup = hints.length ? group(...hints.map(hintRow)) : null;
  if (hintGroup) hintGroup.id = 'trust-hints';

  const rules = [['shield', 'ruleAsk', 'ruleAskHint'], ['terminal', 'ruleClaude', 'ruleClaudeHint'], ['blocked', 'ruleNever', 'ruleNeverHint']]
    .map(([icon, a, b]) => item({ icon: HAND[icon], line: tx(a), under: [h('span', { class: 'desc', text: tx(b) })] }));

  const days = segmented(newId('days'), tx('freeOwnDays'), day, (i) => { day = i; rerender(true); }, 'own-days');
  days.removeAttribute('aria-labelledby');
  days.setAttribute('aria-label', tx('todayDaysLabel'));
  const rows = log.entries.map((e) => logRow({ tx, ask, rerender, status }, e, { showDay: DAYS[day] === 'own', judged: !e.tool.startsWith('own.') }));
  const list = group(...(rows.length ? rows : [h('p', { class: 'note', text: tx('freeOwnEmpty') })]));
  list.setAttribute('aria-label', tx('freeOwnLabel'));
  list.id = 'own-log';

  return [
    title(tx('pageFreedom')),
    sub(tx('freeSub')),
    status,
    ...(hintGroup ? [section(tx('freeHints')), hintGroup] : []),
    section(tx('groupSelf')),
    group(
      master,
      row(tx('initLabel'), pick(initId, tx('initLevels'), level, 'mindInitiative', LEVELS, 'initiative'), { desc: tx('initHint'), labelId: initId })),
    section(tx('freeHow')),
    group(...[v.mindSelfActions ? null : h('p', { class: 'note', id: 'trust-off', text: tx('freeOff') }), ...Object.keys(KINDS).map(kindRow)].filter(Boolean)),
    section(tx('freeRules')),
    group(...rules),
    section(tx('freeOwn')),
    h('div', { class: 't-bar' }, h('p', { class: 'desc', text: tx('freeOwnSub') }), days),
    list,
  ];
}
