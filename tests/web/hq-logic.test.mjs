// 2أ «المقر» (docs/superpowers/specs/2026-12-24-sahar-live-island-design.md): the island's rules without drawing — who stands
// where, the pace, when the live picture gives up, the flights, the boat, and words that never cover each other.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  asked, busy, perSecond, spot, lit, nowKey, wordKey, frameTime, meter, ratioFor, flight, flightAt, turnTo, boatAt, spread, moveOf,
} from '../../src/Sahar.Settings/web/hq/logic.js';

const who = (state, doing = null) => ({ id: 2, name: 'المؤرّخ', state, doing });
const run = (state) => ({ run: { id: 'aaaaaaaaaaaa', q: 'سؤال', state } });

test('honest places: at the desk only while he has a job; the lamp only while he really works', () => {
  assert.deepEqual(['rest', 'wait', 'work', 'done'].map((s) => spot(who(s))), ['rest', 'desk', 'desk', 'desk']);
  assert.deepEqual(['rest', 'wait', 'work', 'done'].map((s) => lit(who(s))), [false, false, true, false]);
  assert.equal(spot(undefined), 'rest');           // no news of him: he rests, nothing is made up
  assert.equal(spot(who('something new')), 'rest');
  assert.equal(lit(undefined), false);
});

test('words: one for what he does, «ناطر دورو» while he waits, none above one who rests or is done', () => {
  assert.equal(wordKey(who('work', 'search')), 'hqDo_search');
  assert.equal(wordKey(who('work', 'write')), 'hqDo_write');
  assert.equal(wordKey(who('work')), 'hqDo_work');                 // works, the step is not known: said plainly
  assert.equal(wordKey(who('work', 'dance')), 'hqDo_work');
  assert.equal(wordKey(who('wait')), 'hqSt_wait');
  assert.equal(wordKey(who('rest')), null);
  assert.equal(wordKey(who('done')), null);
  assert.equal(nowKey(who('done')), 'hqSt_done');                  // his card still says it
  assert.equal(nowKey(who('rest', 'read')), 'hqSt_rest');          // a step left over from before never shows
  assert.equal(nowKey(undefined), 'hqSt_rest');
});

test('pace: 30 a second, 20 while someone really works; a request that waits (for tomorrow, for Hermes) moves nothing', () => {
  const at = (state, ...staff) => ({ mind: true, ...run(state), staff: staff.map((s) => who(s)) });
  assert.equal(busy(at('working', 'rest', 'work')), true);
  assert.equal(perSecond(at('working', 'rest', 'work')), 20);
  assert.equal(perSecond(at('working', 'wait', 'rest')), 30);      // the request is open, nobody is on it
  assert.equal(perSecond(at('done', 'done')), 30);
  assert.equal(perSecond({ ...at('working', 'work'), mind: false }), 30);
  assert.equal(perSecond({ staff: [], run: null }), 30);
  assert.equal(perSecond(null), 30);
});

test('his question shows while the request is open, waiting too; not once it is over, and not while her mind sleeps', () => {
  for (const s of ['planning', 'working', 'composing']) assert.equal(asked({ mind: true, staff: [], ...run(s) }), 'سؤال', s);
  for (const s of ['done', 'failed', 'stopped']) assert.equal(asked({ mind: true, staff: [], ...run(s) }), null, s);
  assert.equal(asked({ mind: false, ...run('working') }), null);   // the last request stays in the news while her mind sleeps
  assert.equal(asked({ mind: true, run: null }), null);
  assert.equal(asked(null), null);
});

test('frame time: a frame on time counts its own work, a late one the whole wait', () => {
  assert.equal(frameTime(33.4, 33.3, 6), 6);
  assert.equal(frameTime(49.9, 33.3, 6), 6);     // one missed beat of the screen is not a tired computer
  assert.equal(frameTime(66.7, 33.3, 6), 66.7);
  assert.equal(frameTime(50.2, 50, 6), 6);       // 20 a second is the wanted pace then, not a slow one
  assert.equal(frameTime(100, 50, 6), 100);
  assert.equal(frameTime(30, 33.3, 80), 80);
});

test('the meter: gives up when 95% is over 50 ms for ten seconds in a row; a hiccup, a short bad spell or a hidden page does not', () => {
  const go = (ms, seconds, m = meter(), from = 0) => {
    let now = from, gave = null;
    while (now < from + seconds * 1000) { now += Math.max(33, ms); m.add(now, ms); if (gave === null && m.slow()) gave = now - from; }
    return { m, now, gave };
  };
  assert.equal(go(8, 60).gave, null);
  assert.equal(go(8, 60).m.p95(), 8);
  const bad = go(70, 30);
  assert.ok(bad.gave >= 10000 && bad.gave < 11500, `gave up after ${bad.gave} ms`);
  assert.equal(bad.m.p95(), 70);
  assert.equal(go(50, 30).gave, null);           // «فوق 50», not at it
  assert.ok(go(1500, 40).gave <= 20000);         // slower than a frame a second gives up too

  const m = meter();
  let { now } = go(8, 20, m);
  m.add(now += 900, 900);                        // one long stall
  assert.equal(m.slow(), false);
  for (let i = 0; i < 6; i++) { let r = go(70, 5, m, now); assert.equal(r.gave, null, 'five bad seconds'); r = go(8, 3, m, r.now); now = r.now; }

  const hidden = meter();
  go(70, 9, hidden);
  hidden.rest();                                 // minimised for an hour, then back
  assert.equal(go(70, 9, hidden, 3600000).gave, null);
  assert.ok(hidden.frames() > 200);              // the count is of the whole visit
});

