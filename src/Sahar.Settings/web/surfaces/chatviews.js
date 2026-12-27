// The chat window as pure views (model → tree): thread, conversation list, empty state.
import { h } from './h.js';
import { icon } from './icons.js';
import { md } from './md.js';

function header(m, emit) {
  return h('header', { 'data-drag': '1' },
    h('span', { cls: 'face' }, h('img', { src: '../sahar/sahar.svg', alt: '' })),
    h('span', { cls: 'who' }, h('b', null, m.name), h('span', { cls: m.typing ? 'ell typing' : 'ell' }, m.typing ? m.labels.typing : m.status)),
    // 0.17: the brain chip (only when online can answer): a tap switches the chat's brain.
    m.brain && m.brain.show ? h('button', { cls: `brainchip ${m.brain.value}`, 'data-id': 'brain', title: m.brain.hint, 'aria-label': m.brain.hint,
      on: { click: () => emit('brain', m.brain.value === 'online' ? 'local' : 'online') } }, m.brain.value === 'online' ? m.brain.online : m.brain.local) : null,
    h('button', { cls: 'ib hv', 'aria-label': m.labels.all, title: m.labels.all, 'data-id': 'all', on: { click: () => emit('all') } }, icon('menu', 20)),
    h('button', { cls: 'ib hv', 'aria-label': m.labels.new, title: m.labels.new, 'data-id': 'new', on: { click: () => emit('new') } }, icon('compose', 20)),
    h('button', { cls: 'ib hv', 'aria-label': m.labels.close, title: m.labels.close, 'data-id': 'close', on: { click: () => emit('close') } }, icon('x', 20)));
}

// 0.27 Jarvis: the research result card (spec §1.4, §5.5) in her tool-card style. Web text is plain text (never markdown,
// never a link): «افتح المصدر» asks her by the source's ref, and she opens it with the web.open rule; options go by index (n).
function researchCard(x, emit) {
  const r = x.research, L = r.labels;
  const go = (action, arg) => () => emit('research', `${x.id}:${action}:${arg}`);
  const list = (label, items) => (items && items.length ? h('div', { cls: 'rlist' }, h('span', { cls: 'rl' }, label), h('ul', null, items.map((t) => h('li', null, t)))) : null);
  const option = (o) => h('div', { cls: `ropt${o.recommended ? ' rec' : ''}${o.chosen ? ' chosen' : ''}`, 'data-opt': o.id },
    h('b', { cls: 'rtitle' }, o.title, o.recommended ? h('span', { cls: 'rbadge rec' }, icon('star', 12), L.why) : null),
    o.summary ? h('p', null, o.summary) : null,
    list(L.pros, o.pros), list(L.cons, o.cons),
    h('div', { cls: 'rsrcs' }, h('span', { cls: 'rl' }, L.sources), o.sources.map((src) => h('div', { cls: 'rsrc' },
      h('span', { cls: `rbadge ${src.badge}` }, src.badgeText),
      h('span', { cls: 'rhost' }, src.host),
      h('button', { cls: 'sec', 'data-id': `open-${x.id}-${src.ref}`, on: { click: go('open', src.ref) } }, L.open),
      h('q', null, src.quote)))),
    h('div', { cls: 'row2' },
      o.chosen ? h('span', { cls: 'rbadge ok' }, icon('check', 14), L.chosen)
        : r.choice ? null : h('button', { cls: 'pri', 'data-id': `pick-${x.id}-${o.n}`, on: { click: go('pick', o.n) } }, icon('check', 15), L.pick),
      h('button', { cls: 'sec', 'data-id': `deeper-${x.id}-${o.n}`, on: { click: go('deeper', o.n) } }, icon('search', 15), L.deeper)));
  return h('div', { cls: 'toolcard research', 'data-msg': x.id, role: 'group', 'aria-label': L.label },
    h('span', { cls: 'lab' }, icon('search', 14), L.label),
    h('p', { cls: 'rhead' }, x.text),
    r.raw ? [h('span', { cls: 'rbadge warn' }, r.rawBadge), h('p', null, r.raw)] : null,
    // spec §7: «بكرا؟» — two buttons until he answers, then his answer as a receipt
    r.ask ? (r.ask.answer
      ? h('span', { cls: 'receipt' }, h('span', { style: 'display:flex' }, icon(r.ask.answer === 'tomorrow' ? 'check' : 'x', 15)), r.ask.answerText)
      : h('div', { cls: 'row2' },
        h('button', { cls: 'pri', 'data-id': `tomorrow-${x.id}`, on: { click: go('tomorrow', '-') } }, icon('clock', 15), r.ask.yes),
        h('button', { cls: 'sec', 'data-id': `no-${x.id}`, on: { click: go('no', '-') } }, r.ask.no))) : null,
    (r.options || []).map(option),
    r.why ? h('p', { cls: 'rwhy' }, h('b', null, L.why + ': '), r.why) : null,
    list(L.gaps, r.gaps),
    r.options && r.options.length ? h('div', { cls: 'row2' },
      h('button', { cls: 'sec', 'data-id': `save-${x.id}`, disabled: r.saved ? true : null, on: { click: go('save', '-') } }, icon(r.saved ? 'check' : 'note', 15), r.saved ? L.saved : L.save)) : null);
}

