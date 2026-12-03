// 0.28 «مهاراتي» (spec §4.3; owner 30/11): her skills with their stages, what he gave her to study, a link or a file, «انسي هالمهارة» with a yes.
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
  async fire(t, e) { for (const f of this.listeners[t] || []) await f(e); }
  focus() {}
  get classList() { const self = this; return { add: (c) => { self.className = `${self.className} ${c}`.trim(); }, contains: (c) => self.className.split(/\s+/).includes(c), toggle() {} }; }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} } };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };

const { strings, setLang, t } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/skills.js');
const { pages } = await import('../../src/Sahar.Settings/web/js/pages/registry.js');
const { ICONS } = await import('../../src/Sahar.Settings/web/js/icons.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const all = (roots) => roots.flatMap((r) => [...walk(r)]);
const byId = (roots, id) => all(roots).find((e) => e.id === id);
const text = (roots) => all(roots).map((e) => [e.textContent, ...(e.children || []).filter((c) => c && 'text' in c && !('children' in c)).map((c) => c.text)].join(' ')).join('\n');

const SKILLS = [
  { slug: 'a1', name: 'القصيدة العربية', description: 'شرح', stage: 'studying', origin: 'source', his: false, help: false, quiz: 2, works: [], fails: [] },
  { slug: 'b2', name: 'جداول', description: '', stage: 'understood', origin: 'source', his: true, help: false, quiz: 5, works: [], fails: [] },
  { slug: 'c3', name: 'تقرير الأسبوع', description: '', stage: 'practiced', origin: 'taught', his: false, help: true, quiz: null, works: ['افتح الملف أول'], fails: ['النسخ من المتصفح'] },
];
const SOURCES = [
  { id: 's1', kind: 'web', label: 'صفحة', his: false, state: 'ready', done: 4, total: 4, summary: 'سطر أول\nسطر تاني', problem: null, quiz: 5 },
  { id: 's2', kind: 'pdf', label: 'كتاب.pdf', his: true, state: 'studying', done: 1, total: 4, summary: null, problem: null, quiz: null },
  { id: 's3', kind: 'youtube', label: 'فيديو', his: false, state: 'failed', done: 0, total: 0, summary: null, problem: 'no-subtitles', quiz: null },
];

async function draw({ skills = SKILLS, sources = SOURCES, answer = {} } = {}) {
  setLang('ar');
  const asked = [];
  const ask = async (type, args) => {
    asked.push(args ? [type, args] : [type]);
    if (type === 'mind-learn') return { ok: true, skills, sources };
    return answer[type] ?? { ok: true };
  };
  page.away?.();
  const roots = await page.render({ S: { value: {} }, tx: t, ask, set: async () => ({ ok: true }), render: () => {} });
  assert.equal(roots.filter((r) => !r).length, 0);
  page.leave();
  return { roots, asked };
}

test('skills page renders stages', async () => {
  const { roots } = await draw();
  assert.match(text([byId(roots, 'sk-skill-a1')]), /عم أدرس/);
  assert.match(text([byId(roots, 'sk-skill-b2')]), /فهمت/);
  assert.match(text([byId(roots, 'sk-skill-b2')]), /5\/5/);
  const c = text([byId(roots, 'sk-skill-c3')]);
  assert.match(c, /جرّبت ونجحت/);
  assert.match(c, /بدي مساعدة فيها/);
  assert.match(c, /افتح الملف أول/);
  assert.match(c, /النسخ من المتصفح/);
  assert.doesNotMatch(text([byId(roots, 'sk-skill-a1')]), /بدي مساعدة/);
  assert.equal(strings.ar.pageSkills, 'مهاراتي');
});

test('a failed test is not «فهمت» and may be tried again; a long reading shows how far', async () => {
  const { roots, asked } = await draw({ sources: [
    { ...SOURCES[0], id: 'q1', quiz: 2 },
    { ...SOURCES[1], id: 'r1', done: 0, total: 0, read: 12, readTotal: 48 },
  ] });
  assert.doesNotMatch(text([byId(roots, 'sk-source-q1')]), /فهمت/);
  assert.match(text([byId(roots, 'sk-source-q1')]), /امتحاني 2\/5/);
  assert.match(text([byId(roots, 'sk-source-r1')]), /25%/);
  await byId(roots, 'sk-retry-q1').fire('click');
  assert.ok(asked.some(([c, a]) => c === 'mind-learn-retry' && a.source === 'q1'));
});

test('sources: progress, whose, summary, and a retry only on a failed one', async () => {
  const { roots, asked } = await draw();
  assert.match(text([byId(roots, 'sk-source-s1')]), /سطر تاني/);
  assert.match(text([byId(roots, 'sk-source-s1')]), /فهمت 5\/5/);
  assert.match(text([byId(roots, 'sk-source-s2')]), /1.*4/);
  assert.match(text([byId(roots, 'sk-source-s2')]), /ملفك/);
  assert.match(text([byId(roots, 'sk-source-s3')]), /كلام مكتوب/);
  assert.ok(byId(roots, 'sk-retry-s3'));
  assert.equal(byId(roots, 'sk-retry-s1'), undefined);
  await byId(roots, 'sk-retry-s3').fire('click');
  assert.deepEqual(asked.find(([k]) => k === 'mind-learn-retry'), ['mind-learn-retry', { source: 's3' }]);
});

test('add source by link and by file', async () => {
  const { roots, asked } = await draw();
  byId(roots, 'sk-link').value = ' https://example.com/a ';
  await byId(roots, 'sk-add-link').fire('click');
  assert.deepEqual(asked.find(([k]) => k === 'mind-learn-link'), ['mind-learn-link', { link: 'https://example.com/a' }]);
  assert.equal(byId(roots, 'sk-link').value, '');
  await byId(roots, 'sk-add-file').fire('click');
  assert.deepEqual(asked.find(([k]) => k === 'mind-learn-file'), ['mind-learn-file']);   // his picker: the page never holds a path
});

test('a link she cannot take says why and stays in the field; a cancelled picker says nothing', async () => {
  const { roots } = await draw({ answer: { 'mind-learn-link': { ok: false, error: 'bad-link' }, 'mind-learn-file': { ok: false, error: 'cancelled' } } });
  byId(roots, 'sk-link').value = 'مرحبا';
  await byId(roots, 'sk-add-link').fire('click');
  assert.match(byId(roots, 'sk-status').textContent, /https/);
  assert.equal(byId(roots, 'sk-link').value, 'مرحبا');
  await byId(roots, 'sk-add-file').fire('click');
  assert.equal(byId(roots, 'sk-status').textContent, '');
});

test('«انسي هالمهارة» and a delete ask first', async () => {
  const { roots, asked } = await draw();
  await byId(roots, 'sk-forget-a1').fire('click');
  assert.equal(asked.some(([k]) => k === 'mind-learn-forget'), false);
  await byId(roots, 'sk-forget-a1-no').fire('click');
  assert.ok(byId(roots, 'sk-forget-a1'));
  await byId(roots, 'sk-forget-a1').fire('click');
  await byId(roots, 'sk-forget-a1-yes').fire('click');
  assert.deepEqual(asked.find(([k]) => k === 'mind-learn-forget'), ['mind-learn-forget', { skill: 'a1' }]);
  await byId(roots, 'sk-delete-s2').fire('click');
  assert.equal(asked.some(([k]) => k === 'mind-learn-delete'), false);
  await byId(roots, 'sk-delete-s2-yes').fire('click');
  assert.deepEqual(asked.find(([k]) => k === 'mind-learn-delete'), ['mind-learn-delete', { source: 's2' }]);
});

test('empty lists say so', async () => {
  const { roots } = await draw({ skills: [], sources: [] });
  assert.ok(byId(roots, 'sk-skills-empty'));
  assert.ok(byId(roots, 'sk-sources-empty'));
});

test('every read problem has its words in both languages, as her chat says them', () => {
  for (const code of ['empty', 'too-big', 'unreadable', 'scanned', 'reversed', 'unreachable', 'no-subtitles', 'no-helper', 'no-eyes', 'no-ear', 'missing', 'bad-output'])
    for (const lang of ['ar', 'en']) assert.ok(strings[lang][`skProblem_${code}`], `${lang} ${code}`);
  assert.deepEqual(Object.keys(strings.ar).filter((k) => k.startsWith('sk')).sort(), Object.keys(strings.en).filter((k) => k.startsWith('sk')).sort());
});

test('the page is after «دفتري», has an icon, and draws with textContent only', () => {
  assert.equal(pages.findIndex((p) => p.id === 'skills'), pages.findIndex((p) => p.id === 'journal') + 1);
  assert.ok(ICONS[pages.find((p) => p.id === 'skills').icon]);
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/skills.js', import.meta.url), 'utf8');
  assert.doesNotMatch(src, /innerHTML|insertAdjacentHTML|outerHTML/);
});
