// «عقلي» (0.14 stream A; mockup PSettingsBrain): her status, what she does by herself, what she learns from (each
// opt-in), her voice, and the PC (unload, GPU, backend + the optional CUDA pack). Every change saves at once.
import { h, title, sub, section, group, switchRow, row, segmented, note, ghost, input, newId } from '../controls.js';
import { mount } from '../sahar-preview.js';
import { getLang } from '../i18n.js';
import { toArabicIndic } from '../digits.js';
import { hand, HAND, chip, chips, card, meta, item } from '../mind-ui.js';
import { startPoll, stopPoll } from '../poll.js';
import '../strings/mind-runtime.js';
import '../strings/eyes.js';
import { netLine } from '../net-use.js';

const lower = (v) => String(v ?? '').toLowerCase();
const LEVELS = ['often', 'normal', 'rare', 'off'];
const UNLOAD = [1, 5, 15, 30];
const BACKENDS = ['auto', 'vulkan', 'cuda'];
let preview = null;

export function leave() {
  if (preview) preview.destroy();
  preview = null;
  stopPoll('eyes');
}

const num = (n) => (getLang() === 'ar' ? toArabicIndic(String(n)).replace('.', '٫') : String(n));
const gb = (bytes) => num(Math.round(bytes / 1e7) / 100);
const mb = (bytes) => (getLang() === 'ar' ? `${num(Math.round(bytes / 1e6))} ميغا` : `${Math.round(bytes / 1e6)} MB`);
const EYES_PROJECTOR = 990372672;
const EVERY = [1, 2];
const eyesNote = { text: '' };

/** A program name for «ما تطلّعي عليهن»: trimmed, lower case, no ".exe"; null for a path or nothing. */
export function appName(text) {
  const t = String(text ?? '').trim();
  if (!t || t.length > 64 || /[\\/:]/.test(t) || /[\u0000-\u001f]/.test(t)) return null;
  return t.toLowerCase().replace(/\.exe$/, '');
}

