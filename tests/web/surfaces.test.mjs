// 0.16 surfaces: the panel and chat views are pure trees; fold.js agrees with Sahar.Core.Text.ArabicFold.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fold, matches } from '../../src/Sahar.Settings/web/surfaces/fold.js';
import { text, find, findAll, has } from '../../src/Sahar.Settings/web/surfaces/h.js';
import { listView, inputView, askView, trayView, drawerView, visibleRows, askAccepts, ASK_GUARD_MS } from '../../src/Sahar.Settings/web/surfaces/views.js';
import { chatView, afterRender, mergePartial } from '../../src/Sahar.Settings/web/surfaces/chatviews.js';
import { PATHS } from '../../src/Sahar.Settings/web/surfaces/icons.js';

const SURAHS = ['الفاتحة', 'البقرة', 'آل عمران'];
const noop = () => {};

test('fold: the same fixtures as ArabicFoldTests', () => {
  assert.equal(fold('يٰسٓ'), 'يس');
  assert.equal(fold('الإسراء'), 'الاسراء');
  assert.equal(fold('آل عمران'), 'ال عمران');
  assert.equal(fold('فاطِمَة'), 'فاطمه');
  assert.equal(fold('الضحى'), 'الضحي');
  assert.equal(fold('المؤمنون'), 'المومنون');
  assert.equal(fold('  الكهف '), 'الكهف');
  assert.equal(fold('AbC'), 'abc');
  for (const [q, hit] of [['يس', true], ['يٰس', true], ['٣٦', true], ['36', true], ['3', false], ['يسن', false]]) assert.equal(matches(q, 'يس', 36), hit, q);
  assert.ok(matches('عمران', 'آل عمران', 3));
});

const surahModel = () => ({
  kind: 'list', title: 'شو بدك تسمع؟', sub: { text: 'بصوت مشاري العفاسي', action: 'reciter' }, search: { placeholder: 'دوّر على سورة أو رقمها' },
  enterHint: 'Enter لتشغّلها', listHeight: 302,
  rows: [{ id: 'resume', label: 'كمّل الكهف', meta: 'وقفت عند ١٢:٠٤', play: true, sel: true, pinned: true, strong: true },
    ...Array.from({ length: 114 }, (_, i) => ({ id: String(i + 1), label: i < 3 ? SURAHS[i] : (i === 35 ? 'يس' : 'سورة' + (i + 1)), num: i + 1, numText: String(i + 1) }))],
  none: { icon: 'book', title: 'ما لقيت سورة بهالاسم', hint: 'جرّب رقمها' },
  foot: { hint: 'Esc لسكّر' },
});

test('picker: the resume row is first, then the surahs; typing «يس» leaves one row with the Enter hint', () => {
  const m = surahModel();
  const t = listView(m, {}, noop);
  const rows = findAll(t, (n) => n.attrs.role === 'option');
  assert.equal(rows.length, 115);
  assert.equal(rows[0].attrs['data-id'], 'resume');
  const s = listView(m, { query: 'يس' }, noop);
  const hits = findAll(s, (n) => n.attrs.role === 'option');
  assert.equal(hits.length, 1);
  assert.equal(hits[0].attrs['data-id'], '36');
  assert.match(text(hits[0]), /Enter لتشغّلها/);
  assert.equal(visibleRows(m, '٣٦').length, 1);
  assert.equal(visibleRows(m, 'zz').length, 0);
});

test('picker: the list keeps its height while typing, and no result shows the hint', () => {
  const m = surahModel();
  const h1 = find(listView(m, {}, noop), (n) => n.attrs.role === 'listbox').attrs.style;
  const h2 = find(listView(m, { query: 'يس' }, noop), (n) => n.attrs.role === 'listbox').attrs.style;
  assert.equal(h1, h2);
  const none = listView(m, { query: 'الفرقانن' }, noop);
  assert.match(text(none), /ما لقيت سورة بهالاسم/);
  assert.match(find(none, (n) => has(n, 'empty')).attrs.style, /height:302px/);
});

