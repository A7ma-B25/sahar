// 0.32.1 F2: «دوّري» in the settings — the note on where the words go, and «بحثها بالنت» in what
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
  assert.equal(strings.ar.onLocalOut, 'بيضل يطلع عالنت: بحث إنت طلبتو (كلمات البحث، وبفكّر بالجواب من جهازك. وإذا البحث كبير وجهازك ما بيقدر عليه، بسألك كل مرة قبل ما ابعت سؤالك لباحث أونلاين)، واسم مدينتك لما تكتبو، والقرآن إذا شغّلتو، وفحص التحديث (بيسأل إذا في نسخة جديدة، وما بيبعت شي عنك). والمواقع يلي بفتحها للبحث بتشوف عنوان جهازك.');
  assert.equal(strings.en.onLocalOut, "Still goes online: a search you asked for (its words; I think about the answer on your PC. If it is a big research your PC cannot do, I ask you each time before I send your question to an online researcher), your city's name when you type it, the Quran when you play it, and the update check (it asks if there is a new version and sends nothing about you). The sites I open for a search see your PC's address.");
  assert.equal(strings.ar.onFindNote, 'لما تقلّها «دوّري»: كلمات البحث بتروح لموقع البحث، وكلام الصفحات العامة بيروح لعقل المحادثة يلي اخترتو. صفحات كرومك بتضل للعقل المحلي بس.');
  assert.equal(strings.en.onFindNote, 'When you say "دوّري": the search words go to the search site, and public page text goes to the chat brain you chose. Your Chrome pages stay with the local brain only.');
  assert.equal(strings.ar.netPartFind, 'بحثها بالنت');
  assert.equal(strings.en.netPartFind, 'Her web search');
  for (const k of ['onLocalOut', 'onFindNote', 'netPartFind']) assert.doesNotMatch(strings.ar[k] + strings.en[k], /60|باليوم|a day/, k);
});

test('find strings: every key has its twin', () => {
  const keys = (l) => Object.keys(strings[l]).filter((k) => k.startsWith('on') || k.startsWith('netPart')).sort();
  assert.deepEqual(keys('ar'), keys('en'));
});

test('net use: her web search is named only when her brain is on', () => {
  const on = { mindEnabled: true };
  assert.deepEqual(onlineParts(on), ['find']);
  assert.deepEqual(onlineParts({ ...on, mindLocalOnly: true }), ['asked']);
  assert.match(netLine(on, tx, 'privacySubLocal', 'privacySubNet'), /بحثها بالنت/);
  assert.equal(netLine({ ...on, mindLocalOnly: true }, tx, 'brainOnLocal', 'brainOnNet'), 'عم فكّر من جوّا جهازك. بطلع عالنت بس لما يلزم: البحث يلي بتطلبو مني');
  // her brain off: a find is refused (FindGateRules.Start → no-brain), so nothing of it goes online (UI settings stage, bug 21)
  assert.deepEqual(onlineParts({}), []);
  assert.deepEqual(onlineParts({ mindEnabled: false, mindLocalOnly: true }), []);
  assert.equal(netLine({ mindEnabled: false }, tx, 'privacySubLocal', 'privacySubNet'), 'كل شي بيضل على جهازك.');
});

test('online page: the note shows only when «محلي فقط» is off', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/online.js', import.meta.url), 'utf8');
  assert.match(src, /v\.mindLocalOnly \? null : note\(tx\('onFindNote'\)\)/);
});
