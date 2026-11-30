// 0.25 bug 21: «عقلي» and «الخصوصية» tell the truth for his settings — «بلا نت» / «كل شي بيضل على جهازك» only when
// nothing of hers goes online; else they name what does (the online brain, Groq's voice and hearing, online vision).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

globalThis.document ??= { createElement: () => ({}), visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };
const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const { onlineParts, netLine } = await import('../../src/Sahar.Settings/web/js/net-use.js');
await import('../../src/Sahar.Settings/web/js/strings/mind-runtime.js');
const tx = (k, vars) => { let s = strings.ar[k] ?? k; for (const [a, b] of Object.entries(vars || {})) s = s.replace(`{${a}}`, b); return s; };

test('bug 21: nothing online — the old honest lines', () => {
  assert.deepEqual(onlineParts({}), []);
  assert.deepEqual(onlineParts({ mindLocalOnly: true, mindOnlineKeys: ['groq', 'openrouter'], mindOnlineConsent: true, eyesOnlineModel: 'x' }), []);
  assert.equal(netLine({}, tx, 'brainOnLocal', 'brainOnNet'), 'عم فكّر من جوّا جهازك، بلا نت');
  assert.equal(netLine({ mindLocalOnly: true, mindOnlineKeys: ['groq'] }, tx, 'privacySubLocal', 'privacySubNet'), 'كل شي بيضل على جهازك.');
});

test('bug 21: an online brain, Groq, online vision — named, never «بلا نت»', () => {
  const v = { mindOnlineKeys: ['groq', 'openrouter'], mindOnlineConsent: true, mindChatBrain: 'online', eyesOnlineModel: 'google/gemini' };
  assert.deepEqual(onlineParts(v), ['brain', 'groq', 'vision']);
  const brain = netLine(v, tx, 'brainOnLocal', 'brainOnNet');
  assert.doesNotMatch(brain, /بلا نت/);
  for (const w of ['العقل أونلاين', 'الصوت والسمع من Groq', 'الرؤية أونلاين']) assert.ok(brain.includes(w), w);
  const privacy = netLine(v, tx, 'privacySubLocal', 'privacySubNet');
  assert.match(privacy, /إلا يلي بطلبه أونلاين لما يلزم/);
  // Only Groq: her voice and hearing; no consent: no online brain; chats kept local: no online brain.
  assert.deepEqual(onlineParts({ mindOnlineKeys: ['groq'] }), ['groq']);
  assert.deepEqual(onlineParts({ mindOnlineKeys: ['openrouter'], mindOnlineConsent: true, mindChatBrain: 'local' }), []);
  assert.deepEqual(onlineParts({ mindOnlineKeys: ['openrouter'], mindOnlineConsent: true }), ['brain']);
});

test('bug 21: both pages use it; the old absolute lines are gone; English too', () => {
  for (const f of ['brain.js', 'privacy.js']) {
    const src = readFileSync(new URL(`../../src/Sahar.Settings/web/js/pages/${f}`, import.meta.url), 'utf8');
    assert.match(src, /netLine\(/, f);
  }
  assert.equal(strings.ar.brainOn, undefined);
  assert.equal(strings.ar.privacySub, undefined);
  assert.doesNotMatch(strings.ar.brainSub, /كل شي من جوّا جهازك/);
  for (const k of ['netPartBrain', 'netPartGroq', 'netPartVision', 'brainOnLocal', 'brainOnNet', 'privacySubLocal', 'privacySubNet']) assert.ok(strings.en[k], k);
});

test('bug 23: every page keeps the scrollbar gutter, so every card is the same width', () => {
  const css = readFileSync(new URL('../../src/Sahar.Settings/web/css/app.css', import.meta.url), 'utf8');
  assert.match(css, /\.main \{[^}]*scrollbar-gutter: stable/);
});