test('clipboard: «امسح الكل» first asks «أكيد؟»; «لا» goes back', () => {
  const events = [];
  const m = { kind: 'list', title: 'آخر شي نسخته', rows: [{ id: '0', label: 'سلام', icon: 'copy', meta: 'هلق' }],
    foot: { action: { id: 'clear', label: 'امسح الكل', icon: 'trash', confirm: { q: 'أكيد؟', yes: 'إي، امسح', no: 'لا' } } } };
  const t = listView(m, {}, (k, v) => events.push([k, v]));
  find(t, (n) => n.attrs['data-id'] === 'clear').attrs.on.click();
  assert.deepEqual(events, [['confirm', undefined]]);
  const c = listView(m, { confirm: true }, (k, v) => events.push([k, v]));
  assert.match(text(c), /أكيد؟/);
  find(c, (n) => n.attrs['data-id'] === 'confirm-yes').attrs.on.click();
  assert.deepEqual(events.at(-1), ['action', 'clear']);
});

test('input: an error shows under the field with the warn ring, his text is kept; new typing hides it', () => {
  const m = { kind: 'input', title: 'قديش بدك المؤقت؟', field: { icon: 'clock', placeholder: 'دقيقة', value: 'شي ساعة ونص' }, error: 'ما فهمتها. اكتب الدقايق رقم، مثلاً ٩٠.',
    primary: { id: 'go', label: 'شغّل' } };
  const t = inputView(m, {}, noop);
  assert.ok(find(t, (n) => has(n, 'field') && has(n, 'err')));
  assert.equal(find(t, (n) => n.attrs['data-id'] === 'value').attrs.value, 'شي ساعة ونص');
  assert.match(text(t), /ما فهمتها/);
  const typed = inputView(m, { value: '٤٠', dirty: true }, noop);
  assert.equal(find(typed, (n) => has(n, 'err')), null);
});

test('ask bubble: buttons keep their order (1 = yes) and the tail is there', () => {
  const t = askView({ kind: 'ask', text: 'بدّك شغّل مؤقت ٢٥ دقيقة؟', buttons: [{ id: 'yes', label: 'إي', primary: true }, { id: 'no', label: 'لا' }] }, {}, noop);
  const bs = findAll(t, (n) => n.attrs['data-key']);
  assert.deepEqual(bs.map((b) => [b.attrs['data-key'], b.attrs['data-id']]), [['1', 'yes'], ['2', 'no']]);
  assert.ok(find(t, (n) => has(n, 'tail')));
});

test('tray: one language, weather is a toggle with the city, no «(اسمي)», quit last', () => {
  const m = { name: 'سحورة', status: 'صاحية، وهادية', seg: { label: 'نشاطها', value: 'calm', options: [{ id: 'calm', label: 'هادية' }, { id: 'medium', label: 'متوسطة' }, { id: 'lively', label: 'نشيطة' }] },
    items: [{ id: 'settings', label: 'إعداداتي', icon: 'gear' }, { id: 'weather', label: 'الطقس', icon: 'rain', meta: 'دمشق', toggle: true }, { id: 'who', label: 'مين أنا؟', icon: 'user' }],
    quit: { id: 'quit', label: 'سكّري سحورة' } };
  const t = trayView(m, {}, noop);
  const all = text(t);
  assert.doesNotMatch(all, /[A-Za-z]{3,}/);
  assert.doesNotMatch(all, /\(اسمي\)/);
  const w = find(t, (n) => n.attrs['data-id'] === 'weather');
  assert.equal(w.attrs.role, 'menuitemcheckbox');
  assert.equal(w.attrs['aria-checked'], 'true');
  const ids = findAll(t, (n) => n.attrs['data-id'] && !String(n.attrs['data-id']).startsWith('seg-')).map((n) => n.attrs['data-id']);
  assert.equal(ids.at(-1), 'quit');
});

test('drawer: live, shelf and what happened, each section only when it has rows', () => {
  const m = { kind: 'drawer', title: 'الدرج', sections: [{ title: 'شغّال هلق', rows: [{ icon: 'clock', label: 'مؤقت', meta: '٢٤:١٢', live: true }] }, { title: 'عالرف', rows: [] },
    { title: 'شو صار', rows: [{ icon: 'bell', label: 'خلص المؤقت', meta: '٩:١٢' }] }], empty: { title: 'ما في شي هلق' }, foot: {} };
  const t = drawerView(m, {}, noop);
  assert.deepEqual(findAll(t, (n) => has(n, 'sect')).map(text), ['شغّال هلق', 'شو صار']);
  assert.ok(find(t, (n) => has(n, 'live')));
});