// 0.32.1 the web answer card: each item with its source number, then the sources (title, host, date). Plain text, never a
// link: «افتح المصدر» names the source by index and she opens it with the web.open rule.
function findCard(x, emit) {
  const f = x.find, L = f.labels;
  const go = (action, arg) => () => emit('find', `${x.id}:${action}:${arg}`);
  return h('div', { cls: 'toolcard research find', 'data-msg': x.id, role: 'group', 'aria-label': L.label },
    h('span', { cls: 'lab' }, icon('search', 14), L.label),
    f.partial ? h('span', { cls: 'rbadge warn' }, f.head) : null,
    (f.items || []).map((i) => h('div', { cls: 'fitem' },
      h('p', null, h('span', { cls: 'rbadge fnum num' }, i.n), ' ', i.text),
      i.quote ? h('q', null, i.quote) : null)),
    h('div', { cls: 'rsrcs' }, h('span', { cls: 'rl' }, L.sources), (f.sources || []).map((s) => h('div', { cls: 'rsrc' },
      h('span', { cls: 'rbadge fnum num' }, s.n),
      h('span', null, s.title),
      h('span', { cls: 'rhost' }, s.host),
      h('span', { cls: 'num' }, s.date),
      h('button', { cls: 'sec', 'data-id': `open-${x.id}-${s.ref}`, on: { click: go('open', s.ref) } }, L.open)))),
    h('div', { cls: 'row2' },
      h('button', { cls: 'sec', 'data-id': `deeper-${x.id}`, on: { click: go('deeper', '-') } }, icon('search', 15), L.deeper)));
}

// 2د the department's report card: its summary lines are plain text (never markdown, never a link); «افتح التقرير» and «في غلط»
// name the card only — the engine knows the file and the run. After «في غلط» his «شو الغلط؟» (≤300) goes with «ابعت».
// 1ج: what he is typing in «شو الغلط؟», by report: any line of hers redraws the whole chat.
const whys = new Map();

