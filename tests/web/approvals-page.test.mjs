// «الصندوق»: the state words, the refusal lines, the clocks, and the page's strings (pure functions, no DOM).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { strings, t, setLang } from '../../src/Sahar.Settings/web/js/i18n.js';
import { splitQuestions, answerNote, takeNote, stateWord, whyWord, leftText, agoText, whenText } from '../../src/Sahar.Settings/web/js/pages/approvals.js';

const now = new Date(2026, 11, 10, 12, 0);
const at = (h, m, dayOffset = 0) => new Date(2026, 11, 10 + dayOffset, h, m).toISOString();

test('approvals: a history entry in her words', () => {
  setLang('ar');
  const w = (state, reason) => stateWord(t, { state, reason });
  assert.equal(w('approved'), 'انوافق');
  assert.equal(w('done'), 'انوافق');
  assert.equal(w('failed', 'failed'), 'انوافق، بس ما زبطت');
  assert.equal(w('failed', 'stale'), 'ما عاد إلو معنى');
  assert.equal(w('refused', 'no'), 'انرفض');
  assert.equal(w('refused'), 'انرفض');
  assert.equal(w('refused', 'guard'), 'ما عاد مسموح');
  assert.equal(w('refused', 'changed'), 'تغيّر، فما عملتو');
  assert.equal(w('expired'), 'خلص وقتو');
  assert.equal(w('dropped'), 'انلغى');
});

test('approvals: a question answer in her words, and the list split', () => {
  setLang('ar');
  assert.equal(stateWord(t, { state: 'done', reason: 'yes', kind: 'question' }), 'قلت إي');
  assert.equal(stateWord(t, { state: 'refused', reason: 'no', kind: 'question' }), 'قلت لأ');
  assert.equal(stateWord(t, { state: 'expired', kind: 'question' }), 'خلص وقتو');
  const items = [{ id: 'a', kind: 'question' }, { id: 'b' }, { id: 'c', kind: 'question' }];
  const [qs, asks] = splitQuestions(items);
  assert.deepEqual(qs.map((x) => x.id), ['a', 'c']);
  assert.deepEqual(asks.map((x) => x.id), ['b']);
  assert.equal(t('apQuestions', { n: 2 }), 'أسئلة الموظفين (2)');
  assert.equal(t('apNoQuestions'), 'ما في أسئلة هلق');
});

test('approvals: every refusal code has her line', () => {
  setLang('ar');
  assert.equal(whyWord(t, 'answered'), 'انجاوب من قبل');
  assert.equal(whyWord(t, 'front'), 'افتح الصفحة وكبّس من هون');
  assert.equal(whyWord(t, 'caller'), 'افتح الصفحة وكبّس من هون');
  assert.equal(whyWord(t, 'link'), 'Claude شغّال هلق، جرّب بعد شوي');
  assert.equal(whyWord(t, 'token'), 'القائمة تغيّرت، جرّب كمان مرة');
  assert.equal(whyWord(t, 'engine-off'), t('todayOff'));
  assert.equal(whyWord(t, 'stale'), 'ما عاد إلو معنى');
  assert.ok(whyWord(t, 'bad-request') && whyWord(t, 'timeout'));
});

test('approvals: the clocks', () => {
  setLang('ar');
  assert.equal(leftText(t, new Date(2026, 11, 11, 10, 0).toISOString(), now), 'بيخلص بعد 22 ساعة');
  assert.equal(leftText(t, at(12, 20), now), 'بيخلص بعد 20 دقيقة');
  assert.equal(leftText(t, at(11, 0), now), 'خلص وقتو');
  assert.equal(agoText(t, at(10, 0), now), 'من ساعتين');
  assert.equal(agoText(t, at(11, 50), now), 'من 10 دقايق');
  assert.equal(agoText(t, at(11, 59), now), 'من دقيقة');
  assert.equal(agoText(t, at(11, 59, 0).replace(/:\d\d\./, ':30.'), now), 'من شوي');
  assert.equal(whenText(t, at(15, 5, -1), now), 'امبارح 15:05');
  assert.equal(whenText(t, at(9, 10), now), '9:10');
  setLang('en');
  assert.equal(leftText(t, at(12, 20), now), 'expires in 20 minutes');
  setLang('ar');
});

test('approvals: every page word has its English mirror', () => {
  const mine = Object.keys(strings.ar).filter((k) => /^(ap[A-Z]|pageApprovals)/.test(k));
  assert.ok(mine.length > 30);
  for (const k of mine) {
    assert.ok(k in strings.en, k);
    if (Array.isArray(strings.ar[k])) assert.equal(strings.ar[k].length, strings.en[k].length, k);
  }
});

test('approvals: a refusal line lives until the next draw reads it, once', () => {
  setLang('ar');
  answerNote(t, { ok: false, error: 'answered' });
  assert.equal(takeNote(), 'انجاوب من قبل');
  assert.equal(takeNote(), '');
  answerNote(t, { ok: false, error: 'token' });
  answerNote(t, { ok: true });
  assert.equal(takeNote(), '');
});
