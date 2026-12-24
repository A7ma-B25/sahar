// «المقر» (2أ, docs/superpowers/specs/2026-12-24-sahar-live-island-design.md): the research island alive, from her real jobs only.
// The drawing (hq/scene.js with three.js) comes when the page opens; it is told the news and gives back presses. The same facts are
// always here as plain buttons: out of sight while the island lives (they show once the keyboard is on them), and under the still
// picture when it may not live: «حركة أقل», no 3D, a tired computer. Nothing here is a board of numbers.
import { h, title } from '../controls.js';
import { startPoll, stopPoll } from '../poll.js';
import { tell } from '../bridge.js';
import { getLang } from '../i18n.js';
import { shown } from '../digits.js';
import { asked, nowKey, wordKey } from '../../hq/logic.js';
import '../strings/jobs.js';   // jbOpenFailed, jbActFailed: her lines when a result does not open
import '../strings/hq.js';

/** A finished report opens by the request «شغلي» already has: the one place that names it. */
const openReport = (ask, id) => ask('jobs.open', { job: id });
const OPENED = 'hq-opened';   // on the disk: the number of the last report he opened, never a word (both ways to forget clear it: privacy.js)

const STILL = 'hq/research.jpg';
const PARTS = {
  island: async () => (await fetch('hq/research.json')).json(),
  open: async (...a) => (await import('../../hq/scene.js')).openIsland(...a),
};
const NOBODY = { staff: [], run: null, approvals: 0 };   // she does not know: nobody is shown at work

let gen = 0;         // the newest draw: an older one's answers are dropped
let ui = null;       // the parts on screen now
let news = null;     // the last full news
let misses = 0;      // answers in a row that did not come: her engine may be late, so what is shown stays for a while
const PATIENCE = 4;
let said = null;     // a refusal just given to a press: {text, polls} (it stays for a few polls)
let live = null;     // this visit's island: {el, island, alive}; a re-draw moves it into the new page
let over = false;    // it gave up: the still picture for the rest of the visit
let picked = null;   // whose card is open

/** The number of the report that would open now, or null. An older engine has no `ready`: its last request's then. */
const reportOf = (n) => (n?.ready !== undefined ? n.ready : n?.run?.report ? n.run.id : null);
/** What the island is told: the news, and whether a report is new, already opened (it lies there quietly) or none. */
function forIsland() {
  const id = reportOf(news);
  return { ...(news ?? NOBODY), report: id && (id === localStorage.getItem(OPENED) ? 'opened' : 'new') };
}

export function leave() {
  gen++;
  stopPoll('hq');
}
/** He goes to another page: the island closes, and the next visit starts afresh. */
export function away() {
  leave();
  finish('left');
  ui = news = said = picked = null;
  misses = 0;
  over = false;
}
/** The window is closing: its numbers are told first. */
export async function flush() { if (live?.island) count(live.island, 'left'); }

function count(island, end) {
  const n = island.numbers();
  if (n.frames > 0) tell('hq-frames', { ...n, end });   // numbers and one fixed word, for settings.log
}
function finish(end) {
  const was = live;
  live = null;
  if (!was?.island) return;
  count(was.island, end);
  was.island.close();
}

/** Opens the living island, once a visit. Whatever goes wrong, the still picture is already there. */
async function wake(parts, words, pick) {
  const me = live = { el: h('div', { class: 'hq-live', 'aria-hidden': 'true' }), island: null, alive: false };
  try {
    const island = await parts.island();
    const opened = await parts.open(me.el, island, {
      base: 'hq/', words,
      on: { pick, alive() { me.alive = true; ui?.show(); }, stop(why) { finish(why); over = true; ui?.show(); } },
    });
    if (live !== me) { opened.close(); return; }   // he left while it was opening
    me.island = opened;
    if (news) opened.tell(forIsland());
  } catch {
    if (live !== me) return;
    live = null;
    over = true;
    ui?.show();
  }
}

function take(r) {
  misses = r.ok ? 0 : misses + 1;
  if (r.ok ? r.same : misses < PATIENCE) return;
  news = r.ok ? r : null;
  live?.island?.tell(forIsland());
}