function teamCard(x, emit) {
  const t = x.team, L = t.labels;
  const go = (action, arg) => () => emit('team', `${x.id}:${action}:${arg}`);
  return h('div', { cls: 'toolcard research team', 'data-msg': x.id, role: 'group', 'aria-label': L.label },
    h('span', { cls: 'lab' }, icon('search', 14), L.label),
    h('p', { cls: 'rhead' }, x.text),
    h('ul', { cls: 'tsum' }, (t.summary || []).map((s) => h('li', null, s))),
    h('div', { cls: 'row2' },
      t.nofile ? null : h('button', { cls: 'pri', 'data-id': `open-${x.id}`, on: { click: go('open', '-') } }, icon('note', 15), L.open),   // F5: no file, no «افتح»
      t.wrong || t.core ? null : h('button', { cls: 'sec', 'data-id': `wrong-${x.id}`, on: { click: go('wrong', '-') } }, L.wrong)),
    t.wrong ? h('span', { cls: 'receipt' }, h('span', { style: 'display:flex' }, icon('check', 15)), L.noted) : null,
    t.wrong && !t.whySent ? h('div', { cls: 'row2' },
      h('input', { 'data-id': `why-${x.id}`, placeholder: L.why, 'aria-label': L.why, maxlength: t.whyMax || 300, value: whys.get(t.run) ?? '', on: { input: (e) => { whys.set(t.run, e.target.value); } } }),
      h('button', { cls: 'pri', 'data-id': `send-${x.id}`, on: { click: () => { const why = whys.get(t.run) ?? ''; if (!why.trim()) return; whys.delete(t.run); emit('team', `${x.id}:why:${why.slice(0, t.whyMax || 300)}`); } } }, L.send)) : null,
    t.whySent ? h('span', { cls: 'rbadge ok' }, icon('check', 14), L.sent) : null);
}

function message(x, first, emit) {
  if (x.kind === 'team' && x.team) return teamCard(x, emit);
  if (x.kind === 'research' && x.research) return researchCard(x, emit);
  if (x.kind === 'find' && x.find) return findCard(x, emit);
  if (x.kind === 'draft') {
    return h('div', { cls: 'draft', 'aria-label': x.draft.label, 'data-msg': x.id },
      h('span', { cls: 'lab' }, icon('pen', 14), x.draft.label),
      h('p', null, x.text),
      h('div', { cls: 'row2' },
        h('button', { cls: 'sec', 'data-id': 'copy-' + x.id, on: { click: () => emit('copy', x.id) } }, icon(x.draft.copied ? 'check' : 'copy', 15), x.draft.copied ? x.draft.copiedLabel : x.draft.copy),
        h('span', null, x.draft.note)));
  }
  // 0.19: a tool's own words (plain text, never markdown: no links), her picture, her voice clip.
  if (x.kind === 'tool') {
    return h('div', { cls: 'toolcard', 'data-msg': x.id, role: 'note', 'aria-label': x.tool.label },
      h('span', { cls: 'lab' }, icon('terminal', 14), x.tool.label),
      h('p', null, x.text));
  }
  if (x.kind === 'image' || x.kind === 'voice') {
    const folder = h('button', { cls: 'sec', 'data-id': 'folder-' + x.id, on: { click: () => emit('open-folder') } }, icon('folder', 15), x.open);
    if (x.kind === 'image') {
      return h('div', { cls: 'mediacard', 'data-msg': x.id },
        h('img', { cls: 'pic', src: x.src, alt: x.alt || '' }),
        h('div', { cls: 'row2' }, folder));
    }
    const toggle = (e) => {
      const card = e && e.currentTarget && e.currentTarget.closest('.mediacard');
      const a = card && card.querySelector('audio');
      if (!a) return;
      if (a.paused) a.play(); else a.pause();
    };
    return h('div', { cls: 'mediacard voice', 'data-msg': x.id },
      h('div', { cls: 'row2' },
        h('button', { cls: 'pri btn small play', 'data-id': 'play-' + x.id, 'aria-label': x.play, title: x.play, on: { click: toggle } }, icon('play', 16), x.play),
        h('span', { cls: 'lab' }, icon('music', 14), x.label),
        folder),
      h('audio', { src: x.src, preload: 'metadata' }));
  }
  const cls = `msg ${x.who === 'me' ? 'me' : 'her'}${first ? ' first' : ''}`;
  return h('div', { cls, 'data-msg': x.id, 'data-who': x.who },
    x.kind === 'ask' ? h('p', null, x.text) : x.who === 'her' ? h('div', { cls: 'md' }, md(x.text)) : x.text,
    x.receipt ? h('span', { cls: 'receipt' }, h('span', { style: 'display:flex' }, icon(x.receipt.icon || 'clock', 15)), x.receipt.text) : null,
    x.kind === 'ask' && x.ask && !x.ask.answered ? h('div', { cls: 'askbtns' },
      h('button', { cls: 'pri btn small', 'data-id': 'yes-' + x.id, on: { click: () => emit('ask', x.id + ':yes') } }, x.ask.yes),
      h('button', { cls: 'sec btn small', 'data-id': 'no-' + x.id, on: { click: () => emit('ask', x.id + ':no') } }, x.ask.no)) : null,
    x.brain ? h('span', { cls: `brainbadge ${x.brainId || ''}`, 'data-brain': x.brainId || '' }, x.brain) : null);
}

