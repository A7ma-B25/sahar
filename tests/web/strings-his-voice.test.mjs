// Audit 2026-12-12: what he presses to pick a file is written to him in the masculine base form (address.js turns it
// feminine for a woman); a feminine «اختاري» written in the strings was wrong for him.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (name) => readFileSync(new URL(`../../src/Sahar.Settings/web/js/strings/${name}`, import.meta.url), 'utf8');

test('his file pickers are in the base form', () => {
  for (const name of ['mind-memory.js', 'mind-runtime.js']) assert.ok(!read(name).includes('اختاري'), name);
});
