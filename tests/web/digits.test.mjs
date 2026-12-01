import { test } from 'node:test';
import assert from 'node:assert/strict';
import { shown, cells } from '../../src/Sahar.Settings/web/js/digits.js';

test('digits: shown("\u0664:\u0665\u0662") = «4:52»', () => assert.equal(shown('\u0664:\u0665\u0662'), '4:52'));
test('digits: shown of two Indic digits is "12"', () => assert.equal(shown('\u0661\u0662'), '12'));
test('digits: other characters stay, Latin stays', () => assert.equal(shown('بعد 42:10 · 0.12.0 \u06F2\u06F5'), 'بعد 42:10 · 0.12.0 25'));

// A tiny DOM stand-in: cells() uses only createElement / createTextNode / append / replaceChildren.
function fakeDoc() {
  const node = (tag) => ({ tag, children: [], className: '', textContent: '', append(...c) { this.children.push(...c); }, replaceChildren(...c) { this.children = c; } });
  return { createElement: (tag) => node(tag), createTextNode: (text) => ({ text }) };
}

test('digits: cells wraps each digit in a .d span', () => {
  const doc = fakeDoc();
  const el = doc.createElement('span');
  el.ownerDocument = doc;
  cells(el, '\u0664:\u0665\u0662');
  const kinds = el.children.map((c) => (c.tag ? `${c.tag}.${c.className}:${c.textContent}` : `#${c.text}`));
  assert.deepEqual(kinds, ['span.d:\u0664', '#:', 'span.d:\u0665', 'span.d:\u0662']);
});

test('digits: shown maps the Arabic percent sign and decimal separator', () => assert.equal(shown('\u0664\u066B\u0669\u0668 \u0664\u0662\u066A'), '4.98 42%'));
