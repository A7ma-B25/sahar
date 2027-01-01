// Inside her: going round a place, to another island and on foot, and what she does meanwhile. Rules only, no drawing.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { TO } from '../../src/Sahar.Settings/web/door/logic.js';
import { TALL, angles, arrival, around, bend, bounds, rig } from '../../src/Sahar.Settings/web/door/travel.js';
import { choose, hidden, likes, live } from '../../src/Sahar.Settings/web/door/free.js';

const raw = JSON.parse(readFileSync(new URL('../../src/Sahar.Settings/web/door/places.json', import.meta.url), 'utf8'));
const places = Object.fromEntries(Object.entries(raw).map(([id, p]) => [id, { id, ...p }]));
const gap = (a, b) => Math.hypot(...a.map((v, i) => v - b[i]));
const run = (r, seconds, seen = () => {}) => { let s; for (let i = 0; i < seconds * 30; i++) { s = r.step(1 / 30); seen(s); } return s; };

test('angles and places are one and the same thing, both ways', () => {
  const at = [5, -20, 8], pos = [40, 10, -60], a = angles(pos, at);
  assert.ok(gap(around(at, a), pos) < 1e-9);
});

test('he takes over where the film leaves him: nothing jumps', () => {
  const r = rig(places), s = r.step(0);
  assert.ok(gap(s.pos, TO.pos) < 0.5 && gap(s.look, TO.look) < 0.5, `${s.pos} ${s.look}`);
});

test('to every island and back: smooth, never through the middle, and he arrives where its picture was taken from', () => {
  for (const id of Object.keys(places).filter((n) => places[n].uv)) {
    const r = rig(places); let was = r.step(0);
    assert.equal(r.go(id, was.pos), true);
    assert.equal(r.go('palace', was.pos), false, 'not turned round in the air');
    const s = run(r, 6, (n) => { assert.ok(gap(n.pos, was.pos) < 9, `${id}: a jump of ${gap(n.pos, was.pos)}`); was = n; });
    assert.equal(r.mode, 'round');
    const p = places[id], want = angles([39, -70, 174], p.at), got = angles(s.pos, p.at);
    assert.ok(Math.abs(got.turn - want.turn) < 0.01 && Math.abs(got.rise - want.rise) < 0.01, id);
    assert.ok(got.near >= bounds(p).min && got.near <= bounds(p).max);
  }
});

test('still coming closer to her palace, he may already choose an island', () => {
  const r = rig(places); r.seed([46, -80, 236], [-6, 20, -40]); const s = run(r, 0.3);
  assert.equal(r.go('fun', s.pos), true); run(r, 6); assert.equal(r.id, 'fun');
});

test('no flight is a straight line', () => {
  const a = [0, 0, 0], b = [100, 60, 0], m = bend(a, b, 0.5);
  assert.ok(gap(m, [50, 30, 0]) > 8);
});

test('once the island lives he rises to see its ground, unless he has taken the view himself', () => {
  const r = rig(places); r.go('research', r.step(0).pos); run(r, 6); r.lift(); const s = run(r, 5);
  assert.ok(angles(s.pos, places.research.at).rise > 0.4);
  const q = rig(places); q.go('research', q.step(0).pos); run(q, 6); q.drag(0.1, 0); const before = angles(run(q, 2).pos, places.research.at).rise; q.lift();
  assert.ok(Math.abs(angles(run(q, 3).pos, places.research.at).rise - before) < 0.01);
});

test('the wheel stays between near and far', () => {
  const r = rig(places); for (let i = 0; i < 80; i++) r.wheel(-300);
  assert.ok(angles(run(r, 4).pos, places.palace.at).near >= bounds(places.palace).min - 0.1);
  for (let i = 0; i < 80; i++) r.wheel(300);
  assert.ok(gap(run(r, 4).pos, [0, 0, 0]) < 320);
});