/** 0.41.4: his typing tells the engine (it warms her local brain), at most once per half minute. */
export const TYPED_EVERY = 30000;
export const typedDue = (last, now) => now - last >= TYPED_EVERY;

export function threadView(m, st, emit) {
  const inner = [];
  for (const day of m.days || []) {
    inner.push(h('div', { cls: 'day' }, day.label));
    for (const g of day.groups) {
      g.msgs.forEach((x, i) => inner.push(message({ ...x, who: g.who }, i === 0, emit)));
      inner.push(h('div', { cls: `time num ${g.who === 'me' ? 'me' : 'her'}` }, g.who === 'me' ? icon('check', 14) : null, g.time));
    }
  }
  if (m.partial) inner.push(h('div', { cls: 'msg her first', 'data-msg': 'partial' }, h('div', { cls: 'md' }, md(m.partial))));
  else if (m.typing) inner.push(h('div', { cls: 'typingdots', 'aria-label': m.labels.typing }, h('span', { cls: 'dot' }), h('span', { cls: 'dot' }), h('span', { cls: 'dot' })));
  return h('div', { cls: 'thread scr', 'data-id': 'thread' }, h('div', { cls: 'inner' }, inner),
    st.newBelow ? h('button', { cls: 'newchip', 'data-id': 'newchip', on: { click: () => emit('bottom') } }, icon('arrowDown', 14), m.labels.newBelow) : null);
}

export function emptyView(m, st, emit) {
  return h('div', { cls: 'chatempty' }, h('img', { src: '../sahar/sahar.svg', alt: '' }),
    h('h3', null, m.empty.title), h('p', null, m.empty.hint),
    h('div', { cls: 'starters' }, m.empty.starters.map((s) => h('button', { cls: 'sec', 'data-id': 'starter', on: { click: () => emit('send', s.text) } },
      h('span', null, icon(s.icon, 16)), s.text))));
}

export function composer(m, st, emit) {
  const v = st.draft || '';
  // «القلب»: who of the seven works now, and his «وقّف»
  const live = m.live ? h('div', { cls: 'live', role: 'status' }, h('span', { cls: 'dot' }), h('span', { cls: 'grow' }, m.live.text), h('button', { cls: 'sec', 'data-id': 'live-stop', on: { click: () => emit('live-stop', '') } }, m.live.stop)) : null;
  return h('footer', null, live, h('div', { cls: 'composer' },
    h('textarea', { rows: 1, 'aria-label': m.labels.composer, placeholder: m.labels.placeholder, maxlength: m.max || 500, 'data-id': 'composer', value: v, spellcheck: 'false' }),
    h('button', { cls: `ib send ${v.trim() ? 'on' : ''}`, 'aria-label': m.labels.send, 'data-id': 'send', disabled: v.trim() ? null : true,
      on: { click: () => emit('send', v) } }, icon('send', 20))));
}