/** 0.24 «عيوني»: on/off, how often, the vision file, pause, his blocklist, the online model, what never leaves. */
async function eyesSection({ S, tx, set, ask, render: rerender }) {
  const v = S.value;
  const r = await ask('mind-eyes');
  const e = (r.ok && r.eyes) || null;
  const redraw = () => rerender(true);
  if (e && e.state === 'downloading') startPoll('eyes', redraw, 2000); else stopPoll('eyes');

  const on = switchRow(tx('eyesOn'), tx('eyesOnHint', { size: mb(EYES_PROJECTOR) }), !!v.eyesOn, async (next) => {
    const res = await set('eyesOn', next);
    if (!res.ok) on.set(!next);
    setTimeout(redraw, 600);
  }, 'eyesOn');
  on.id = 'eyes-on';

  const file = !e ? tx('eyesFileMissing')
    : e.state === 'done' || e.ready ? tx('eyesFileReady')
      : e.state === 'downloading' ? tx('eyesFileGetting', { done: mb(e.done), total: mb(e.bytes) })
        : e.state === 'failed' || e.state === 'mismatch' ? tx('eyesFileFailed') : tx('eyesFileMissing');
  const fileRow = h('div', { class: 'row', id: 'eyes-file' },
    h('span', { class: 'label', text: tx('eyesFile') }), h('span', { class: 'desc', id: 'eyes-file-state', text: file }));

  const everyId = newId('ev');
  const every = row(tx('eyesEvery'), segmented(everyId, tx('eyesEveryChoices'), Math.max(0, EVERY.indexOf(v.eyesEveryMinutes ?? 2)),
    (i) => set('eyesEveryMinutes', EVERY[i]), 'eyes-every'), { desc: tx('eyesEveryHint'), labelId: everyId });

  // Pause: an hour, until tomorrow, or back now (the engine keeps the time; the page shows it).
  const until = r.ok && r.paused && r.pausedUntil ? new Date(r.pausedUntil) : null;
  const time = until ? until.toLocaleTimeString(getLang() === 'ar' ? 'ar-SY' : 'en-GB', { hour: '2-digit', minute: '2-digit' }) : '';
  const pause = async (minutes) => { await ask('mind-eyes-pause', { minutes }); redraw(); };
  const pauseRow = h('div', { class: 'row', id: 'eyes-pause' },
    h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx('eyesPause') }),
      until ? h('span', { class: 'desc', id: 'eyes-paused', text: tx('eyesPausedTill', { time }) }) : null),
    until
      ? h('span', { class: 'btn-row' }, ghost(tx('eyesResume'), () => pause(0), { id: 'eyes-resume' }))
      : h('span', { class: 'btn-row' }, ghost(tx('eyesPauseHour'), () => pause(60), { id: 'eyes-pause-hour' }),
        ghost(tx('eyesPauseDay'), () => pause(1440), { id: 'eyes-pause-day' })));

  // His blocklist: names only (a path is refused here and by her settings).
  const apps = Array.isArray(v.eyesBlockedApps) ? v.eyesBlockedApps : [];
  const field = input({ id: 'eyes-block-input', placeholder: 'whatsapp', label: tx('eyesBlocked') });
  const message = h('span', { class: 'desc', id: 'eyes-block-message', 'aria-live': 'polite', text: eyesNote.text });
  const add = async () => {
    const name = appName(field.value);
    if (!name) { eyesNote.text = tx('eyesBlockedBad'); message.textContent = eyesNote.text; return; }
    eyesNote.text = '';
    const res = await set('eyesBlockedApps', [...apps.filter((a) => a !== name), name]);
    if (res.ok) redraw();
  };
  field.addEventListener('keydown', (ev) => { if (ev.key === 'Enter') { ev.preventDefault(); add(); } });
  const list = apps.length
    ? h('span', { class: 'm-chips', id: 'eyes-block-list' }, ...apps.map((a) => h('button', {
      class: 'm-chip hv', type: 'button', dir: 'ltr', 'aria-label': tx('eyesBlockedRemove', { name: a }), text: `${a} ✕`,
      onclick: async () => { const res = await set('eyesBlockedApps', apps.filter((x) => x !== a)); if (res.ok) redraw(); },
    })))
    : h('span', { class: 'desc', id: 'eyes-block-list', text: tx('eyesBlockedNone') });
  const blockRow = h('div', { class: 'row', id: 'eyes-block' },
    h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx('eyesBlocked') }), h('span', { class: 'desc', text: tx('eyesBlockedHint') }), list, message),
    h('span', { class: 'btn-row' }, field, ghost(tx('eyesBlockedAdd'), add, { id: 'eyes-block-add' })));

  // «شو عالشاشة؟ أونلاين»: the OpenRouter vision model (any id; empty = none).
  const model = input({ id: 'eyes-online-model', placeholder: 'google/gemma-3-27b-it:free', value: v.eyesOnlineModel ?? '', label: tx('eyesOnline') });
  model.setAttribute('dir', 'ltr');
  model.addEventListener('change', async () => { await set('eyesOnlineModel', model.value.trim()); });
  const onlineRow = h('div', { class: 'row', id: 'eyes-online' },
    h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx('eyesOnline') }), h('span', { class: 'desc', text: tx('eyesOnlineHint') })),
    e && e.onlineReady ? h('span', { class: 'm-chip accent', text: tx('eyesOnlineReady') }) : null, model);

  return [
    section(tx('eyesGroup'), 'eyes-title'),
    h('p', { class: 'note', id: 'eyes-sub', text: tx('eyesSub') }),
    group(...[on, fileRow, e && !e.fits ? note(tx('eyesNoFit')) : null, every, pauseRow].filter(Boolean)),
    group(blockRow, onlineRow, h('p', { class: 'note', id: 'eyes-never', text: tx('eyesNever') })),
  ];
}

