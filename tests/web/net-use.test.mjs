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
  assert.deepEqual(onlineParts({}), []);   // 0.32.1: «دوّري» goes out only with her brain on (FindGateRules.Start)
  assert.deepEqual(onlineParts({ mindEnabled: true }), ['find']);   // … and the web not off
  assert.deepEqual(onlineParts({ mindLocalOnly: true, mindOnlineKeys: ['groq', 'openrouter'], mindOnlineConsent: true, eyesOnlineModel: 'x' }), []);
  assert.equal(netLine({ mindLocalOnly: true }, tx, 'brainOnLocal', 'brainOnNet'), 'عم فكّر من جوّا جهازك، بلا نت');
  assert.equal(netLine({ mindLocalOnly: true, mindOnlineKeys: ['groq'] }, tx, 'privacySubLocal', 'privacySubNet'), 'كل شي بيضل على جهازك.');
});

test('0.32: «محلي فقط» with web pages allowed names the pages, and only them', () => {
  const v = { mindEnabled: true, mindLocalOnly: true, mindWebUnderLocalOnly: true, mindOnlineKeys: ['groq'], mindOnlineConsent: true };
  assert.deepEqual(onlineParts(v, { pages: ['jobs'] }), ['web', 'find']);
  assert.equal(netLine(v, tx, 'privacySubLocal', 'privacySubNet'), 'كل شي بيضل على جهازك، إلا يلي بطلبه أونلاين لما يلزم: صفحات الويب يلي بفتحها، بحثها بالنت.');
  assert.doesNotMatch(netLine(v, tx, 'brainOnLocal', 'brainOnNet'), /بلا نت/);
  assert.deepEqual(onlineParts({ mindEnabled: true, mindWebUnderLocalOnly: true }), ['find']);   // without «محلي فقط» it means nothing
  assert.ok(strings.en.netPartWeb);
});

test('bug 21: an online brain, Groq, online vision — named, never «بلا نت»', () => {
  const v = { mindEnabled: true, mindOnlineKeys: ['groq', 'openrouter'], mindOnlineConsent: true, mindChatBrain: 'online', eyesOnlineModel: 'google/gemini' };
  assert.deepEqual(onlineParts(v), ['brain', 'groq', 'vision', 'find']);
  const brain = netLine(v, tx, 'brainOnLocal', 'brainOnNet');
  assert.doesNotMatch(brain, /بلا نت/);
  for (const w of ['العقل أونلاين', 'الصوت والسمع من Groq', 'الرؤية أونلاين']) assert.ok(brain.includes(w), w);
  const privacy = netLine(v, tx, 'privacySubLocal', 'privacySubNet');
  assert.match(privacy, /إلا يلي بطلبه أونلاين لما يلزم/);
  // Only Groq: her voice and hearing; no consent: no online brain; chats kept local: no online brain.
  assert.deepEqual(onlineParts({ mindEnabled: true, mindOnlineKeys: ['groq'] }), ['groq', 'find']);
  assert.deepEqual(onlineParts({ mindEnabled: true, mindOnlineKeys: ['openrouter'], mindOnlineConsent: true, mindChatBrain: 'local' }), ['find']);
  assert.deepEqual(onlineParts({ mindEnabled: true, mindOnlineKeys: ['openrouter'], mindOnlineConsent: true }), ['brain', 'find']);
});

test('2هـ-1: «شغلي» is always listed — research is named by caps.hermes, not by the page being listed', () => {
  const v = { mindEnabled: true, hermesEnabled: true };
  assert.deepEqual(onlineParts(v, { pages: ['online', 'jobs'], hermes: false }), ['find']);
  assert.deepEqual(onlineParts(v, { pages: ['online', 'jobs'], hermes: true }), ['research', 'find']);
});

test('0.27: research by Hermes is named once Hermes is set up, on and not local-only', () => {
  const caps = { pages: ['jobs'] };
  assert.deepEqual(onlineParts({ mindEnabled: true, hermesEnabled: true }, caps), ['research', 'find']);
  assert.deepEqual(onlineParts({ mindEnabled: true }, caps), ['research', 'find']);   // on by default
  assert.deepEqual(onlineParts({ mindEnabled: true, hermesEnabled: false }, caps), ['find']);
  assert.deepEqual(onlineParts({ mindEnabled: true, hermesEnabled: true }, { pages: [] }), ['find']);
  assert.deepEqual(onlineParts({ mindEnabled: true, hermesEnabled: true }), ['find']);
  assert.deepEqual(onlineParts({ hermesEnabled: true, mindLocalOnly: true }, caps), []);
  assert.match(netLine({}, tx, 'privacySubLocal', 'privacySubNet', caps), /البحث مع هيرمز/);
});

test('0.27: «عن سحر» never says everything runs here while something goes online', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/about.js', import.meta.url), 'utf8');
  assert.match(src, /netLine\(S\.value, tx, 'aboutSub', 'privacySubNet', S\.caps\)/);
  for (const f of ['brain.js', 'privacy.js']) assert.match(readFileSync(new URL(`../../src/Sahar.Settings/web/js/pages/${f}`, import.meta.url), 'utf8'), /netLine\([^;]*caps\)/, f);
});

test('0.27: every sidebar entry fits the window\'s own height (680 DIP, 641 inside)', async () => {
  const { pages } = await import('../../src/Sahar.Settings/web/js/pages/registry.js');
  const css = readFileSync(new URL('../../src/Sahar.Settings/web/css/app.css', import.meta.url), 'utf8');
  const tight = css.slice(css.indexOf('@media (max-height: 760px)'));
  const px = (re) => Number(tight.match(re)[1]);
  const item = px(/\.nav-item \{ block-size: (\d+)px/), gap = px(/\.nav-group \{ gap: (\d+)px/), group = px(/\.nav-group \{[^}]*margin-block-end: (\d+)px/);
  const pad = px(/\.nav \{ padding-block: (\d+)px/), brand = px(/\.brand \{ padding-block-end: (\d+)px/), about = px(/\.nav-about \{ block-size: (\d+)px/);
  const shown = pages.filter((p) => p.available && p.group < 5);
  const groups = [1, 2, 3, 4].map((g) => shown.filter((p) => p.group === g).length);
  const total = 2 * pad + 4 + 30 + brand + shown.length * item + groups.reduce((s, n) => s + (n - 1) * gap + group, 0) + about;
  assert.ok(total <= 641, `${total} px`);
  assert.ok(item >= 24 && about >= 24, 'a target is never under 24 px');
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
