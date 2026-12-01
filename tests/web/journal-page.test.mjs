// 0.26 «دفتري» (spec §4.1; owner 30/11 «الدفتر إلها»): he can read her diary day by day — never change it.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.className = ''; this.textContent = ''; this.value = ''; this.style = {}; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  removeAttribute(k) { delete this.attrs[k]; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = c; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  fire(t) { for (const f of this.listeners[t] || []) f(); }
  focus() {}
  querySelector() { return new El('span'); }
  get classList() {
    const self = this;
    return { add: (c) => { self.className = `${self.className} ${c}`.trim(); }, contains: (c) => self.className.split(/\s+/).includes(c), toggle() {} };
  }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };
globalThis.queueMicrotask ??= (f) => f();

const { strings, setLang, t } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/journal.js');
const today = await import('../../src/Sahar.Settings/web/js/pages/today.js');
const { pages } = await import('../../src/Sahar.Settings/web/js/pages/registry.js');
const { ICONS } = await import('../../src/Sahar.Settings/web/js/icons.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const text = (roots) => all(roots).map((e) => [e.textContent, ...(e.children || []).filter((c) => c && 'text' in c && !('children' in c)).map((c) => c.text)].join(' ')).join('\n');

const DAYS = { days: [
  { day: '2026-12-09', entry: true, notes: 0, catchUp: false, opening: false },
  { day: '2026-12-10', entry: true, notes: 1, catchUp: true, opening: false },
] };
const DAY10 = { day: '2026-12-10', entry: 'أول فقرة من يومي.\n\nتاني فقرة.', writtenAt: '2026-12-11T09:30:00+03:00', catchUp: true, opening: null,
  notes: [{ at: '2026-12-10T14:05:00+03:00', text: 'فرحت لما خلّص شغلو' }] };

async function draw({ days = DAYS, day = DAY10, life = { usedSeconds: 420, limitMinutes: 20, changes: [] }, value = { mindLifeMinutes: 20 } } = {}) {
  setLang('ar');
  const asked = [], sets = [];
  const ask = async (type, args) => {
    asked.push([type, args]);
    if (type === 'mind-journal-days') return { ok: true, ...days };
    if (type === 'mind-journal-day') return day && args?.day === day.day ? { ok: true, ...day } : { ok: false, error: 'not-found' };
    if (type === 'mind-life') return { ok: true, ...life };
    return { ok: false };
  };
  page.away?.();
  const roots = (await page.render({ S: { value }, tx: t, ask, set: async (k, v) => { sets.push([k, v]); return { ok: true }; }, render: () => {} })).filter(Boolean);
  return { roots, asked, sets };
}

test('journal-page renders a day', async () => {
  const { roots, asked } = await draw();
  assert.deepEqual(asked.find(([k]) => k === 'mind-journal-day')[1], { day: '2026-12-10' });   // the newest day first
  const entry = byId(roots, 'journal-entry');
  assert.ok(entry, 'the entry');
  assert.equal(entry.children.filter((c) => c.tagName === 'P').length, 2);   // paragraphs
  const all = text(roots);
  assert.match(all, /أول فقرة من يومي/);
  assert.match(all, /فرحت لما خلّص شغلو/);
  assert.match(all, /14:05/);                       // a note with its time
  assert.match(all, /كتبتها الصبح/);                 // a catch-up day says so
  assert.match(all, /شو تغيّر فيني/);
  assert.match(all, /لسا ما تغيّر شي فيني/);
  assert.match(all, /فكّرت اليوم 7 دقايق من 20/);
  assert.equal(strings.ar.pageJournal, 'دفتري');
  // 0.26.1 (#6): the date title and the picker's day names carry Western digits only.
  const dayTitle = byId(roots, 'journal-day').textContent;
  assert.match(dayTitle, /10/);
  assert.doesNotMatch(dayTitle + text([byId(roots, 'journal-pick')]), /[\u0660-\u0669\u06F0-\u06F9\u066A\u066B]/);
  // CI 46460690900: the section said «وقت تفكيري باليوم» right above a row with the same words.
  const heads = roots.flatMap((r) => [...walk(r)]).filter((e) => e.tagName === 'H2' && e.className === 'section').map((e) => e.textContent);
  assert.deepEqual(heads, ['شو تغيّر فيني', 'تفكيري']);
});

test('no edit or delete controls', async () => {
  const { roots } = await draw();
  const els = all(roots);
  assert.equal(els.filter((e) => 'contenteditable' in e.attrs).length, 0);
  assert.equal(els.filter((e) => e.tagName === 'TEXTAREA' || (e.tagName === 'INPUT' && e.attrs.type !== 'range')).length, 0);
  const buttons = els.filter((e) => e.tagName === 'BUTTON').map((b) => b.id).sort();
  assert.deepEqual(buttons, ['journal-next', 'journal-prev']);
  const selects = els.filter((e) => e.tagName === 'SELECT').map((s) => s.id).sort();
  assert.deepEqual(selects, ['journal-budget', 'journal-pick']);
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/journal.js', import.meta.url), 'utf8');
  assert.doesNotMatch(src, /innerHTML|insertAdjacentHTML|outerHTML|contenteditable/);
  assert.doesNotMatch(src, /'mind-journal-(edit|delete|remove|set|write)/);
  assert.match(src, /\]\.filter\(Boolean\);/);
});

test('the date picker lists only the days that exist, newest first; prev/next walk them', async () => {
  const { roots } = await draw();
  const pick = byId(roots, 'journal-pick');
  assert.deepEqual(pick.children.map((o) => o.attrs.value), ['2026-12-10', '2026-12-09']);
  assert.equal(byId(roots, 'journal-next').attrs.disabled, '');   // the newest: no next
  assert.equal(byId(roots, 'journal-prev').attrs.disabled, undefined);
});

test('empty diary state', async () => {
  const { roots } = await draw({ days: { days: [] }, day: null });
  assert.match(text(roots), /لسا ما كتبت شي بدفتري/);
  assert.equal(byId(roots, 'journal-pick'), undefined);
});

test('the new first page after «انسي كل شي» shows its one line', async () => {
  const days = { days: [{ day: '2026-12-11', entry: false, notes: 0, catchUp: false, opening: true }] };
  const day = { day: '2026-12-11', entry: null, writtenAt: null, catchUp: false, opening: 'بلّشت دفتر جديد اليوم.', notes: [] };
  const { roots } = await draw({ days, day });
  assert.match(text(roots), /بلّشت دفتر جديد اليوم\./);
});

test('the budget control: 0–60 by 5, «مطفي» at 0, saved as mindLifeMinutes', async () => {
  const { roots, sets } = await draw({ value: { mindLifeMinutes: 0 }, life: { usedSeconds: 0, limitMinutes: 0, changes: [] } });
  const b = byId(roots, 'journal-budget');
  assert.deepEqual(b.children.map((o) => Number(o.attrs.value)), [0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60]);
  assert.equal(b.children[0].textContent, 'مطفي');
  assert.equal(b.value, '0');
  assert.match(text(roots), /وقت تفكيري مطفي/);
  b.value = '30';
  b.fire('change');
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(sets, [['mindLifeMinutes', 30]]);
});

test('minutes line', async () => {
  setLang('ar');
  assert.equal(page.minutesLine(t, 420, 20), 'فكّرت اليوم 7 دقايق من 20');
  assert.equal(page.minutesLine(t, 60, 20), 'فكّرت اليوم دقيقة وحدة من 20');
  assert.equal(page.minutesLine(t, 120, 20), 'فكّرت اليوم دقيقتين من 20');
  assert.equal(page.minutesLine(t, 15 * 60, 20), 'فكّرت اليوم 15 دقيقة من 20');
  assert.equal(page.minutesLine(t, 0, 20), 'لسا ما فكّرت اليوم، عندي 20 دقيقة');
  assert.equal(page.minutesLine(t, 0, 0), 'وقت تفكيري مطفي');
  setLang('en');
  assert.equal(page.minutesLine(t, 420, 20), 'I thought 7 of 20 minutes today');
  setLang('ar');
  // today.js renders it too
  const roots = await today.render({ tx: t, render: () => {}, ask: async (type) => type === 'mind-life'
    ? { ok: true, usedSeconds: 420, limitMinutes: 20, changes: [] } : { ok: true, engine: true, log: { entries: [], counts: { all: 0, asked: 0, refused: 0 } } } });
  assert.match(text(roots), /فكّرت اليوم 7 دقايق من 20/);
  const off = await today.render({ tx: t, render: () => {}, ask: async (type) => type === 'mind-life' ? { ok: false }
    : { ok: true, engine: true, log: { entries: [], counts: { all: 0, asked: 0, refused: 0 } } } });
  assert.ok(off.every((x) => x !== null && x !== undefined), 'no null part (app.js would append it as «null»)');
});

test('the page sits right after «قلبي», with an icon that exists, its css on the tokens', () => {
  const i = pages.findIndex((p) => p.id === 'journal');
  assert.equal(pages[i - 1].id, 'heart');
  assert.deepEqual({ ...pages[i] }, { id: 'journal', group: 2, icon: 'book-open', available: true, title: 'pageJournal', fallback: { ar: 'دفتري', en: 'My diary' } });
  assert.ok(ICONS['book-open']);
  const css = readFileSync(new URL('../../src/Sahar.Settings/web/css/journal.css', import.meta.url), 'utf8');
  assert.doesNotMatch(css, /#[0-9a-fA-F]{3,8}\b/);
  assert.match(readFileSync(new URL('../../src/Sahar.Settings/web/index.html', import.meta.url), 'utf8'), /css\/journal\.css/);
  for (const k of Object.keys(strings.ar).filter((x) => x.startsWith('journal') || x.startsWith('life'))) assert.ok(strings.en[k], k);
});