test('on foot his eye stands above the ground, he looks round, and one step back lifts him off', () => {
  const r = rig(places), s0 = r.step(0); r.walk([10, -110, 50], s0.pos); const s = run(r, 5);
  assert.deepEqual(s.pos.map((v) => +v.toFixed(3)), [10, -110 + TALL, 50]);
  r.drag(0.2, 0); const t = run(r, 1); assert.ok(gap(t.pos, s.pos) < 1e-6 && gap(t.look, s.look) > 3);
  assert.equal(r.wheel(-100), false); assert.equal(r.wheel(100), true);
  assert.equal(r.go('palace', t.pos), true); run(r, 6); assert.equal(r.mode, 'round');
});

test('into her hall he walks at once, and out of it he stands before her palace again', () => {
  const r = rig(places); run(r, 1); r.enter('hall', [0, -106.5, 27.6], [0, -106.5, 21.5], [0, -99.4, 8]);
  const a = r.step(0); assert.equal(r.id, 'hall'); assert.ok(gap(a.pos, [0, -106.5 + TALL, 27.6]) < 0.01);
  const b = run(r, 4); assert.ok(gap(b.pos, [0, -106.5 + TALL, 21.5]) < 0.01);
  r.leave('palace', [6, -92, 51]); const c = r.step(0); assert.ok(gap(c.pos, [6, -92, 51]) < 0.5, `${c.pos}`);
  run(r, 8); assert.equal(r.id, 'palace'); assert.equal(r.mode, 'round');
});

test('what she does comes from what is true of her: working, sad, late, happy', () => {
  assert.deepEqual(Object.keys(likes({ busy: true, mood: 'happy' })), ['work']);
  assert.ok(likes({ mood: 'cold' }).away > 0 && !likes({ mood: 'cold' }).near && !likes({ mood: 'cold' }).play);
  assert.ok(likes({ mood: 'calm', hour: 2 }).nap > (likes({ mood: 'calm', hour: 14 }).nap ?? 0));
  assert.ok(likes({ mood: 'happy' }).play > likes({ mood: 'calm' }).play);
  let last = null; for (let i = 0; i < 300; i++) { const c = choose({ mood: 'calm' }, last, (i * 0.618) % 1); assert.notEqual(c, last); last = c; }
});

test('she has her own evening: she goes about, does not stand in the middle of his view, and comes when called', () => {
  let n = 0; const dice = () => (n = (n + 0.618034) % 1), h = live([29, -92, 52], dice), eye = TO.pos, look = TO.look, p = { ...places.palace, floor: -108 };
  const did = new Set(); let middle = 0, frames = 0, was = h.at;
  const f = look.map((v, i) => v - eye[i]), L = Math.hypot(...f);
  for (let i = 0; i < 300 * 30; i++) {
    const s = h.step(1 / 30, { place: p, eye, look, state: { mood: 'happy', hour: 14 } }); did.add(s.what); frames++;
    assert.ok(gap(s.at, was) < 3, `a jump of ${gap(s.at, was)}`); was = s.at;
    const d = s.at.map((v, k) => v - eye[k]), D = Math.hypot(...d), cos = d.reduce((q, v, k) => q + v * f[k], 0) / (D * L);
    if (D < 60 && cos > 0.985) middle++;
  }
  assert.ok(did.size >= 5, [...did].join()); assert.ok(middle / frames < 0.03, `in his way ${((100 * middle) / frames).toFixed(1)}%`);
  h.call(); let s; for (let i = 0; i < 9 * 30; i++) s = h.step(1 / 30, { place: p, eye, look, state: {} });
  assert.equal(s.what, 'near'); assert.ok(gap(s.at, eye) < 85);
});

test('behind the tower she is hidden, before it she is not', () => {
  const wall = [[0, 0, 10, -5, 40]];
  assert.equal(hidden([0, 5, 100], [0, 5, -50], wall), true);
  assert.equal(hidden([0, 5, 100], [0, 5, 40], wall), false);
  assert.equal(hidden([0, 5, 100], [40, 5, -50], wall), false);
});
