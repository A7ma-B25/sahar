// 0.24 Mark I-b «عيوني» on «عقلي»: on/off, how often, the vision file, pause, his blocklist, the online model, and the
// line saying what never leaves his PC.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { strings } from '../../src/Sahar.Settings/web/js/i18n.js';
import '../../src/Sahar.Settings/web/js/strings/eyes.js';

const keys = (lang) => Object.keys(strings[lang]).filter((k) => k.startsWith('eyes')).sort();

test('eyes: every word in both languages, none empty; the never-leaves line says it', () => {
  assert.deepEqual(keys('ar'), keys('en'));
  for (const l of ['ar', 'en']) for (const k of keys(l)) {
    const v = strings[l][k];
    assert.ok((typeof v === 'string' && v.length > 0) || (Array.isArray(v) && v.length === 2), `${l}.${k}`);
  }
  assert.equal(strings.ar.eyesGroup, 'عيوني');
  assert.match(strings.ar.eyesNever, /ما بتنحفظ أبداً/);
  assert.match(strings.ar.eyesNever, /ما بتطلع من جهازك/);
  for (const w of ['البنوك', 'كلمات السر', 'حقل كلمة سر', 'التصفّح الخاص', 'شاشة القفل']) assert.ok(strings.ar.eyesNever.includes(w), w);
  assert.match(strings.ar.eyesOnHint, /الشباك يلي قدّامك بس/);
  assert.match(strings.ar.eyesOnlineHint, /أول مرة كل يوم بسألك/);
});

test('eyes: the section uses textContent only, its bridge requests and settings keys', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/brain.js', import.meta.url), 'utf8');
  assert.doesNotMatch(src, /innerHTML|insertAdjacentHTML|outerHTML/);
  for (const t of ["'mind-eyes'", "'mind-eyes-pause'", "'eyesOn'", "'eyesEveryMinutes'", "'eyesBlockedApps'", "'eyesOnlineModel'"]) assert.ok(src.includes(t), t);
  assert.match(src, /stopPoll\('eyes'\)/);   // the download poller ends when he leaves
});

test('eyes: with a brain that has no eyes, the page says what stops and what still works', () => {
  assert.match(strings.ar.eyesSitsIn, /ما بطلّع لحالي/);
  assert.match(strings.ar.eyesSitsIn, /شو عالشاشة؟/);
  assert.match(strings.ar.eyesSitsIn, /بيرجع عقلي لحالو/);
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/brain.js', import.meta.url), 'utf8');
  assert.match(src, /!e\.fits \? note\(tx\(e\.sitsIn \? 'eyesSitsIn' : 'eyesNoFit'\)\)/);
});

test('eyes: a blocked program is a name, never a path', async () => {
  const { appName } = await import('../../src/Sahar.Settings/web/js/pages/brain.js');
  assert.equal(appName(' WhatsApp.exe '), 'whatsapp');
  assert.equal(appName('telegram'), 'telegram');
  assert.equal(appName('C:\\Apps\\x.exe'), null);
  assert.equal(appName('a/b'), null);
  assert.equal(appName('   '), null);
});