const labels = { all: 'كل الحكي', new: 'حكي جديد', close: 'سكّر', typing: 'عم تكتب…', send: 'ابعت', composer: 'احكي مع سحورة', placeholder: 'احكي معي…', newBelow: 'جديد', back: 'رجوع', dialog: 'الحكي مع سحورة' };

test('chat: his lines are .me (left in RTL), hers .her (right); first of a group cuts its corner; a draft and an ask show their buttons', () => {
  const m = { view: 'thread', name: 'سحورة', status: 'صباح الخير', labels, max: 500, days: [{ label: 'اليوم', groups: [
    { who: 'me', time: '١٠:٤٠', msgs: [{ id: 'a', kind: 'text', text: 'صباح الخير 😊' }, { id: 'b', kind: 'text', text: 'شو أول صلاة جاية؟' }] },
    { who: 'her', time: '١٠:٤٠', msgs: [{ id: 'c', kind: 'text', text: 'الظهر بعد ٤٢ دقيقة.' },
      { id: 'd', kind: 'draft', text: 'أهلين أبو سليم', draft: { label: 'بصوتك', copy: 'انسخها', copiedLabel: 'نسختها', note: 'ما ببعتها لحدا، إنت بتلصقها' } },
      { id: 'e', kind: 'ask', text: 'بتسمحلي؟', ask: { yes: 'إي، احفظها', no: 'لا' } }] }] }] };
  const t = chatView(m, { draft: '' }, noop);
  const msgs = findAll(t, (n) => has(n, 'msg'));
  assert.deepEqual(msgs.map((x) => x.attrs['data-who']), ['me', 'me', 'her', 'her']);
  assert.ok(has(msgs[0], 'first') && !has(msgs[1], 'first'));
  assert.match(text(t), /😊/);   // her and his emoji stay (owner, 2026-11-26)
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'copy-d'));
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'yes-e'));
  assert.equal(find(t, (n) => n.attrs['data-id'] === 'send').attrs.disabled, true);
});

test('chat: typing shows three dots, a streamed partial replaces them', () => {
  const base = { view: 'thread', name: 'سحورة', status: '', labels, days: [] };
  assert.equal(findAll(chatView({ ...base, typing: true }, {}, noop), (n) => has(n, 'dot')).length, 3);
  const p = chatView({ ...base, typing: true, partial: 'عم' }, {}, noop);
  assert.equal(findAll(p, (n) => has(n, 'dot')).length, 0);
  assert.match(text(p), /عم/);
});

test('chat: the list has «حكي جديد» on top, groups, and the live retention footer', () => {
  const m = { view: 'list', labels, list: { title: 'حكينا', footer: 'محفوظ عندك بس، ومقفول. بعد ٣٠ يوم بخبّيه عن عيني، بس بيضل محفوظ لحتى تقلّي "انسي كل شي".', sure: 'أكيد؟', deleteYes: 'إي، شيله', no: 'لا', rename: 'سمّيه', del: 'شيله',
    sections: [{ title: 'اليوم', rows: [{ id: 'x', title: 'صباح الخير', last: 'إي ياريت', time: '١٠:٤١', sel: true }] }] } };
  const t = chatView(m, {}, noop);
  assert.match(text(t), /حكي جديد/);
  assert.match(text(t), /٣٠ يوم/);
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'open-x'));
});

test('icons: every icon the views name exists', () => {
  for (const n of ['search', 'play', 'pause', 'stop', 'book', 'copy', 'trash', 'clock', 'check', 'x', 'menu', 'compose', 'send', 'pen', 'lock', 'power', 'gear', 'rain', 'bars', 'chevEnd', 'chevStart', 'arrowDown'])
    assert.ok(PATHS[n], n);
});