export function listView(m, st, emit) {
  const l = m.list;
  return [h('header', { 'data-drag': '1', style: 'padding:0 16px 0 10px' }, h('h2', null, l.title),
    h('button', { cls: 'ib hv', 'aria-label': m.labels.back, title: m.labels.back, 'data-id': 'back', on: { click: () => emit('all') } }, icon('x', 20))),
  h('div', { style: 'padding:10px 10px 0' }, h('button', { cls: 'sec', 'data-id': 'new', style: 'width:100%;height:42px;border-radius:12px;display:flex;align-items:center;justify-content:center;gap:8px;font-size:15px;font-weight:500;background:var(--soft);color:var(--softInk)',
    on: { click: () => emit('new') } }, icon('compose', 18), m.labels.new)),
  h('div', { cls: 'chats scr', role: 'list' }, (l.sections || []).map((s) => [h('p', { cls: 'grp' }, s.title), s.rows.map((r) => h('button', {
    cls: `crow ${r.sel ? 'sel' : 'hv'}`, role: 'listitem', 'data-id': 'open-' + r.id, on: { click: () => emit('open', r.id), contextmenu: (e) => { e.preventDefault(); emit('menu', r.id); } } },
    st.rename === r.id
      ? h('input', { 'data-id': 'rename', value: r.title, maxlength: 60, style: 'height:36px;font-size:15px;width:100%' })
      : [h('span', { cls: 'l1' }, h('b', { cls: 'ell' }, r.title), h('span', { cls: 'num' }, r.time)), h('span', { cls: 'l2 ell' }, r.last)],
    st.menu === r.id ? h('span', { cls: 'ctx', role: 'menu' },
      st.confirmDelete === r.id
        ? [h('span', { style: 'padding:6px 10px;font-size:13px;color:var(--t2)' }, l.sure),
          h('button', { cls: 'hv', role: 'menuitem', 'data-id': 'delete-yes', on: { click: (e) => { e.stopPropagation(); emit('delete', r.id); } } }, l.deleteYes),
          h('button', { cls: 'hv', role: 'menuitem', 'data-id': 'delete-no', on: { click: (e) => { e.stopPropagation(); emit('menu-close'); } } }, l.no)]
        : [h('button', { cls: 'hv', role: 'menuitem', 'data-id': 'rename-' + r.id, on: { click: (e) => { e.stopPropagation(); emit('rename-start', r.id); } } }, l.rename),
          h('button', { cls: 'hv', role: 'menuitem', 'data-id': 'delete-' + r.id, on: { click: (e) => { e.stopPropagation(); emit('delete-ask', r.id); } } }, l.del)]) : null))])),
  h('div', { cls: `chatfoot ${l.unsaved ? 'unsaved' : ''}` }, icon('lock', 14), l.footer)];
}

export function chatView(m, st, emit) {
  if (m.view === 'list') return h('div', { cls: 'card chat', role: 'dialog', 'aria-label': m.labels.dialog }, listView(m, st, emit));
  const body = m.view === 'empty' ? emptyView(m, st, emit) : threadView(m, st, emit);
  return h('div', { cls: 'card chat', role: 'dialog', 'aria-label': m.labels.dialog }, header(m, emit), body, composer(m, st, emit));
}

/** Review C1: where the thread goes after a render, decided before it is built (so «جديد» is in the same render and
 * nothing renders twice). He at the bottom, or a conversation opening (st.jump): the latest line. Scrolled up and a
 * line arrived: his place stays and «جديد» shows. Changes st.newBelow / st.jump; returns the new count. */
export function afterRender(st, { atBottom, n, lastCount }) {
  if (atBottom || st.jump) { st.newBelow = false; st.jump = false; return { toBottom: true, lastCount: n, again: false }; }
  if (n > lastCount) st.newBelow = true;
  return { toBottom: false, lastCount: n, again: false };
}

/** Review I8: a streamed partial ({partial, typing}) on top of the last full model. */
export function mergePartial(model, p) {
  return { ...model, partial: p.partial ?? null, typing: !!p.typing };
}
