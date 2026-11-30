// 0.22 «قلبها» (spec 2026-11-30 heart §8): the page's words, place and limits.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { strings } from '../../src/Sahar.Settings/web/js/i18n.js';
import '../../src/Sahar.Settings/web/js/strings/heart.js';
import { pages } from '../../src/Sahar.Settings/web/js/pages/registry.js';
import { ICONS } from '../../src/Sahar.Settings/web/js/icons.js';

const keys = (lang) => Object.keys(strings[lang]).filter((k) => k.startsWith('heart')).sort();
const heartJson = JSON.parse(readFileSync(new URL('../../src/Sahar.Core/assets/heart.json', import.meta.url), 'utf8'));
const key = (w) => w.replace(/[.-]/g, '_');

test('heart: every word in both languages, none empty, the levels aligned', () => {
  assert.deepEqual(keys('ar'), keys('en'));
  for (const l of ['ar', 'en']) for (const k of keys(l)) {
    const v = strings[l][k];
    for (const s of [].concat(v)) assert.ok(typeof s === 'string' && s.length > 0, `${l}.${k}`);
  }
  assert.equal(strings.ar.heartSensLevels.length, 3);   // 0, 1 (default), 2
  assert.equal(strings.ar.heartTitle, 'قلبها');
  assert.equal(strings.ar.heartCalmBtn, 'روقي');
  assert.equal(strings.ar.pageHeart, 'قلبي');
  assert.equal(strings.en.pageHeart, 'My heart');
});

test('heart: a word for every feeling, need, family and every event of her appraisal table', () => {
  for (const f of ['joy', 'excitement', 'pride', 'gratitude', 'tenderness', 'curiosity', 'relief', 'calm', 'surprise', 'missing', 'worry', 'sadness',
    'disappointment', 'frustration', 'anger', 'tension', 'shyness', 'boredom', 'sleepy', 'jealousy', 'love']) assert.ok(strings.ar[`heartF_${f}`], f);
  for (const n of ['curiosity', 'closeness', 'rest', 'achievement']) assert.ok(strings.ar[`heartN_${n}`], n);
  for (const f of ['warm', 'curious', 'quiet', 'worry', 'hurt', 'heat']) { assert.ok(strings.ar[`heartFam_${f}`], f); assert.ok(strings.ar[`heartFamHint_${f}`], f); }
  for (const ev of [...Object.keys(heartJson.events), 'calm']) assert.ok(strings.ar[`heartE_${key(ev)}`], ev);
});

test('heart: the page sits right after «شخصيتي», with an icon that exists', () => {
  const i = pages.findIndex((p) => p.id === 'heart');
  assert.equal(pages[i - 1].id, 'persona');
  assert.equal(pages[i].group, 2);
  assert.ok(pages[i].available);
  assert.ok(ICONS[pages[i].icon]);
});

test('heart: text only through textContent, and the bridge requests it uses', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/heart.js', import.meta.url), 'utf8');
  assert.doesNotMatch(src, /innerHTML|insertAdjacentHTML|outerHTML/);
  assert.match(src, /\]\.filter\(Boolean\);/);   // CI 46376829144: a null part was appended as the text «null»
  for (const t of ['mind-heart', 'mind-heart-calm', 'mind-heart-sensitivity']) assert.match(src, new RegExp(`'${t}'`));
  const css = readFileSync(new URL('../../src/Sahar.Settings/web/css/heart.css', import.meta.url), 'utf8');
  assert.doesNotMatch(css, /#[0-9a-fA-F]{3,8}\b/);   // Porcelain tokens only: light and dark follow by themselves
  assert.match(readFileSync(new URL('../../src/Sahar.Settings/web/index.html', import.meta.url), 'utf8'), /css\/heart\.css/);
});