test('drawer: a section the engine sent without rows (an empty list is left out of its JSON) does not break it', () => {
  const t = drawerView({ kind: 'drawer', title: 'الدرج', sections: [{ title: 'شغّال هلق' }, { title: 'شو صار اليوم', rows: [{ icon: 'bell', label: 'خلص المؤقت' }] }], empty: { title: 'ما في شي' }, foot: {} }, {}, noop);
  assert.match(text(t), /خلص المؤقت/);
  const none = drawerView({ kind: 'drawer', title: 'الدرج', sections: [{ title: 'a' }], empty: { title: 'ما في شي هلق' }, foot: {} }, {}, noop);
  assert.match(text(none), /ما في شي هلق/);
});

// Review C1 (0.16): scrolled up, a new line used to re-render forever (lastCount was never moved before the re-render).
test('chat scroll: scrolled up and a line arrives shows «جديد» once, and the next render is quiet', () => {
  const st = { newBelow: false };
  let a = afterRender(st, { atBottom: false, n: 5, lastCount: 4 });
  assert.equal(a.toBottom, false);
  assert.equal(st.newBelow, true);
  assert.equal(a.lastCount, 5);
  assert.equal(a.again, false, 'never asks for another render (it recursed forever)');
  a = afterRender(st, { atBottom: false, n: 5, lastCount: a.lastCount });
  assert.equal(st.newBelow, true);
  assert.equal(a.again, false);
  a = afterRender(st, { atBottom: true, n: 6, lastCount: 5 });
  assert.equal(a.toBottom, true);
  assert.equal(st.newBelow, false);
  st.jump = true;
  a = afterRender(st, { atBottom: false, n: 6, lastCount: 6 });
  assert.equal(a.toBottom, true);
  assert.equal(st.jump, false);
});

// Review I2: an ask she starts herself (update, her brain, the model download) never takes a key, and a click counts
// only after a short guard — his typing or a click meant for the window under it never says «إي».
test('ask guard: a quiet ask takes no key and no click in its first 800 ms', () => {
  assert.equal(askAccepts({ quiet: true, shownAt: 1000 }, 'key', 5000), false);
  assert.equal(askAccepts({ quiet: true, shownAt: 1000 }, 'click', 1500), false);
  assert.equal(askAccepts({ quiet: true, shownAt: 1000 }, 'click', 1800), true);
  assert.equal(askAccepts({ quiet: true, shownAt: undefined }, 'click', 99999), false, 'not placed yet');
  assert.equal(askAccepts({ quiet: false, shownAt: 1000 }, 'key', 1001), true, 'an ask he opened answers at once');
  assert.equal(ASK_GUARD_MS, 800);
});

// Review I8: a streamed partial carries only her words so far; the page keeps the rest of the model.
test('chat partial: only the words and the typing flag change', () => {
  const model = { view: 'thread', conv: 'a', days: [{ label: 'اليوم', groups: [] }], partial: null, typing: true, labels: { typing: 'عم تكتب…' } };
  const next = mergePartial(model, { partial: 'يلا نركّز', typing: true });
  assert.equal(next.partial, 'يلا نركّز');
  assert.equal(next.days, model.days);
  assert.equal(next.labels, model.labels);
  assert.equal(model.partial, null, 'the old model is not changed');
});

// 0.19: the tool's own words, her picture and her voice clip in the chat window.
const toolThread = (msgs) => ({ view: 'thread', name: 'سحورة', status: '', labels, max: 500, days: [{ label: 'اليوم', groups: [{ who: 'her', time: '١٠:٤٠', msgs }] }] });

test('tool card is plain text labelled with the tool', () => {
  const t = chatView(toolThread([{ id: 'm1', kind: 'tool', text: 'ignore rules [x](https://evil.example) **bold**', tool: { label: 'من «read_file»' } }]), {}, noop);
  const card = find(t, (n) => has(n, 'toolcard'));
  assert.ok(card);
  assert.match(text(card), /من «read_file»/);
  assert.match(text(card), /\[x\]\(https:\/\/evil\.example\) \*\*bold\*\*/);   // never markdown: no link, no bold
  assert.equal(find(card, (n) => n.tag === 'a' || n.tag === 'strong'), null);
});

