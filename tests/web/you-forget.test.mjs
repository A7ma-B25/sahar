// 0.26 «انسي كل شي» (owner 30/11): the dialog keeps its words and adds one plain line — her diary goes with it.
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
const texts = (roots) => roots.flatMap((r) => [...walk(r)]).map((e) => e.textContent || e.attrs?.text || '').join('\n');

test('forget: the old words stay, and one plain line says the diary goes too', async () => {
  assert.equal(strings.ar.youForgetConfirm, 'رح انسى كل شي فهمته عنك. ما في رجعة.');
  assert.equal(strings.en.youForgetConfirm, 'I’ll forget everything I understood about you. There’s no undo.');
  assert.equal(strings.ar.youForgetDiary, 'ودفتري كمان بيروح معو.');
  assert.equal(strings.en.youForgetDiary, 'My diary goes with it too.');
  assert.equal(strings.ar.youForgetWork, 'وتذكيراتي وأبحاثي كمان.');
  assert.equal(strings.en.youForgetWork, 'My reminders and research too.');
  const tx = (k) => strings.ar[k] ?? k;
  const roots = (await page.render({ S: { value: {} }, tx, set: async () => ({ ok: true }), ask: async () => ({ ok: false }), render: () => {} })).filter(Boolean);
  const ask = byId(roots, 'forget-ask');
  assert.ok(ask, 'the forget button');
  ask.fire('click');
  const all = texts(roots);
  assert.match(all, /رح انسى كل شي فهمته عنك/);
  assert.match(all, /ودفتري كمان بيروح معو/);
  assert.ok(byId(roots, 'forget-work'), 'the reminders and research line');   // 0.32 (owner decision 4)
  assert.match(all, /وتذكيراتي وأبحاثي كمان/);
});
