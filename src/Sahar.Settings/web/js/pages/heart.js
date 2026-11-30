// «قلبها» (0.22 heart H1, spec 2026-11-30 heart §8): her feelings now as bars, her mood and needs, «ليش؟» (the last 20
// events, by name only), the sensitivity of each family of feelings (0–2; her heart's rules stay above it) and «روقي».
// She answers (mind-heart); when she is off the settings app reads heart.json itself. No mockup exists for this page: it
// follows the approved settings pages (title, sub, cards, groups of rows) on the Porcelain tokens. Text via textContent.
import { h, title, sub, section, group, note, segmented, ghost, newId } from '../controls.js';
import { card, chip, chips, bar, meta } from '../mind-ui.js';
import { toArabicIndic } from '../digits.js';
import { getLang } from '../i18n.js';
import '../strings/heart.js';

const FAMILIES = ['warm', 'curious', 'quiet', 'worry', 'hurt', 'heat'];
const SHOWN = 0.05;   // a feeling under this is quiet: not listed
const LEADS = 0.2;    // the «strongest» chip names a feeling only from here
const state = { status: null, statusKind: '' };

export function away() { state.status = null; }

const key = (w) => String(w).replace(/[.-]/g, '_');
const num = (s) => (getLang() === 'ar' ? toArabicIndic(String(s)) : String(s));
const pct = (v) => Math.round(Math.max(0, Math.min(1, Number(v) || 0)) * 100);

/** A word of the page for an id, or the id itself (a name the page does not know yet stays readable). */
function word(tx, prefix, id) {
  const k = prefix + key(id);
  const v = tx(k);
  return v === k || !v ? id : v;
}

/** One labelled bar: the label, the bar, the number. */
function barRow(label, value, id, under) {
  const p = pct(value);
  const b = bar(p, label);
  b.classList.add('hr-bar');
  return h('div', { class: 'hr-row', id },
    h('span', { class: 'hr-label' }, h('span', { class: 'label', text: label }), under ? h('span', { class: 'desc', text: under }) : null),
    b,
    h('span', { class: 'hr-num tnum', text: num(p) }));
}

/** A two-ended scale (−1…1) as a bar from its middle: the mood. */
function scaleRow(label, value, low, high, id) {
  const v = Math.max(-1, Math.min(1, Number(value) || 0));
  const fill = h('span', { class: v >= 0 ? 'hr-scale-fill up' : 'hr-scale-fill down' });
  fill.style.inlineSize = `${Math.round(Math.abs(v) * 50)}%`;
  const track = h('div', {
    class: 'hr-scale', role: 'meter', 'aria-label': label, 'aria-valuemin': '-100', 'aria-valuemax': '100', 'aria-valuenow': String(Math.round(v * 100)),
  }, h('span', { class: 'hr-mid', 'aria-hidden': 'true' }), fill);
  return h('div', { class: 'hr-row', id },
    h('span', { class: 'hr-label' }, h('span', { class: 'label', text: label })),
    h('span', { class: 'hr-scale-wrap' }, h('span', { class: 'hr-end', text: high }), track, h('span', { class: 'hr-end', text: low })),
    h('span', { class: 'hr-num tnum', text: num(Math.round(v * 100)) }));
}

