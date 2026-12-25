// الاستماع (plan 0.10c Task 7; mockup PSettingsListening): who recites when you play the Quran from her menu.
// 0.23 Mark I-a «صوتي وسمعي» on top: the wake word «سحر», the listening shortcut, the microphone, the kept recordings
// (their size, «امسح التسجيلات» — the audio only) and her hearing file. Text via textContent only.
import { h, title, sub, section, radioRow, note, group, switchRow, select, ghost, dng, kbd } from '../controls.js';
import { getLang } from '../i18n.js';
import { shown } from '../digits.js';
import { fromKeyEvent } from '../shortcut-recorder.js';
import { startPoll, stopPoll } from '../poll.js';
import '../strings/voice.js';

const LATIN = {
  'ar.alafasy': 'Mishary Alafasy', 'ar.abdulbasitmurattal': 'Abdul Basit Abdul Samad', 'ar.husary': 'Mahmoud Khalil Al-Husary',
  'ar.minshawi': 'Mohamed Siddiq Al-Minshawi', 'ar.mahermuaiqly': 'Maher Al-Muaiqly', 'ar.abdurrahmaansudais': 'Abdul Rahman Al-Sudais',
};

const vs = { status: '', statusKind: '', sure: false };
let recorder = null, recording = null;

function stopRecording() {
  if (recorder) document.removeEventListener('keydown', recorder, true);
  if (recording) recording.setAttribute('aria-pressed', 'false');
  recorder = recording = null;
}

export function leave() {
  stopPoll('voice');
  stopRecording();
}

const num = (s) => (getLang() === 'ar' ? shown(String(s)) : String(s));

/** Bytes in his words (KB / MB / GB). */
export function size(bytes) {
  const b = Math.max(0, Number(bytes) || 0);
  const ar = getLang() === 'ar';
  if (b >= 1e9) return num((b / 1e9).toFixed(1)) + (ar ? ' غيغا' : ' GB');
  if (b >= 1e6) return num((b / 1e6).toFixed(1)) + (ar ? ' ميغا' : ' MB');
  return num(Math.max(1, Math.round(b / 1e3))) + (ar ? ' كيلو' : ' KB');
}

/** A shortcut of hers: recorded like the menu's (physical keys), or removed. Its row, and the line under it for a refusal. */
function keyRows(id, setting, label, hint, { S, tx, set }) {
  // A file from before the dictation, where another of hers has the same keys: that one keeps them (SettingsPatch.DictateKey).
  const taken = setting === 'dictateHotkey' && [S.value.menuShortcut, S.value.voiceHotkey].includes(S.value[setting]);
  const key = kbd((!taken && S.value[setting]) || tx('voiceKeyNone'));
  key.id = `${id}-value`;
  const message = h('span', { class: 'desc', id: `${id}-message`, 'aria-live': 'polite' });
  const change = ghost(getLang() === 'ar' ? 'غيّره' : 'Change', () => start(), { id: `${id}-change` });
  const off = ghost(tx('voiceKeyOff'), async () => {
    const res = await set(setting, '');
    if (res.ok) key.textContent = tx('voiceKeyNone');
  }, { id: `${id}-off` });
  function start() {
    const mine = change.getAttribute('aria-pressed') === 'true';
    stopRecording();   // the other one's too: one recorder at a time
    if (mine) return;
    change.setAttribute('aria-pressed', 'true');
    recording = change;
    recorder = async (e) => {
      const got = fromKeyEvent(e);
      if (got === null) return;
      e.preventDefault();
      e.stopPropagation();
      stopRecording();
      if (got === 'cancel') { message.textContent = ''; return; }
      const res = await set(setting, got);
      if (res.ok) { key.textContent = S.value[setting] || got; message.className = 'desc'; message.textContent = ''; }
      else { message.className = 'error-text'; message.textContent = res.reason || res.error || ''; }
    };
    document.addEventListener('keydown', recorder, true);
  }
  return [
    h('div', { class: 'row' },
      h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx(label) }), h('span', { class: 'desc', text: tx(hint) })),
      h('span', { class: 'kbd-row' }, key, change, off)),
    h('div', { class: 'row-error' }, message),
  ];
}