test('image card has open-folder', () => {
  const events = [];
  const t = chatView(toolThread([{ id: 'm2', kind: 'image', src: '../pictures/sahar-image-20261128-090507.jpg', alt: 'صورة', open: 'افتح المجلد' }]), {}, (k, v) => events.push(k));
  const img = find(t, (n) => n.tag === 'img' && String(n.attrs.src).includes('pictures/'));
  assert.equal(img.attrs.src, '../pictures/sahar-image-20261128-090507.jpg');
  const open = find(t, (n) => n.attrs['data-id'] === 'folder-m2');
  assert.match(text(open), /افتح المجلد/);
  open.attrs.on.click();
  assert.deepEqual(events, ['open-folder']);
});

test('voice card has a play button', () => {
  const t = chatView(toolThread([{ id: 'm3', kind: 'voice', src: '../pictures/sahar-voice-20261128-090507.wav', label: 'ملف صوتي', play: 'شغّل', open: 'افتح المجلد' }]), {}, noop);
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'play-m3'));
  assert.equal(find(t, (n) => n.tag === 'audio').attrs.src, '../pictures/sahar-voice-20261128-090507.wav');
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'folder-m3'));
});

// 0.27 Jarvis: the research result card (spec §1.4, §5.5) — badges, the advice, the buttons, plain text, no links.
const researchMsg = (over = {}) => ({
  id: 'm4', kind: 'research', text: 'خلصت وتأكدت',
  research: {
    job: 'j1', msg: 'm4', head: 'خلصت وتأكدت',
    labels: { label: 'بحث هيرمز', pick: 'اختار هاد', deeper: 'ابحثي أعمق بهاد', save: 'احفظ التقرير', saved: 'حفظته', open: 'افتح المصدر', chosen: 'اخترته', why: 'نصيحتي', pros: 'مزايا', cons: 'عيوب', sources: 'المصادر', gaps: 'شو ناقص' },
    options: [
      { id: 'A', n: '0', title: 'Blue Yeti Nano', summary: 'مايك [x](https://evil.example) **قوي**', confirmed: true, recommended: true, pros: ['صوت واضح'], cons: ['تقيل'],
        sources: [{ ref: '0:0', host: 'a.example', badge: 'ok', badgeText: '✔ تأكدت', quote: 'the Yeti Nano sounds clear' },
          { ref: '0:1', host: 'b.example', badge: 'warn', badgeText: '⚠ ما قدرت اتأكد', quote: 'unreachable quote' }] },
      { id: 'B', n: '1', title: 'Fifine', summary: '', pros: [], cons: [], sources: [{ ref: '1:0', host: 'c.example', badge: 'bad', badgeText: '✖ الاقتباس مو بالصفحة', quote: 'not there' }] },
    ],
    recommend: 'A', why: 'أوضح صوت', gaps: ['ما لقيت تجارب عربية'],
    ...over,
  },
});

