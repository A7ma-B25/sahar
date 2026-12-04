// 0.32.1 F1: the web answer card — items with their source number, sources by host, two buttons; plain text, no links.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { text, find, findAll, has } from '../../src/Sahar.Settings/web/surfaces/h.js';
import { chatView } from '../../src/Sahar.Settings/web/surfaces/chatviews.js';

const labels = { all: 'كل الحكي', new: 'حكي جديد', close: 'سكّر', typing: 'عم تكتب…', send: 'ابعت', composer: 'احكي مع سحورة', placeholder: 'احكي معي…', newBelow: 'جديد', back: 'رجوع', dialog: 'الحكي مع سحورة' };
const thread = (msgs) => ({ view: 'thread', name: 'سحورة', status: '', labels, max: 500, days: [{ label: 'اليوم', groups: [{ who: 'her', time: '10:40', msgs }] }] });
const findMsg = (over = {}) => ({
  id: 'm2', kind: 'find', text: 'جواب من النت',
  find: {
    msg: 'm2', head: 'جواب من النت',
    labels: { label: 'جواب من النت', sources: 'من وين', open: 'افتح المصدر', deeper: 'ادخلي أعمق' },
    items: [{ n: '1', text: 'الكيلو بـ 50 دولار [x](https://evil.example) **هلق**', quote: '<script>alert(1)</script> the kilo is 50' },
      { n: '2', text: 'بيفتح الساعة 9.', quote: 'open from 9' }],
    sources: [{ ref: '0', n: '1', title: 'Prices <b>', host: 'a.example', date: '2026-11-30' }, { ref: '1', n: '2', title: 'Hours', host: 'b.example', date: 'بلا تاريخ' }],
    ...over,
  },
});

test('find card: items with their source numbers, sources with host and date, plain text', () => {
  const t = chatView(thread([findMsg()]), {}, () => {});
  const card = find(t, (n) => has(n, 'find'));
  assert.ok(card);
  const s = text(card);
  for (const w of ['جواب من النت', 'من وين', 'a.example', 'b.example', '2026-11-30', 'بلا تاريخ', 'Prices <b>', '<script>alert(1)</script> the kilo is 50', 'بيفتح الساعة 9.'])
    assert.ok(s.includes(w), w);
  assert.match(s, /\[x\]\(https:\/\/evil\.example\) \*\*هلق\*\*/);   // never markdown
  assert.equal(find(card, (n) => n.tag === 'a' || n.tag === 'strong' || n.tag === 'script'), null);
  assert.equal(find(card, (n) => 'href' in n.attrs), null);           // no href from data, anywhere
  assert.deepEqual(findAll(card, (n) => has(n, 'fnum')).map(text), ['1', '2', '1', '2']);
});

test('find card: «افتح المصدر» names the source by index, «ادخلي أعمق» the card', () => {
  const events = [];
  const t = chatView(thread([findMsg()]), {}, (k, v) => events.push([k, v]));
  find(t, (n) => n.attrs['data-id'] === 'open-m2-1').attrs.on.click();
  find(t, (n) => n.attrs['data-id'] === 'deeper-m2').attrs.on.click();
  assert.deepEqual(events, [['find', 'm2:open:1'], ['find', 'm2:deeper:-']]);
});

test('find card: partial shows its head', () => {
  const t = chatView(thread([findMsg({ head: 'مو كامل: الوقت خلص', partial: true })]), {}, () => {});
  assert.match(text(find(t, (n) => has(n, 'find'))), /مو كامل: الوقت خلص/);
});
