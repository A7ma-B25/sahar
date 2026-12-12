// Audit 2026-12-12: the page waited 10 s for every answer, while the host may take longer (the engine answers within 12 s,
// erasing waits for her to quit and start again, the location asks Windows first): the page said «ما زبط» for what happened.
import test from 'node:test';
import assert from 'node:assert/strict';
import { waitFor } from '../../src/Sahar.Settings/web/js/bridge.js';

const ENGINE_ANSWER_MS = 12000;   // EngineLink.Answer

test('every request outwaits the engine’s own answer time', () => {
  for (const type of ['get', 'set', 'city', 'mind-models', 'anything']) assert.ok(waitFor(type) > ENGINE_ANSWER_MS, type);
});

test('the long ones wait as long as the host does', () => {
  assert.ok(waitFor('erase') >= 60000);      // 12 s call + 15 s to quit + 2 × 10 s to come back
  assert.ok(waitFor('locate') >= 25000);     // Windows' 10 s, then her city search
  assert.ok(waitFor('mind-forget') >= 25000);
});
