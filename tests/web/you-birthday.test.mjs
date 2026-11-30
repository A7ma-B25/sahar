// 0.25 «عنك»: his birthday (the owner's sheet E4 #91 needs it) — day and month only, optional; «—» clears it; both words
// in both languages; it saves "MM-DD" through the settings key userBirthday.
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.className = ''; this.textContent = ''; this.value = ''; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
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

const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
await import('../../src/Sahar.Settings/web/js/strings/mind-memory.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/you.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const byId = (roots, id) => roots.flatMap((r) => [...walk(r)]).find((e) => e.id === id);
const tx = (k) => strings.ar[k] ?? k;

async function draw(birthday) {
  const sets = [];
  const roots = (await page.render({
    S: { value: { userBirthday: birthday } }, tx,
    set: async (k, v) => { sets.push([k, v]); return { ok: !(k === 'userBirthday' && v === '02-30') }; },
    ask: async () => ({ ok: false }),
    render: () => {},
  })).filter(Boolean);
  return { roots, sets };
}

test('birthday: words in both languages', () => {
  for (const k of ['youBirthdaySection', 'youBirthday', 'youBirthdayHint', 'youBirthdayDay', 'youBirthdayMonth', 'youBirthdayBad']) {
    assert.ok(strings.ar[k]?.length > 0, `ar.${k}`);
    assert.ok(strings.en[k]?.length > 0, `en.${k}`);
  }
  assert.equal(strings.ar.youBirthdaySection, 'عيد ميلادك');
  assert.match(strings.ar.youBirthdayHint, /اليوم والشهر بس/);
});

test('birthday: shows what is saved, saves MM-DD once both are chosen, clears with —', async () => {
  const { roots, sets } = await draw('04-07');
  const day = byId(roots, 'birthday-day'), month = byId(roots, 'birthday-month');
  assert.ok(day && month, 'two pickers');
  assert.equal(day.value, '7');
  assert.equal(month.value, '4');
  assert.equal(day.children.length, 32);     // — and 1–31
  assert.equal(month.children.length, 13);   // — and 12 months
  day.value = '9'; day.fire('change');
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(sets.at(-1), ['userBirthday', '04-09']);
  day.value = ''; day.fire('change');
  month.value = ''; month.fire('change');
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(sets.at(-1), ['userBirthday', '']);
});

test('birthday: none saved — nothing chosen; a half choice waits; a day the month lacks says so', async () => {
  const { roots, sets } = await draw(undefined);
  const day = byId(roots, 'birthday-day'), month = byId(roots, 'birthday-month');
  assert.equal(day.value, '');
  assert.equal(month.value, '');
  day.value = '30'; day.fire('change');
  await new Promise((r) => setTimeout(r, 0));
  assert.equal(sets.length, 0);
  month.value = '2'; month.fire('change');
  await new Promise((r) => setTimeout(r, 0));
  assert.deepEqual(sets.at(-1), ['userBirthday', '02-30']);
  assert.equal(byId(roots, 'birthday-error').textContent, strings.ar.youBirthdayBad);
});

test('a page\'s empty slot is never drawn as «null» (seen on «عنك» in CI 46444508082)', async () => {
  const { readFileSync } = await import('node:fs');
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/app.js', import.meta.url), 'utf8');
  assert.ok(src.includes('.filter((n) => n !== null && n !== undefined && n !== false)'));
});
