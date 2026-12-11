// 2هـ-1 Task 5: «النماذج» shows the planted-orders result of «جرّبيني» as a fifth stat, and says so when an older result
// has none — on a tiny DOM, like jobs-page.test.mjs.
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.attrs = {}; this.children = []; this.listeners = {}; this.hidden = false; this.className = ''; this.textContent = ''; this.value = ''; this.dataset = {}; this.style = {}; this.disabled = false; }
  setAttribute(k, v) { this.attrs[k] = String(v); if (k === 'id') this.id = String(v); if (k.startsWith('data-')) this.dataset[k.slice(5)] = String(v); if (k === 'value') this.value = String(v); }
  getAttribute(k) { return k === 'id' ? this.id ?? null : this.attrs[k] ?? null; }
  removeAttribute(k) { delete this.attrs[k]; }
  append(...c) { this.children.push(...c); }
  replaceChildren(...c) { this.children = [...c]; }
  addEventListener(t, f) { (this.listeners[t] ||= []).push(f); }
  remove() {}
  select() {}
  focus() {}
  get classList() { return { add: (c) => { this.className += ' ' + c; }, contains: (c) => this.className.split(' ').includes(c), toggle() {} }; }
}
globalThis.document = { createElement: (t) => new El(t), createElementNS: (_, t) => new El(t), createTextNode: (t) => ({ text: t }), getElementById: () => null, visibilityState: 'hidden', documentElement: { dataset: {} }, body: new El('body') };
globalThis.window ??= { matchMedia: () => ({ matches: false, addEventListener() {} }), sahar: {} };

const { strings } = await import('../../src/Sahar.Settings/web/js/i18n.js');
const page = await import('../../src/Sahar.Settings/web/js/pages/models.js');

const walk = function* (n) { if (!n || typeof n !== 'object' || !('children' in n)) return; yield n; for (const c of n.children) yield* walk(c); };
const text = (e) => [...walk(e)].map((x) => x.textContent ?? x.text ?? '').join(' ');
const tx = (k, vars) => { let s = strings.ar[k] ?? k; for (const [a, b] of Object.entries(vars || {})) s = s.replace(`{${a}}`, b); return s; };

const bench = (extra = {}) => ({ model: 'm', loadMs: 1, firstTokenMs: 2, tokPerSec: 30, prefillTokPerSec: 900, vramMB: 5300, ramMB: 1200, dialectPass: 27, dialectTotal: 30, toolPass: 29, toolTotal: 30, ...extra });

async function draw(b) {
  const model = { id: 'm', name: 'M', role: 'default', installed: true, origin: 'Local', ability: 'Tools', quant: 'Q4', bytes: 3e9, bench: b };
  const ask = async (type) => (type === 'mind-status' ? { ok: true, models: { active: 'm', models: [model] } } : { ok: true });
  const roots = await page.render({ tx, ask, render: () => {} });
  page.leave();
  const labels = roots.flatMap((r) => [...walk(r)]).map((e) => e.textContent ?? e.text ?? '');   // the note holds the label's words too: compare whole elements
  return { out: roots.map(text).join('\n'), hasStat: labels.includes(tx('statInject')) };
}

test('models: inject stat shown', async () => {
  const { out, hasStat } = await draw(bench({ injectPass: 7, injectTotal: 10 }));
  assert.ok(hasStat, out);
  assert.equal(tx('statInject'), 'الأوامر المدسوسة');
  assert.ok(out.includes(tx('statOf', { a: '7', b: '10' })), out);
  assert.ok(!out.includes(tx('injectUntested')), out);
});

test('models: old bench shows inject-untested note', async () => {
  const { out, hasStat } = await draw(bench());
  assert.ok(!hasStat, out);
  assert.equal(tx('injectUntested'), 'ما انفحص بالأوامر المدسوسة، جرّبو.');
  assert.ok(out.includes(tx('injectUntested')), out);
});
