// The people of an island: they go about it, call on each other, greet him, and never leave the ground. Rules only, no drawing.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { floor } from '../../src/Sahar.Settings/web/door/floor.js';
import { NEAR, crowd, falling } from '../../src/Sahar.Settings/web/door/life.js';

const yard = () => floor([{ p: [-30, 0, -30, -30, 0, 30, 30, 0, 30, 30, 0, -30], i: [0, 1, 2, 0, 2, 3] }, { p: [0, 0, -6, 0, 9, -6, 0, 9, 6, 0, 0, 6], i: [0, 1, 2, 0, 2, 3] }]);
const dice = (n = 0.3) => () => (n = (n + 0.618034) % 1);
const people = () => [[-12, 0, 4], [-6, 0, -9], [10, 0, 8], [14, 0, -6]].map((at, i) => ({ id: i + 1, at, yaw: 0 }));

test('left to themselves they walk, rest, look about and call on each other, always on the ground and never through the wall', () => {
  const c = crowd(people(), dice()), feet = yard(), did = new Set(); let moved = 0;
  for (let i = 0; i < 240 * 30; i++) {
    const was = c.all.map((p) => p.at); c.step(1 / 30, { feet, eye: [0, 90, 0] });
    c.all.forEach((p, k) => { did.add(p.what); const d = Math.hypot(p.at[0] - was[k][0], p.at[2] - was[k][2]); assert.ok(d < 0.2); moved += +(d > 0); assert.equal(p.at[1], 0); if (Math.abs(p.at[2]) < 6) assert.ok(Math.sign(p.at[0]) === Math.sign(was[k][0]), 'through the wall'); });
  }
  for (const w of ['walk', 'rest', 'gaze', 'visit']) assert.ok(did.has(w), w);
  const share = moved / (240 * 30 * 4); assert.ok(share > 0.15 && share < 0.8, `${share}`);
});
test('whoever he comes near turns to him and greets him once', () => {
  const c = crowd(people(), dice()), feet = yard(), eye = [-12, 2, 4 + NEAR * 0.5]; let bows = 0, was = 0;
  for (let i = 0; i < 300; i++) { c.step(1 / 30, { feet, eye }); const b = c.all[0].bow; if (b > 0 && was === 0) bows++; was = b; }
  assert.equal(bows, 1);
});
test('no ground yet: they wait where they are', () => { const c = crowd(people(), dice()); for (let i = 0; i < 300; i++) c.step(1 / 30, { feet: null, eye: null }); assert.deepEqual(c.all.map((p) => p.at), people().map((p) => p.at)); });
test('now and then a star falls over the place, and everyone stands and follows it', () => {
  const f = falling(dice()), p = { at: [0, 0, 0], w: 80 }, c = crowd(people(), dice()), feet = yard(); let seen = 0, falls = 0, was = null;
  for (let i = 0; i < 150 * 30; i++) {
    const s = f.step(1 / 30, p); if (s && !was) falls++; if (s) { seen++; assert.ok(Math.hypot(...s.at) < 110 && s.at[1] > 10 && s.bright <= 1); if (was) assert.ok(Math.hypot(...s.at.map((v, k) => v - was.at[k])) < 3); } was = s;
    const at = c.all.map((q) => q.at); c.step(1 / 30, { feet, eye: null, wow: s?.at ?? null }); if (s) assert.deepEqual(c.all.map((q) => q.at), at);
  }
  assert.ok(falls >= 2 && falls <= 5, `${falls}`); assert.ok(seen / (150 * 30) < 0.15);
});
