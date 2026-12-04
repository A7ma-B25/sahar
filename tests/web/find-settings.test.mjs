// 0.32.1 F2: «دوّري» in the settings — the web switch's hint, the note on where the words go, and «بحثها بالنت» in what
// goes online. No daily count anywhere (spec §12).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

globalThis.document ??= { createElement: () => ({}), visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };
const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
await import('../../src/Sahar.Settings/web/js/strings/mind-online.js');
const { onlineParts, netLine } = await import('../../src/Sahar.Settings/web/js/net-use.js');
const tx = (k, vars) => { let s = strings.ar[k] ?? k; for (const [a, b] of Object.entries(vars || {})) s = s.replace(`{${a}}`, b); return s; };

test('find strings: exact Arabic and English twins, no count', () => {
  assert.equal(strings.ar.onWebLocalHint, 'المواقع يلي بفتحها بتشوف عنوان جهازك. محادثاتك وملفاتك بتضل عندك. البحث بيصير بشباك صغير قدّامك.');
  assert.equal(strings.en.onWebLocalHint, "The sites I open see your PC's address. Your chats and files stay with you. The search happens in a small window in front of you.");
  assert.equal(strings.ar.onFindNote, 'لما تقلّها «دوّري»: كلمات البحث بتروح لموقع البحث، وكلام الصفحات العامة بيروح لعقل المحادثة يلي اخترتو. صفحات كرومك بتضل للعقل المحلي بس.');
  assert.equal(strings.en.onFindNote, 'When you say "دوّري": the search words go to the search site, and public page text goes to the chat brain you chose. Your Chrome pages stay with the local brain only.');
  assert.equal(strings.ar.netPartFind, 'بحثها بالنت');
  assert.equal(strings.en.netPartFind, 'Her web search');
  for (const k of ['onWebLocalHint', 'onFindNote', 'netPartFind']) assert.doesNotMatch(strings.ar[k] + strings.en[k], /60|باليوم|a day/, k);
});

test('find strings: every key has its twin', () => {
  const keys = (l) => Object.keys(strings[l]).filter((k) => k.startsWith('on') || k.startsWith('netPart')).sort();
  assert.deepEqual(keys('ar'), keys('en'));
});

test('net use: her web search is named only when the web is allowed', () => {
  assert.deepEqual(onlineParts({}), ['find']);
  assert.deepEqual(onlineParts({ mindLocalOnly: true }), []);
  assert.deepEqual(onlineParts({ mindLocalOnly: true, mindWebUnderLocalOnly: true }), ['web', 'find']);
  assert.match(netLine({}, tx, 'privacySubLocal', 'privacySubNet'), /بحثها بالنت/);
  assert.equal(netLine({ mindLocalOnly: true }, tx, 'brainOnLocal', 'brainOnNet'), 'عم فكّر من جوّا جهازك، بلا نت');
});

test('online page: the note shows only when «محلي فقط» is off', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/online.js', import.meta.url), 'utf8');
  assert.match(src, /v\.mindLocalOnly \? null : note\(tx\('onFindNote'\)\)/);
});