export async function render({ tx, ask, reduced, parts = PARTS }) {
  leave();
  const my = gen, calm = reduced();
  if (calm) finish('left');

  async function pick(p) {
    said = null;
    picked = p?.kind === 'staff' && p.id !== picked ? p.id : null;
    if (p?.kind === 'ask') { window.sahar.nav('approvals'); return; }
    const id = reportOf(news);
    if (p?.kind === 'report' && id) {
      const r = await openReport(ask, id);
      if (r.ok) {
        localStorage.setItem(OPENED, id);
        live?.island?.tell(forIsland());
      } else said = { text: tx(r.error === 'no-card' ? 'jbOpenFailed' : 'jbActFailed'), polls: 5 };
    }
    ui?.show();
  }
  const words = { staff: (s) => { const key = wordKey(s); return key && tx(key); }, get ask() { return tx('hqAsk'); }, get report() { return tx('hqReport'); } };
  if (!calm && !over && !live) wake(parts, words, pick);

  // ---- the stage: the still picture, the island over it, and his card ----
  const line = h('p', { class: 'hq-line', id: 'hq-line', role: 'status', 'aria-live': 'polite', dir: 'auto' });
  const back = h('button', { class: 'hq-back', id: 'hq-back', type: 'button', text: tx('hqBack'), onclick: () => live?.island?.home() });
  const name = h('span', { class: 'label' }), about = h('span', { class: 'desc pr' }), now = h('span', { class: 'hq-now' });
  const card = h('div', { class: 'hq-card', id: 'hq-card', 'aria-live': 'polite' },
    h('div', { class: 'hq-card-text' }, name, about, now),
    h('button', { class: 'm-icon-btn hv', id: 'hq-close', type: 'button', 'aria-label': tx('hqClose'), onclick: () => pick(null) }, '×'));
  const still = h('img', { class: 'hq-still', src: STILL, alt: tx('hqIsland'), onerror: () => still.remove() });
  const stage = h('div', { class: 'hq-stage', id: 'hq-stage' }, still, live?.el, back, card);

  // ---- the same as plain buttons ----
  const action = (id, key, kind) => h('li', { id: `${id}-row` }, h('button', { class: 'switch-row hv', id, type: 'button', onclick: () => pick({ kind }) }, h('span', { class: 'action-label', text: tx(key) })));
  const asks = action('hq-ask', 'hqAsk', 'ask'), report = action('hq-report', 'hqReport', 'report');
  const list = h('ul', { class: 'group hq-list', id: 'hq-list', 'aria-label': tx('hqStaff') }, asks, report);
  const rows = new Map();
  function row(s) {
    const does = h('span', { class: 'desc' }), more = h('p', { class: 'desc hq-more pr', text: s.line });
    more.hidden = true;
    const b = h('button', { class: 'switch-row hv', id: `hq-who-${s.id}`, type: 'button', 'aria-expanded': 'false', onclick: () => {
      more.hidden = !more.hidden;
      b.setAttribute('aria-expanded', more.hidden ? 'false' : 'true');
    } }, h('span', { class: 'label', text: s.name }), does);
    list.append(h('li', {}, b, more));
    rows.set(s.id, does);
  }

  const root = h('div', { class: 'hq', id: 'hq' }, line, stage, list);
  ui = {
    show() {
      const mode = calm || over ? 'still' : live?.alive ? 'live' : 'coming';
      root.setAttribute('data-mode', mode);
      back.hidden = mode !== 'live';
      const q = asked(news), question = q && getLang() === 'ar' ? shown(q) : q;
      const text = said?.text ?? (misses >= PATIENCE ? tx('hqNoNews') : !news ? '' : news.mind === false ? tx('hqAsleep') : question || tx('hqIdle'));
      if (line.textContent !== text) line.textContent = text;   // a screen reader hears it only when it changes
      for (const s of news?.staff ?? []) if (!rows.has(s.id)) row(s);
      for (const [id, does] of rows) does.textContent = news ? tx(nowKey(news.staff.find((s) => s.id === id))) : '';
      asks.hidden = !(news?.approvals > 0);
      report.hidden = !reportOf(news);
      const who = mode === 'live' && news?.staff.find((s) => s.id === picked);
      card.hidden = !who;
      if (who) [name.textContent, about.textContent, now.textContent] = [who.name, who.line, tx(nowKey(who))];
    },
  };
  ui.show();

  async function refresh() {
    const r = await ask('hq', { since: news?.rev ?? 0 });
    if (my !== gen) return;
    if (said && --said.polls <= 0) said = null;
    take(r);
    ui.show();
  }
  refresh().catch(() => {}).then(() => { if (my === gen) startPoll('hq', refresh, 1500); });   // the page never waits for her
  return [title(tx('pageHq')), root];
}
