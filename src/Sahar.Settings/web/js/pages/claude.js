// 0.21 «باب Claude» (spec 2026-11-29 §3, §6): the door's three levels, each with one plain sentence; the try level's
// countdown; «متصل هلق»; what it can never do; and the block for Claude's own settings with his real path (copied, never
// written into Claude's config by her). The level is its own bridge message (never a settings key).
import { h, title, sub, section, group, note, ghost, pri } from '../controls.js';
import { getLang } from '../i18n.js';
import { toArabicIndic } from '../digits.js';
import { chip } from '../mind-ui.js';
import '../strings/link.js';
import '../strings/diag-capture.js';
import { startPoll, stopPoll } from '../poll.js';

const LEVELS = [['Off', 'off', 'lkOff', 'lkOffHint'], ['See', 'see', 'lkSee', 'lkSeeHint'], ['Try', 'try', 'lkTry', 'lkTryHint']];
const num = (s) => (getLang() === 'ar' ? toArabicIndic(String(s)) : String(s));
let status = { connected: false, config: null, engine: true, mcpb: false };

export function leave() { stopPoll('link'); }

/** «١:٤٥ ساعة» / «12 دقيقة» left until the try level ends (null when not trying). */
export function left(until, now = Date.now(), tx = (k) => k) {
  if (!until) return null;
  const ms = new Date(until).getTime() - now;
  if (!(ms > 0)) return null;
  const mins = Math.ceil(ms / 60000);
  const hh = Math.floor(mins / 60), mm = mins % 60;
  const ar = getLang() === 'ar';
  // h:mm isolated left-to-right (in the Arabic line «٢:٠٠» otherwise reads as «٠٠:٢»).
  return hh > 0 ? `\u2066${num(hh)}:${num(String(mm).padStart(2, '0'))}\u2069 ${ar ? 'ساعة' : 'h'}` : `${num(mm)} ${ar ? 'دقيقة' : 'min'}`;
}

export async function render({ S, tx, ask }) {
  leave();
  const level = S.value.linkLevel || 'Off';
  const r = await ask('link-status');
  if (r && r.ok) status = { connected: !!r.connected, config: r.config || null, engine: r.engine !== false, mcpb: !!r.mcpb };
  const live = h('div', { class: 'lk-live', id: 'lk-live', 'aria-live': 'polite' });

  function drawLive() {
    const cur = S.value.linkLevel || 'Off';
    const parts = [];
    if (cur !== 'Off') parts.push(chip(status.connected ? tx('lkConnected') : tx('lkWaiting'), status.connected ? 'accent' : null));
    const t = cur === 'Try' ? left(S.value.linkTryUntil) : null;
    if (t) parts.push(h('span', { class: 'desc', id: 'lk-left', text: tx('lkLeft', { t }) }));
    if (!status.engine) parts.push(h('span', { class: 'desc', text: tx('lkNoEngine') }));
    live.replaceChildren(...parts);
    live.hidden = parts.length === 0;
    if (status.connected) live.setAttribute('data-connected', 'true'); else live.removeAttribute('data-connected');
  }

  const applied = h('p', { class: 'desc lk-applied', id: 'lk-applied', 'aria-live': 'polite' });
  async function choose(value) {
    const res = await ask('link-level', { level: value });
    if (res && res.ok && res.value) S.value = res.value;
    // 0.21 review I8: saved but not taken by her now: said plainly (her gate reads the file too, so «مسكّر» holds).
    applied.textContent = res && res.ok && res.applied === false ? tx('lkNotApplied') : '';
    rows.forEach((b) => b.setAttribute('aria-checked', b.dataset.value === (S.value.linkLevel || 'Off') ? 'true' : 'false'));
    drawLive();
  }

  const rows = LEVELS.map(([v, wire, label, hint]) => h('button', {
    class: 'switch-row hv lk-level', type: 'button', role: 'radio', 'aria-checked': v === level ? 'true' : 'false',
    'data-value': v, id: `lk-level-${wire}`, onclick: () => choose(wire),
  },
  h('span', { class: 'switch-text' }, h('span', { class: 'label', text: tx(label) }), h('span', { class: 'desc', text: tx(hint) })),
  h('span', { class: 'radio-ring', 'aria-hidden': 'true' }, h('span', { class: 'radio-dot' }))));

  const levels = group(h('div', { role: 'radiogroup', 'aria-labelledby': 'lk-level-title', class: 'lk-levels' }, ...rows));
  const never = group(h('ul', { class: 'lk-never', id: 'lk-never' }, ...tx('lkNeverList').split('|').map((t) => h('li', { text: t }))));

  const copied = h('span', { class: 'desc', id: 'lk-copied', 'aria-live': 'polite' });
  const copy = ghost(tx('lkCopy'), async () => {
    const text = status.config || '';
    let ok = false;
    try { await navigator.clipboard.writeText(text); ok = true; } catch { ok = false; }
    if (!ok) {
      const ta = h('textarea', { class: 'lk-hidden' });
      ta.value = text;
      document.body.append(ta);
      ta.select();
      try { ok = document.execCommand('copy'); } catch { ok = false; }
      ta.remove();
    }
    copied.textContent = ok ? tx('lkCopied') : '';
  }, { id: 'lk-copy' });
  // 0.21.1: the new way — Claude Desktop's own install dialog for her Sahar.mcpb (an MCP Bundle); the hand-pasted JSON
  // stays behind «طريقة يدوية». Nothing here writes Claude's files.
  const said = h('span', { class: 'desc', id: 'lk-add-said', 'aria-live': 'polite' });
  async function shell(action) {
    const res = await ask('link-mcpb', { action });
    said.textContent = res && res.ok ? (action === 'open' ? tx('lkAdded') : '') : tx('lkAddFailed');
  }
  const extension = status.mcpb
    ? [h('div', { class: 'btn-row' }, pri(tx('lkAdd'), () => shell('open'), { id: 'lk-add' }), said),
      h('div', { class: 'btn-row lk-drag-row' }, h('p', { class: 'desc', id: 'lk-drag', text: tx('lkDrag') }), ghost(tx('lkShow'), () => shell('show'), { id: 'lk-show' }))]
    : [note(tx('lkNoMcpb'))];
  const manual = status.config
    ? h('details', { class: 'lk-manual', id: 'lk-manual' },
      h('summary', { text: tx('lkManual') }),
      h('div', { class: 'lk-manual-body' },
        h('p', { class: 'desc', text: tx('lkHow1') }),
        h('p', { class: 'desc', text: tx('lkHow2') }),
        h('pre', { class: 'lk-json', dir: 'ltr', id: 'lk-json', text: status.config }),
        h('div', { class: 'btn-row' }, copy, copied)))
    : note(tx('lkNoExe'));
  const setup = group(h('div', { class: 'lk-setup' },
    ...extension,
    h('p', { class: 'desc', id: 'lk-dup', text: tx('lkDup') }),
    manual));

  drawLive();
  startPoll('link', async () => {
    const s = await ask('link-status');
    if (s && s.ok) status = { connected: !!s.connected, config: s.config || status.config, engine: s.engine !== false, mcpb: !!s.mcpb };
    drawLive();
  });

  return [
    title(tx('pageClaude')),
    sub(tx('lkSub')),
    section(tx('lkLevel'), 'lk-level-title'),
    levels,
    applied,
    live,
    note(tx('lkChatNote')),
    section(tx('lkNever')),
    never,
    h('p', { class: 'desc', id: 'lk-capture', text: tx('lkCapture') }),
    section(tx('lkSetup')),
    setup,
  ];
}
