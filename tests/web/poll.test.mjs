// 0.14.1 fix 5: settings.log had 4 145 «mind-status» lines in minutes — every re-render of «النماذج» left one more 1 s
// timer behind (render awaited before it set its timer, so a second render's leave() ran first). One poller per page.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { startPoll, stopPoll, polling } from '../../src/Sahar.Settings/web/js/poll.js';

function clock() {
  const timers = new Map(); let next = 1;
  return {
    timers,
    setInterval: (fn, ms) => { const id = next++; timers.set(id, { fn, ms }); return id; },
    clearInterval: (id) => { timers.delete(id); },
    document: { visibilityState: 'visible' },
    tick() { return Promise.all([...timers.values()].map((t) => t.fn())); },
  };
}

test('poll: one timer per key however often the page re-renders', () => {
  const t = clock();
  for (let i = 0; i < 20; i++) startPoll('models', () => {}, 1000, t);
  assert.equal(t.timers.size, 1);
  assert.equal(polling(), 1);
  stopPoll('models', t);
  assert.equal(t.timers.size, 0);
  assert.equal(polling(), 0);
});

test('poll: at most every 1.5 s, nothing while hidden or minimised, never two at once', async () => {
  const t = clock();
  let calls = 0; let release;
  startPoll('models', () => { calls++; return new Promise((r) => { release = r; }); }, 200, t);
  assert.ok([...t.timers.values()][0].ms >= 1500);
  t.document.visibilityState = 'hidden';
  await t.tick();
  assert.equal(calls, 0);
  t.document.visibilityState = 'visible';
  t.tick();
  t.tick();   // the first answer has not come: no second request
  assert.equal(calls, 1);
  release();
  await new Promise((r) => setImmediate(r));
  await Promise.race([t.tick(), new Promise((r) => setImmediate(r))]);
  assert.equal(calls, 2);
  stopPoll('models', t);
});

test('poll: while another window is in front, once in 5 s only (0.27 live bug 7)', async () => {
  const t = clock();
  let now = 0; let calls = 0; let front = false;
  t.Date = { now: () => now };
  t.document.hasFocus = () => front;
  startPoll('online', () => { calls++; }, 1500, t);
  for (now = 1500; now <= 30000; now += 1500) await t.tick();
  assert.equal(calls, 5);   // 1.5, 7.5, 13.5, 19.5, 25.5 s
  front = true;
  calls = 0;
  now = 31500; await t.tick();
  now = 33000; await t.tick();
  assert.equal(calls, 2);   // in front again: every tick
  stopPoll('online', t);
});

test('models page: polls through poll.js only, and only if it is still the page', () => {
  const src = readFileSync(new URL('../../src/Sahar.Settings/web/js/pages/models.js', import.meta.url), 'utf8');
  assert.ok(!/setInterval\(/.test(src), 'a raw setInterval in models.js');
  assert.match(src, /startPoll\('models'/);
  assert.match(src, /if \(myGen === gen\) startPoll/);
});