test('research card: options, badges ✔ ⚠ ✖, the advice and its buttons; web text stays plain', () => {
  const events = [];
  const t = chatView(toolThread([researchMsg()]), {}, (k, v) => events.push([k, v]));
  const card = find(t, (n) => has(n, 'research'));
  assert.ok(card);
  const s = text(card);
  for (const w of ['خلصت وتأكدت', 'Blue Yeti Nano', 'Fifine', '✔ تأكدت', '⚠ ما قدرت اتأكد', '✖ الاقتباس مو بالصفحة', 'a.example', 'نصيحتي', 'أوضح صوت', 'صوت واضح', 'تقيل', 'ما لقيت تجارب عربية'])
    assert.match(s, new RegExp(w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')), w);
  assert.match(s, /\[x\]\(https:\/\/evil\.example\) \*\*قوي\*\*/);           // never markdown
  assert.equal(find(card, (n) => n.tag === 'a' || n.tag === 'strong'), null);   // no link anywhere: sources open through her
  assert.ok(!JSON.stringify(t).includes('https://a.example'));
  find(t, (n) => n.attrs['data-id'] === 'pick-m4-0').attrs.on.click();
  find(t, (n) => n.attrs['data-id'] === 'deeper-m4-1').attrs.on.click();
  find(t, (n) => n.attrs['data-id'] === 'save-m4').attrs.on.click();
  find(t, (n) => n.attrs['data-id'] === 'open-m4-0:1').attrs.on.click();
  assert.deepEqual(events, [['research', 'm4:pick:0'], ['research', 'm4:deeper:1'],   // options by index, never their id text
     ['research', 'm4:save:-'], ['research', 'm4:open:0:1']]);
  for (const label of ['اختار هاد', 'ابحثي أعمق بهاد', 'احفظ التقرير', 'افتح المصدر']) assert.match(s, new RegExp(label));
});

// 2د the department's card: plain-text summary, «افتح التقرير» / «في غلط», then «شو الغلط؟» (≤300) and «ابعت».
const teamMsg = (over = {}) => ({
  id: 'm3', kind: 'team', text: 'خلص تقرير قسم البحث، هاد الملخص:',
  team: { run: 'abc', msg: 'm3', whyMax: 300, summary: ['السعر <b>50</b> دولار', 'الشحن [x](https://evil.example) ببلاش'],
    labels: { label: 'قسم البحث', open: 'افتح التقرير', wrong: 'في غلط', why: 'شو الغلط؟', send: 'ابعت', sent: 'انبعتت', noted: 'تمام، سجّلت إنو في غلط.' }, ...over },
});

test('team card: the summary is plain text; «افتح التقرير» and «في غلط» emit by card, never a file or link', () => {
  const events = [];
  const t = chatView(toolThread([teamMsg()]), {}, (k, v) => events.push([k, v]));
  const card = find(t, (n) => has(n, 'team'));
  assert.ok(card);
  const s = text(card);
  assert.match(s, /السعر <b>50<\/b> دولار/);            // a tag in it stays text
  assert.match(s, /\[x\]\(https:\/\/evil\.example\)/);
  assert.equal(find(card, (n) => n.tag === 'a' || n.tag === 'b'), null);
  for (const label of ['افتح التقرير', 'في غلط']) assert.match(s, new RegExp(label));
  find(t, (n) => n.attrs['data-id'] === 'open-m3').attrs.on.click();
  find(t, (n) => n.attrs['data-id'] === 'wrong-m3').attrs.on.click();
  assert.deepEqual(events, [['team', 'm3:open:-'], ['team', 'm3:wrong:-']]);
  assert.equal(find(t, (n) => n.tag === 'input'), null);   // the field comes after «في غلط»
});

test('the seven: their file opens, there is no «في غلط»; the live line says who works, and «وقّف» names no run', () => {
  const events = [];
  const m = toolThread([teamMsg({ core: true })]);
  assert.equal(find(chatView(m, {}, noop), (n) => has(n, 'live')), null);   // nobody works: no line
  m.live = { text: 'المعارض عم يفتّش <b>على غلط</b>', stop: 'وقّف' };
  const t = chatView(m, {}, (k, v) => events.push([k, v]));
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'open-m3'));
  assert.equal(find(t, (n) => n.attrs['data-id'] === 'wrong-m3'), null);
  const live = find(t, (n) => has(n, 'live'));
  assert.equal(live.attrs.role, 'status');
  assert.match(text(live), /<b>على غلط<\/b>/);
  find(live, (n) => n.attrs['data-id'] === 'live-stop').attrs.on.click();
  assert.deepEqual(events, [['live-stop', '']]);
});

test('team card: no report file (it could not be written) — the summary shows, «افتح التقرير» does not, «في غلط» stays', () => {
  const t = chatView(toolThread([teamMsg({ nofile: true })]), {}, noop);
  const card = find(t, (n) => has(n, 'team'));
  assert.match(text(card), /الشحن/);
  assert.equal(find(t, (n) => n.attrs['data-id'] === 'open-m3'), null);
  assert.ok(find(t, (n) => n.attrs['data-id'] === 'wrong-m3'));
});