function timeOf(at) {
  const d = new Date(at);
  if (Number.isNaN(d.getTime())) return '';
  const t = `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  return num(t);
}

export async function render({ tx, ask, render: rerender }) {
  const r = await ask('mind-heart');
  const heart = (r.ok && r.heart) || { feelings: [], needs: [], reasons: [], sensitivity: {}, valence: 0, energy: 0, bond: 0 };
  const engine = !!(r.ok && r.engine);
  const redraw = () => rerender(true);

  const feelings = (heart.feelings || []).filter((f) => f.id !== 'calm' && f.value >= SHOWN);
  const lead = feelings[0] && feelings[0].value >= LEADS ? feelings[0] : null;   // a faint feeling leads nothing: she is calm
  const head = h('div', { class: 'hr-head' },
    h('span', { class: 'label', id: 'heart-now-label', text: tx('heartNow') }),
    chips(
      lead ? chip(`${tx('heartLeads')}: ${word(tx, 'heartF_', lead.id)}`, 'accent') : chip(tx('heartCalmNow')),
      chip(`${tx('heartFace')}: ${heart.face ? word(tx, 'heartF_', heart.dominant) : tx('heartFaceIdle')}`)));
  head.querySelector('.m-chips').id = 'heart-lead';

  const list = feelings.length
    ? h('div', { class: 'hr-list', id: 'heart-feelings', role: 'list', 'aria-labelledby': 'heart-now-label' },
      ...feelings.map((f) => { const row = barRow(word(tx, 'heartF_', f.id), f.value, `heart-f-${f.id}`); row.setAttribute('role', 'listitem'); return row; }))
    : h('p', { class: 'desc', id: 'heart-feelings', text: tx('heartCalmNow') });

  const status = h('p', { class: `hr-status ${state.statusKind}`, id: 'heart-status', role: 'status', 'aria-live': 'polite', text: state.status || '' });
  async function calm() {
    const res = await ask('mind-heart-calm');
    state.status = res.ok ? tx('heartCalmDone') : tx('heartCalmFailed');
    state.statusKind = res.ok ? '' : 'error';
    redraw();
  }

  const needs = (heart.needs || []).map((n) => barRow(word(tx, 'heartN_', n.id), n.value, `heart-n-${n.id}`));
  const reasons = heart.reasons || [];
  const why = reasons.length
    ? group(...reasons.map((x, i) => h('div', { class: 'hr-why', id: `heart-why-${i}` },
      h('span', { class: 'label', text: word(tx, 'heartE_', x.event) }), meta(timeOf(x.at)))))
    : group(note(tx('heartWhyNone')));
  why.id = 'heart-why';

  const levels = tx('heartSensLevels');
  const sens = FAMILIES.map((fam) => {
    const labelId = newId('hs');
    const now = Math.max(0, Math.min(2, Number((heart.sensitivity || {})[fam] ?? 1)));
    const seg = segmented(labelId, levels, now, async (i) => {
      const res = await ask('mind-heart-sensitivity', { family: fam, value: i });
      if (!res.ok) { state.status = tx('heartCalmFailed'); state.statusKind = 'error'; redraw(); }
    }, `heart-sens-${fam}`);
    return h('div', { class: 'row' },
      h('span', { class: 'label-col' }, h('span', { class: 'label', id: labelId, text: tx(`heartFam_${fam}`) }), h('span', { class: 'desc', text: tx(`heartFamHint_${fam}`) })),
      seg);
  });

  return [   // (no null in the list: app.js appends each item as it is)
    title(tx('heartTitle')),
    sub(tx('heartSub')),
    engine ? null : h('p', { class: 'note hr-off', id: 'heart-off', text: tx('heartOff') }),
    card(head, list,
      h('div', { class: 'hr-actions' }, ghost(tx('heartCalmBtn'), calm, { id: 'heart-calm' })),
      status),
    section(tx('heartMood')),
    card(
      scaleRow(tx('heartValence'), heart.valence, tx('heartValenceLow'), tx('heartValenceHigh'), 'heart-valence'),
      scaleRow(tx('heartEnergy'), heart.energy, tx('heartEnergyLow'), tx('heartEnergyHigh'), 'heart-energy'),
      barRow(tx('heartBond'), heart.bond, 'heart-bond')),
    section(tx('heartNeeds')),
    card(...needs),
    section(tx('heartWhy')),
    h('p', { class: 'note hr-note', text: tx('heartWhySub') }),
    why,
    section(tx('heartSens')),
    group(...sens, note(tx('heartSensSub'))),
  ].filter(Boolean);
}