export async function render(ctx) {
  const { S, tx, set, ask, reduced } = ctx;
  leave();
  const v = S.value;
  const st = await ask('mind-status');
  const models = st.ok && st.models ? st.models.models : [];
  const active = models.find((m) => m.id === (st.models && st.models.active));
  const stage = h('div', { class: 'mr-preview', id: 'brain-preview' });
  preview = await mount(stage, { size: 84, reduced });

  const line = active ? (v.mindEnabled ? netLine(v, tx, 'brainOnLocal', 'brainOnNet') : tx('brainPaused')) : tx('brainOff');   // 0.25 bug 21: truthful
  const status = card(h('div', { class: 'mr-status' }, stage,
    h('div', { class: 'm-text' },
      h('span', { class: 'mr-status-line', id: 'brain-line', text: line }),
      active ? meta(`${active.name} · ${active.quant || ''}`.trim(), { dir: 'ltr' }) : null,
      active ? chips(chip(lower(v.mindBackend) === 'cpu' || !v.mindUseGpu ? tx('chipCpu') : tx('chipGpu'), 'accent'),
        active.bench ? chip(tx('chipTps', { n: num(Math.round(active.bench.tokPerSec)) })) : null) : null),
    ghost(active ? tx('brainChangeModel') : tx('brainGetModel'), () => window.sahar.nav('models'), { id: 'brain-models' })));

  const sw = (key, label, hint) => switchRow(tx(label), tx(hint), !!v[key], (on) => set(key, on), key);

  const initId = newId('ini');
  const level = Math.max(0, LEVELS.indexOf(lower(v.mindInitiative)));
  const rules = [['shield', 'ruleAsk', 'ruleAskHint'], ['terminal', 'ruleClaude', 'ruleClaudeHint'], ['blocked', 'ruleNever', 'ruleNeverHint']]
    .map(([icon, a, b]) => item({ icon: HAND[icon], line: tx(a), under: [h('span', { class: 'desc', text: tx(b) })] }));

  const voiceId = newId('vo');
  const voice = lower(v.mindVoice) === 'self' ? 1 : 0;
  const voiceHint = h('span', { class: 'desc', id: 'voice-hint', text: voice ? tx('voiceSelf') : tx('voiceComplementary') });

  const unloadId = newId('un');
  const backendId = newId('be');
  const backend = Math.max(0, BACKENDS.indexOf(lower(v.mindBackend)));
  const cudaReady = !!(st.ok && st.cudaInstalled);
  const backendHint = h('span', { class: 'desc', id: 'backend-hint' });
  const cudaBtn = ghost(tx('cudaGet'), async () => { await ask('mind-download', { op: 'start', model: 'runtime-cuda' }); }, { id: 'cuda-get' });
  function showBackend(i) {
    backendHint.textContent = i === 2 ? (cudaReady ? tx('backendCudaReady') : tx('backendCudaHint', { size: gb(st.cudaBytes || 0) })) : tx('backendHint');
    cudaBtn.hidden = !(i === 2 && !cudaReady);
  }
  showBackend(backend);

  return [
    title(tx('pageBrain')),
    sub(tx('brainSub')),
    status,
    section(tx('groupSelf')),
    group(
      sw('mindSelfActions', 'swSelf', 'swSelfHint'),
      row(tx('initLabel'), segmented(initId, tx('initLevels'), level, (i) => set('mindInitiative', LEVELS[i]), 'initiative'), { desc: tx('initHint'), labelId: initId }),
      h('div', { class: 'm-sep' }),
      ...rules),
    ...(await eyesSection(ctx)),   // 0.24 «عيوني»: her local brain sees
    section(tx('groupLearn')),
    group(
      sw('mindLearnChats', 'swLearnChats', 'swLearnChatsHint'),
      sw('mindLearnImports', 'swLearnImports', 'swLearnImportsHint'),
      sw('mindLearnExamples', 'swLearnExamples', 'swLearnExamplesHint'),
      sw('mindLearnMusic', 'swLearnMusic', 'swLearnMusicHint'),
      note(tx('learnNote'))),
    section(tx('groupVoice')),
    group(h('div', { class: 'row' },
      h('span', { class: 'label-col' }, h('span', { class: 'label', id: voiceId, text: tx('voiceLabel') }), voiceHint),
      segmented(voiceId, tx('voices'), voice, (i) => { voiceHint.textContent = i ? tx('voiceSelf') : tx('voiceComplementary'); set('mindVoice', i ? 'self' : 'complementary'); }, 'voice'))),
    section(tx('brainGroupDevice')),
    group(
      row(tx('unloadLabel'), segmented(unloadId, tx('unloadChoices'), Math.max(0, UNLOAD.indexOf(v.mindUnloadMinutes)), (i) => set('mindUnloadMinutes', UNLOAD[i]), 'unload'),
        { desc: tx('unloadHint'), labelId: unloadId }),
      sw('mindUseGpu', 'swGpu', 'swGpuHint'),
      h('div', { class: 'row' },
        h('span', { class: 'label-col' }, h('span', { class: 'label', id: backendId, text: tx('backendLabel') }), backendHint),
        segmented(backendId, tx('backends'), backend, (i) => { showBackend(i); set('mindBackend', BACKENDS[i]); }, 'backend'),
        cudaBtn)),
  ];
}
