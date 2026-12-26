// 0.23 Mark I-a «صوتي وسمعي» on «الاستماع»: the wake word, the listening shortcut, the microphone, the kept recordings.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { strings, setLang } from '../../src/Sahar.Settings/web/js/i18n.js';
import '../../src/Sahar.Settings/web/js/strings/voice.js';

const keys = (lang) => Object.keys(strings[lang]).filter((k) => k.startsWith('voice')).sort();

test('voice: every word in both languages, none empty; her ear\'s phases all named', () => {
  assert.deepEqual(keys('ar'), keys('en'));
  for (const l of ['ar', 'en']) for (const k of keys(l)) assert.ok(typeof strings[l][k] === 'string' && strings[l][k].length > 0, `${l}.${k}`);
  for (const p of ['off', 'missing', 'waiting', 'listening', 'understanding', 'mic_error', 'muted']) assert.ok(strings.ar[`voiceEar_${p}`], p);
  assert.equal(strings.ar.voiceClear, 'امسح التسجيلات');
  assert.equal(strings.ar.voiceEar_listening, 'عم اسمع');
  assert.match(strings.ar.voiceClearSure, /بيروح الصوت بس/);   // the learning stays
  // 0.27: the truth — his words go to Groq to become text (with its key), the kept recording never leaves.
  assert.doesNotMatch(strings.ar.voiceKeptHint, /ما بيطلع أونلاين أبداً/);
  assert.match(strings.ar.voiceKeptHint, /Groq/);
  assert.match(strings.ar.voiceKeptHint, /التسجيل نفسه بيضل مشفّر عجهازك/);
  assert.match(strings.en.voiceKeptHint, /Groq/);
  assert.doesNotMatch(strings.en.voiceKeptHint, /never goes online/);
  // 0.29: with talking on, words without her name go too, for six seconds: both the switch and the promise say so.
  assert.match(strings.ar.voiceFollowHint, /6 ثواني/);
  assert.match(strings.ar.voiceFollowHint, /Groq/);
  assert.match(strings.ar.voiceSubFollow, /6 ثواني/);
  assert.doesNotMatch(strings.ar.voiceSubFollow, /ولا كلمة/);
});

test('voice: the section uses textContent only and its bridge requests and settings keys', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/listen.js', import.meta.url), 'utf8');
  assert.doesNotMatch(src, /innerHTML|insertAdjacentHTML|outerHTML/);
  for (const t of ["'mind-voice'", "'mind-voice-clear'", "'voiceWake'", "'voiceHotkey'", "'dictateHotkey'", "'voiceMic'", "'voiceFollow'"]) assert.ok(src.includes(t), t);
  assert.match(src, /stopPoll\('voice'\)/);   // the page's poller ends when he leaves
});

test('voice: sizes read in his words', async () => {
  const { size } = await import('../../src/Sahar.Settings/web/js/pages/listen.js');
  setLang('en');
  assert.equal(size(1_500_000), '1.5 MB');
  assert.equal(size(2_000_000_000), '2.0 GB');
  assert.equal(size(10), '1 KB');
  setLang('ar');
  assert.match(size(1_500_000), /ميغا$/);
});