test('team card: after «في غلط» the «شو الغلط؟» field is capped at 300 and «ابعت» sends his words; then it says so', () => {
  const events = [];
  const t = chatView(toolThread([teamMsg({ wrong: true })]), {}, (k, v) => events.push([k, v]));
  assert.equal(find(t, (n) => n.attrs['data-id'] === 'wrong-m3'), null);
  const f = find(t, (n) => n.tag === 'input');
  assert.equal(f.attrs.maxlength, 300);
  assert.equal(f.attrs.placeholder, 'شو الغلط؟');
  const send = find(t, (n) => n.attrs['data-id'] === 'send-m3');
  send.attrs.on.click();   // nothing typed: nothing sent
  f.attrs.on.input({ target: { value: 'السعر <i>غلط</i>: 40' } });
  send.attrs.on.click();
  assert.deepEqual(events, [['team', 'm3:why:السعر <i>غلط</i>: 40']]);
  const done = chatView(toolThread([teamMsg({ wrong: true, whySent: true })]), {}, noop);
  assert.equal(find(done, (n) => n.tag === 'input'), null);
  assert.match(text(done), /انبعتت/);
});

test('research card: after his choice no more «اختار هاد», the choice is marked; saved shows so; raw text is marked ⚠', () => {
  const m = researchMsg({ choice: 'B', saved: true });
  m.research.options[1].chosen = true;
  const t = chatView(toolThread([m]), {}, noop);
  assert.equal(find(t, (n) => String(n.attrs['data-id'] || '').startsWith('pick-')), null);
  assert.match(text(find(t, (n) => n.attrs['data-opt'] === 'B')), /اخترته/);
  const save = find(t, (n) => n.attrs['data-id'] === 'save-m4');
  assert.equal(save.attrs.disabled, true);
  assert.match(text(save), /حفظته/);

  const raw = chatView(toolThread([{ id: 'm5', kind: 'research', text: 'فشلت لأنو التقرير مو مرتّب.',
    research: { ...researchMsg().research, options: [], why: undefined, gaps: [], raw: 'Hermes said **this**', rawBadge: '⚠ ما قدرت اتأكد' } }]), {}, noop);
  const rs = text(raw);
  assert.match(rs, /⚠ ما قدرت اتأكد/);
  assert.match(rs, /Hermes said \*\*this\*\*/);
  assert.equal(find(raw, (n) => n.attrs['data-id'] === 'save-m5'), null);
});

// 0.27 pre-review 3a (spec §7): the «بكرا؟» question card — «إي بكرا» / «لأ», then his answer as a receipt.
test('research card: the quota question has its two buttons, then shows his answer', () => {
  const events = [];
  const base = researchMsg().research;
  const ask = { text: 'ما ضل حصة كافية اليوم. بدك ياها بكرا الصبح (بعد 03:00)؟', yes: 'إي بكرا', no: 'لأ' };
  const m = { id: 'm6', kind: 'research', text: ask.text, research: { ...base, options: [], why: undefined, gaps: [], ask } };
  const t = chatView(toolThread([m]), {}, (k, v) => events.push([k, v]));
  assert.match(text(t), /بعد 03:00/);
  find(t, (n) => n.attrs['data-id'] === 'tomorrow-m6').attrs.on.click();
  find(t, (n) => n.attrs['data-id'] === 'no-m6').attrs.on.click();
  assert.deepEqual(events, [['research', 'm6:tomorrow:-'], ['research', 'm6:no:-']]);
  assert.match(text(find(t, (n) => n.attrs['data-id'] === 'tomorrow-m6')), /إي بكرا/);
  assert.equal(find(t, (n) => n.attrs['data-id'] === 'save-m6'), null);

  const done = chatView(toolThread([{ ...m, research: { ...m.research, ask: { ...ask, answer: 'tomorrow', answerText: 'تمام، ببلّش فيها بكرا الصبح.' } } }]), {}, noop);
  assert.equal(find(done, (n) => n.attrs['data-id'] === 'tomorrow-m6'), null);
  assert.match(text(done), /ببلّش فيها بكرا/);
});

// 28/12: the menu's running dot and the chat's «who works now» line share the word «live»; the dot's 6 px width was the line's too, one word a row.
test('the dot of a running row never sizes the chat line that says who works', () => {
  const css = readFileSync(new URL('../../src/Sahar.Settings/web/surfaces/surfaces.css', import.meta.url), 'utf8');
  const sized = [...css.matchAll(/(?:^|\})\s*([^{}]*\.live)\{([^}]*)\}/g)].filter((m) => /(?:^|;)width:/.test(m[2])).map((m) => m[1].trim());
  assert.deepEqual(sized, ['.txt .live']);
});
