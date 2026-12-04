// 0.32.1 her browser window's bar: Arabic and English twins, exactly the plan's strings.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { strings } from '../../src/Sahar.Settings/web/browser/bar.js';

test('bar: every ar key has an en key and back, none empty', () => {
  assert.deepEqual(Object.keys(strings.ar).sort(), Object.keys(strings.en).sort());
  for (const lang of ['ar', 'en']) for (const [k, v] of Object.entries(strings[lang])) assert.ok(v.length > 0, `${lang}.${k}`);
});

test('bar: the plan strings', () => {
  assert.equal(strings.ar.title, 'سحر عم تدوّر');
  assert.equal(strings.en.title, 'Sahar is searching');
  assert.equal(strings.ar.stop, 'وقّفي');
  assert.equal(strings.en.stop, 'Stop');
});
