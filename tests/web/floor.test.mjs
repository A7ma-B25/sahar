// The ground he walks on inside her: a flat yard, a stair, a wall, an edge. Rules only, no drawing.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { floor } from '../../src/Sahar.Settings/web/door/floor.js';

const quad = (a, b, c, d) => ({ p: [...a, ...b, ...c, ...d], i: [0, 1, 2, 0, 2, 3] });
const flat = (x0, z0, x1, z1, y) => quad([x0, y, z0], [x0, y, z1], [x1, y, z1], [x1, y, z0]);
const wall = (x, z0, z1, high) => quad([x, 0, z0], [x, high, z0], [x, high, z1], [x, 0, z1]);
const yard = () => floor([flat(-20, -20, 20, 20, 0), wall(5, -4, 4, 8), flat(-12, -12, -6, 12, 1.2), flat(-20, -12, -12, 12, 6), wall(-12, -12, 12, 6)]);
const go = (f, g, dx, dz, n) => { for (let i = 0; i < n; i++) g = f.walk(g, dx, dz) ?? g; return g; };

test('what is under him is the nearest ground he could stand on, never a wall', () => {
  const f = yard();
  assert.equal(f.under(0, 0, 3), 0); assert.equal(f.under(-15, 0, 9), 6); assert.equal(f.under(-15, 0, 3), 0); assert.equal(f.under(50, 0, 3), null); assert.equal(f.under(5, 0, 9, 1), null);
});
test('a wall stops him before it, and he slides along it', () => {
  const f = yard(), a = go(f, [0, 0, 0], 0.3, 0, 60); assert.ok(a[0] > 3 && a[0] < 4.3, `${a}`);
  const b = go(f, [0, 0, 0], 0.3, 0.3, 200); assert.ok(b[2] > 4 && b[0] > 5, `round its end: ${b}`);
});
test('he climbs a step, not a high terrace, and never walks off the edge', () => {
  const f = yard(), a = go(f, [0, 0, 0], -0.3, 0, 100); assert.ok(a[1] > 1.1 && a[0] > -13, `${a}`);
  const b = go(f, [0, 0, 10], 0, 0.3, 200); assert.ok(b[2] > 19 && b[2] <= 20, `${b}`);
});
test('he comes down in the open, looking into the place', () => {
  const f = yard(), { at, yaw } = f.land([4.5, 0, 0], [-10, 0, 0]); assert.ok(f.hit([at[0] - 3, 2, at[2]], [at[0] + 3, 2, at[2]]) === 1, `${at}`); assert.ok(Math.sin(yaw) < 0.2, `${yaw}`);
});
test('to see a thing he stands before it, on his side, and nothing is between', () => {
  const f = yard(), s = f.before([4.95, 2, 0], [-30, 20, 0]); assert.ok(s.at[0] < 0 && s.at[0] > -12, `${s.at}`); assert.ok(Math.sin(s.yaw) > 0.9);
  assert.equal(f.before([300, 2, 0], [0, 20, 0]), null);
});
test('half a million triangles are ready in a blink and asked a thousand times at once', () => {
  const p = [], i = []; for (let z = 0; z < 500; z++) for (let x = 0; x < 500; x++) { const a = p.length / 3; p.push(x / 5, 0, z / 5, x / 5, 0, z / 5 + 0.2, x / 5 + 0.2, 0, z / 5 + 0.2, x / 5 + 0.2, 0, z / 5); i.push(a, a + 1, a + 2, a, a + 2, a + 3); }
  let t = performance.now(); const f = floor([{ p: new Float32Array(p), i: new Uint32Array(i) }]), made = performance.now() - t; t = performance.now();
  let g = [50, 0, 50]; for (let k = 0; k < 1000; k++) g = f.walk(g, 0.02, 0.01) ?? g;
  const each = (performance.now() - t) / 1000; assert.ok(made < 2500 && each < 2, `${made.toFixed()} ms, ${each.toFixed(2)} ms a step`); console.log(`floor: ${made.toFixed()} ms, ${each.toFixed(3)} ms a step`);
});
test('a table is not ground, a yard is', () => {
  const f = floor([flat(-20, -20, 20, 20, 0), flat(-1, -1, 1, 1, 3)]); assert.ok(f.yard([0, 3, 0]) < 0.2); assert.equal(f.yard([8, 0, 8]), 1); assert.equal(f.any([0, 1, 0])[1], 0);
  const s = f.before([0, 3, 0], [10, 15, 10]); assert.equal(s.at[1], 0);
});
test('nobody is put inside a heap of pages: only its top is ground', () => {
  const f = floor([0, 0.4, 0.8, 1.2, 1.6].map((y) => flat(-20, -20, 20, 20, y))); let n = 0.1; const dice = () => (n = (n + 0.618034) % 1);
  for (let i = 0; i < 40; i++) assert.ok(Math.abs(f.some([0, 0.5, 0], 15, dice)[1] - 1.6) < 1e-5); assert.ok(Math.abs(f.any([0, 0, 0])[1] - 1.6) < 1e-5);
});
test('he does not creep in under a low terrace, and whoever is under it may come out', () => {
  const f = floor([flat(-20, -20, 20, 20, 0), flat(5, -20, 20, 20, 2.8)]), a = go(f, [0, 0, 0], 0.3, 0, 60); assert.ok(a[0] < 5.05, `${a}`);
  const b = go(f, [10, 0, 0], -0.3, 0, 60); assert.ok(b[0] < 3, `${b}`); const high = floor([flat(-20, -20, 20, 20, 0), flat(5, -20, 20, 20, 4)]); assert.ok(go(high, [0, 0, 0], 0.3, 0, 40)[0] > 9);
});