test('sharp enough and no more: 1.5 at most, and never more than 1.25 million points', () => {
  assert.equal(ratioFor(680, 440, 1), 1);
  assert.equal(ratioFor(680, 440, 1.25), 1.25);
  assert.equal(ratioFor(680, 440, 3), 1.5);
  for (const [w, h] of [[1180, 760], [3000, 1600]]) assert.ok(ratioFor(w, h, 2) ** 2 * w * h <= 1.25e6 + 1, `${w}x${h}`);
  assert.ok(ratioFor(1180, 760, 2) > 1.15);       // the widest stage is still sharper than its own points
  assert.ok(Number.isFinite(ratioFor(0, 0, undefined)));
});

test('a flight: starts here, ends there, rises between, and is neither a jump nor endless', () => {
  const a = [0, 1, 0], b = [6, 2, 8];
  const f = flight(a, b);
  assert.deepEqual(flightAt(a, b, 0), a);
  assert.deepEqual(flightAt(a, b, 1).map((v) => +v.toFixed(9)), b);
  assert.ok(flightAt(a, b, 0.5)[1] > 1.5 + 0.5, 'no arc');
  assert.ok(f >= 2 && f <= 7, `${f} s`);
  assert.ok(flight(a, [0.3, 1, 0]) >= 1.5);
  assert.ok(flight(a, [500, 1, 0]) <= 7);
  let last = 0;                                  // always onward
  for (let k = 0; k <= 1; k += 0.05) { const x = flightAt(a, b, k)[0]; assert.ok(x >= last); last = x; }
});

test('turning takes the short way round', () => {
  assert.ok(Math.abs(turnTo(0.1, Math.PI * 2 - 0.1, 0.5)) < 1e-9);
  assert.equal(turnTo(1, 2, 0), 1);
  assert.ok(Math.abs(turnTo(1, 2, 1) - 2) < 1e-9);
});

test('the boat passes once in a while, never twice at once', () => {
  const b = { seconds: 24, every: 90 };
  assert.equal(boatAt(0, b), null);
  const seen = []; for (let t = 0; t < 400; t++) seen.push(boatAt(t, b));
  const passes = seen.filter((k, i) => k !== null && seen[i - 1] === null).length;
  assert.equal(passes, 5);                       // 8, 98, 188, 278 and 368 s
  assert.equal(seen.filter((k) => k !== null).length, 5 * 24);
  assert.ok(seen.every((k) => k === null || (k >= 0 && k < 1)));
});

test('words never cover each other; the first given (the nearest to the eye) keeps its place, one that is alone does not move', () => {
  const boxes = [{ x: 100, y: 100, w: 60, h: 24 }, { x: 120, y: 104, w: 60, h: 24 }, { x: 110, y: 90, w: 60, h: 24 }, { x: 400, y: 100, w: 60, h: 24 }];
  spread(boxes);
  for (const p of boxes) for (const q of boxes) if (p !== q)
    assert.ok(Math.abs(p.x - q.x) >= (p.w + q.w) / 2 || Math.abs(p.y - q.y) >= 24, JSON.stringify([p, q]));
  assert.equal(boxes[0].y, 100);
  assert.equal(boxes[3].y, 100);
});

test('the small movement follows what he does, stays small, and no two move as one', () => {
  const span = (s) => { let lo = 9, hi = -9; for (let t = 0; t < 60; t += 0.1) { const y = moveOf(s, t).yaw; lo = Math.min(lo, y); hi = Math.max(hi, y); } return hi - lo; };
  assert.ok(span(who('work', 'search')) > span(who('work', 'read')) * 2, 'searching looks around more than reading');
  for (const d of ['plan', 'search', 'read', 'check', 'write', null]) for (let t = 0; t < 60; t += 0.5) {
    const m = moveOf(who('work', d), t);
    assert.ok(Math.abs(m.yaw) <= 0.6 && Math.abs(m.tilt) <= 0.2 && Math.abs(m.rise) <= 0.08, `${d} at ${t}`);
  }
  assert.notEqual(moveOf({ ...who('rest'), id: 1 }, 3).yaw, moveOf({ ...who('rest'), id: 2 }, 3).yaw);
});
