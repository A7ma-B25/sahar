// 0.25 (CI 46451730794, ui mind): the test pipe's «emulate» re-drew the page and returned at once; the next step typed
// into the old page and the new one replaced it (the program's name was lost). The pipe now waits until the page says
// its last draw is done: a draw superseded by a newer one never counts, only the newest.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { drawTracker } from '../../src/Sahar.Settings/web/js/settle.js';

test('settle: settled only after the newest draw is done', () => {
  const d = drawTracker();
  assert.equal(d.settled(), true);            // nothing drawn yet, nothing waiting
  const a = d.begin();
  assert.equal(d.settled(), false);
  const b = d.begin();                        // a second draw starts before the first ends
  assert.equal(d.current(a), false);
  assert.equal(d.current(b), true);
  d.done(a);                                  // the old draw finishing does not settle the page
  assert.equal(d.settled(), false);
  d.done(b);
  assert.equal(d.settled(), true);
});

test('settle: the page and the pipe use it (app.js exposes it, emulate waits on it)', () => {
  const app = readFileSync(new URL('../../src/Sahar.Settings/web/js/app.js', import.meta.url), 'utf8');
  assert.match(app, /settled:\s*\(\)\s*=>\s*draws\.settled\(\)/);
  const pipe = readFileSync(new URL('../../src/Sahar.Settings/TestPipe.cs', import.meta.url), 'utf8');
  const emulate = pipe.slice(pipe.indexOf('case "emulate"'), pipe.indexOf('case "eval"'));
  assert.match(emulate, /window\.sahar\.settled\(\)/);
});