async function voiceSection({ S, tx, set, ask, render: rerender }) {
  const r = await ask('mind-voice');
  const v = (r.ok && r.voice) || null;
  const ear = (v && v.phase) || (r.ok && r.ear) || 'off';
  const redraw = () => rerender(true);
  // While her hearing file downloads, the page follows it.
  if (v && v.modelState === 'downloading') startPoll('voice', redraw, 2000); else stopPoll('voice');

  const wake = switchRow(tx('voiceWake'), tx('voiceWakeHint'), !!S.value.voiceWake, async (on) => {
    const res = await set('voiceWake', on);
    if (!res.ok) wake.set(!on);
    setTimeout(redraw, 600);
  }, 'voiceWake');
  wake.id = 'voice-wake';

  const follow = switchRow(tx('voiceFollow'), tx('voiceFollowHint'), !!S.value.voiceFollow, async (on) => {
    const res = await set('voiceFollow', on);
    redraw();
    return res;
  }, 'voiceFollow');
  follow.id = 'voice-follow';
  const earRow = h('div', { class: 'row', id: 'voice-ear' },
    h('span', { class: 'label', text: tx('voiceEarNow') }),
    h('span', { class: 'desc', id: 'voice-ear-state', text: tx(`voiceEar_${String(ear).replace('-', '_')}`) }));

  const model = !v ? tx('voiceModelMissing')
    : v.modelReady ? tx('voiceModelReady')
      : v.modelState === 'downloading' ? tx('voiceModelGetting', { done: size(v.modelDone), total: size(v.modelBytes) })
        : v.modelState === 'failed' || v.modelState === 'mismatch' ? tx('voiceModelFailed') : tx('voiceModelMissing');
  const modelRow = h('div', { class: 'row', id: 'voice-model' },
    h('span', { class: 'label', text: tx('voiceModel') }), h('span', { class: 'desc', id: 'voice-model-state', text: model }));

  const keys = [keyRows('voice-key', 'voiceHotkey', 'voiceKeyLabel', 'voiceKeyHint', { S, tx, set }), keyRows('dictate-key', 'dictateHotkey', 'dictateKeyLabel', 'dictateKeyHint', { S, tx, set })];

  const mics = (v && Array.isArray(v.mics) ? v.mics : []).filter((m) => typeof m === 'string' && m.length > 0);
  const chosen = S.value.voiceMic || '';
  const options = [['', tx('voiceMicDefault')], ...mics.map((m) => [m, m])];
  if (chosen && !mics.includes(chosen)) options.push([chosen, chosen]);
  const mic = select('voice-mic', options, chosen, async (val) => { await set('voiceMic', val); });
  mic.setAttribute('aria-label', tx('voiceMic'));
  const micRow = h('div', { class: 'row' }, h('span', { class: 'label', text: tx('voiceMic') }), mic);

  // The kept recordings: how much they take, and «امسح التسجيلات» (asked once more; the learning stays).
  const count = v ? Number(v.recordings) || 0 : 0;
  const kept = count > 0 ? tx('voiceKeptSize', { count: num(count), size: size(v.recordingBytes) }) : tx('voiceKeptNone');
  const status = h('p', { class: `desc ${vs.statusKind}`, id: 'voice-status', role: 'status', 'aria-live': 'polite', text: vs.status });
  const actions = vs.sure
    ? h('span', { class: 'kbd-row', id: 'voice-clear-sure' },
      h('span', { class: 'desc', text: tx('voiceClearSure') }),
      dng(tx('voiceClearYes'), async () => {
        const res = await ask('mind-voice-clear');
        vs.sure = false;
        vs.status = res.ok ? tx('voiceCleared') : '';
        vs.statusKind = '';
        setTimeout(redraw, 500);
        redraw();
      }, { id: 'voice-clear-yes' }),
      ghost(tx('voiceClearNo'), () => { vs.sure = false; redraw(); }, { id: 'voice-clear-no' }))
    : ghost(tx('voiceClear'), () => { vs.sure = true; vs.status = ''; redraw(); }, { id: 'voice-clear', disabled: count === 0 ? true : undefined });
  const keptRow = h('div', { class: 'row', id: 'voice-kept' },
    h('span', { class: 'label-col' },
      h('span', { class: 'label', text: tx('voiceKept') }),
      h('span', { class: 'desc', id: 'voice-kept-size', text: kept })),
    actions);
  const learned = v && v.lexiconWords > 0 ? note(tx('voiceLearned', { count: num(v.lexiconWords) })) : null;

  return [
    section(tx('voiceGroup'), 'voice-title'),
    h('p', { class: 'note', id: 'voice-sub', text: tx(S.value.voiceWake && S.value.voiceFollow ? 'voiceSubFollow' : 'voiceSub') }),
    group(...[wake, follow, earRow, modelRow, ...keys.flat(), micRow].filter(Boolean)),
    group(...[keptRow, status, note(tx('voiceKeptHint')), learned, v && !v.groqKey ? note(tx('voiceNoKey')) : null].filter(Boolean)),
  ];
}

export async function render(ctx) {
  const { S, tx, set } = ctx;
  const rows = (S.caps.reciters || []).map((r) => {
    const b = radioRow(getLang() === 'ar' ? r.name : (LATIN[r.id] ?? r.name), S.value.quranReciter === r.id, async () => {
      const res = await set('quranReciter', r.id);
      if (res.ok) for (const x of group_.querySelectorAll('[role=radio]')) x.setAttribute('aria-checked', x.dataset.value === r.id ? 'true' : 'false');
    }, r.id);
    b.id = `reciter-${r.id.replace('.', '-')}`;
    b.tabIndex = S.value.quranReciter === r.id ? 0 : -1;
    return b;
  });
  if (!rows.some((b) => b.tabIndex === 0) && rows[0]) rows[0].tabIndex = 0;
  const group_ = h('section', { class: 'group', role: 'radiogroup', 'aria-labelledby': 'reciter-title' }, ...rows, note(tx('listenNote')));
  // Arrow keys move between the reciters (a radio group).
  group_.addEventListener('keydown', (e) => {
    const list = [...group_.querySelectorAll('[role=radio]')];
    const i = list.indexOf(document.activeElement);
    if (i < 0) return;
    const step = e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
    if (!step) return;
    e.preventDefault();
    const next = list[(i + step + list.length) % list.length];
    list.forEach((x) => { x.tabIndex = x === next ? 0 : -1; });
    next.focus();
    next.click();
  });
  return [title(tx('pageListen')), sub(tx('listenSub')), ...(await voiceSection(ctx)), section(tx('reciterGroup'), 'reciter-title'), group_].filter(Boolean);
}
