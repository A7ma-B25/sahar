// Inside her: going round a place, to another island and on foot, and what she does meanwhile. Rules only, no drawing.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { TO } from '../../src/Sahar.Settings/web/door/logic.js';
import { NAMES, TALL, angles, arrival, around, bend, bounds, rig } from '../../src/Sahar.Settings/web/door/travel.js';
import { floor } from '../../src/Sahar.Settings/web/door/floor.js';
import { beside, choose, hidden, likes, live, spring } from '../../src/Sahar.Settings/web/door/free.js';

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

test('once an island lives he comes to where its own picture was taken from, unless he has taken the view himself', () => {
  for (const id of Object.keys(places).filter((n) => places[n].uv)) {
    const r = rig(places), w = places[id].view; r.go(id, r.step(0).pos); run(r, 6); r.lift(); let was = r.step(0); const s = run(r, 8, (n) => { assert.ok(gap(n.pos, was.pos) < 6, id); was = n; }), a = angles(s.pos, s.look);
    assert.ok(Math.abs(Math.sin((a.turn - w.turn) / 2)) < 0.02 && Math.abs(a.rise - w.rise) < 0.02, `${id} ${JSON.stringify(a)}`);
  }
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

const yard = { walk: (g, dx, dz) => (Math.hypot(g[0] + dx, g[2] + dz) > 200 ? null : [g[0] + dx, g[1], g[2] + dz]) };
const onFoot = () => { const r = rig(places), s = r.step(0); r.walk([10, -110, 50], s.pos, { yaw: 0 }); for (let i = 0; i < 120; i++) r.step(1 / 30, yard); return r; };
test('a key held down walks him on, where he looks, and he stops when he lets go', () => {
  const r = onFoot(); r.hold({ on: 1 }); let s; for (let i = 0; i < 60; i++) s = r.step(1 / 30, yard);
  assert.ok(Math.abs(s.pos[0] - 10) < 1 && s.pos[2] < 36 && s.pos[2] > 28, `${s.pos}`); assert.ok(Math.abs(s.pos[1] + 110 - TALL) < 1e-6);
  r.hold({ on: 0 }); const a = r.step(1 / 30, yard); let b; for (let i = 0; i < 30; i++) b = r.step(1 / 30, yard); assert.ok(gap(a.pos, b.pos) < 1e-6);
  r.hold({ turn: 1 }); for (let i = 0; i < 30; i++) b = r.step(1 / 30, yard); assert.ok(b.look[0] > b.pos[0] + 5, 'turned to the right');
  r.hold({ turn: 0, on: 1 }); const c = b.pos[0]; for (let i = 0; i < 30; i++) b = r.step(1 / 30, yard); assert.ok(b.pos[0] > c + 4, 'and walks there');
});
test('he lands looking where it is good to look, the short way round', () => {
  const r = rig(places), s0 = r.step(0); r.walk([10, -110, 50], s0.pos, { yaw: 2.5 }); const s = run(r, 5); assert.ok(Math.abs(Math.atan2(s.look[0] - s.pos[0], -(s.look[2] - s.pos[2])) - 2.5) < 0.02);
});
test('in the air the same keys bring him nearer and round', () => {
  const r = rig(places); r.go('shop', r.step(0).pos); const a = angles(run(r, 6).pos, places.shop.at); r.hold({ on: 1 }); run(r, 1); r.hold({ on: 0, turn: 1 }); const b = angles(run(r, 1).pos, places.shop.at);
  assert.ok(b.near < a.near * 0.7 && Math.abs(b.turn - a.turn) > 0.3);
});
test('the wheel goes to what he points at, and back to the whole place', () => {
  const r = rig(places); r.go('shop', r.step(0).pos); run(r, 6); const at = places.shop.at, p = [at[0] + 20, at[1], at[2] + 10];
  for (let i = 0; i < 20; i++) r.wheel(-120, p); let s = run(r, 3); assert.ok(gap(s.look, p) < 4 && gap(s.pos, p) < 14, `${gap(s.look, p)} ${gap(s.pos, p)}`);
  for (let i = 0; i < 40; i++) r.wheel(120, p); s = run(r, 4); assert.ok(gap(s.look, at) < 1, `${s.look}`);
});
test('every island has its name', () => { for (const id of Object.keys(places).filter((n) => places[n].uv)) assert.ok(NAMES[id], id); });
test('a key still held while he comes down does not leave him in the air', () => {
  const r = rig(places), s0 = r.step(0); r.hold({ on: 1 }); r.walk([10, -110, 50], s0.pos, { yaw: 0 }); let s; for (let i = 0; i < 150; i++) s = r.step(1 / 30, yard);
  assert.ok(Math.abs(s.pos[1] + 110 - TALL) < 0.01 && s.pos[2] < 45, `${s.pos}`);
});

test('on an island she lives on its ground: she walks, calls on its people, and is never left in the air', () => {
  const big = floor([{ p: [-40, 0, -40, -40, 0, 40, 40, 0, 40, 40, 0, -40], i: [0, 1, 2, 0, 2, 3] }, { p: [0, 0, -9, 0, 12, -9, 0, 12, 9, 0, 0, 9], i: [0, 1, 2, 0, 2, 3] }]);
  let n = 7; const dice = () => { n = (n * 48271) % 2147483647; return n / 2147483647; }, h = live([0, 30, 60], dice), folk = [{ at: [-14, 0, 5] }, { at: [16, 0, -8] }], place = { at: [0, 0, 0], w: 80, h: 30, floor: 0 }, did = new Map(); let was = h.at, ground = 0, all = 0;
  for (let i = 0; i < 400 * 30; i++) {
    const s = h.step(1 / 30, { place, eye: [0, 40, 70], look: [0, 0, 0], feet: big, folk, state: { mood: 'happy', hour: 14 } }); did.set(s.what, (did.get(s.what) ?? 0) + 1);
    assert.ok(gap(s.at, was) < 1.6, `a jump of ${gap(s.at, was)}`); was = s.at; if (s.down) { assert.ok(Math.abs(s.at[1]) < 1e-6); ground++; } all++;
  }
  assert.ok(ground / all > 0.85, `on the ground ${(100 * ground / all).toFixed()}%`); for (const w of ['visit', 'stroll', 'play', 'going']) assert.ok(did.has(w), `${w}: ${[...did.keys()]}`);
  assert.ok(did.get('going') / all < 0.6);
});

test('while he only rises from the ground he may already go somewhere else', () => {
  const r = onFoot(); let s = r.step(1 / 30, yard); assert.equal(r.go('palace', s.pos), true); s = run(r, 0.5); assert.equal(r.mode, 'fly');
  assert.equal(r.go('shop', s.pos), true); assert.equal(r.go('fun', run(r, 0.3).pos), false); run(r, 7); assert.equal(r.id, 'shop');
});

const plain = () => floor([{ p: [-60, 0, -60, -60, 0, 60, 60, 0, 60, 60, 0, -60], i: [0, 1, 2, 0, 2, 3] }]), lcg = (n = 11) => () => { n = (n * 48271) % 2147483647; return n / 2147483647; };
test('she never stands like a statue, and she hops: up in the air while she goes, still while she lands', () => {
  const h = live([0, 20, 40], lcg()), feet = plain(), o = { place: { at: [0, 0, 0], w: 90, h: 30, floor: 0 }, eye: [0, 40, 70], look: [0, 0, 0], feet, folk: [], state: { mood: 'calm', hour: 14 } };
  let quiet = 0, worst = 0, ups = 0, was = h.at, glide = 0, moved = 0, squash = 0;
  for (let i = 0; i < 300 * 30; i++) {
    const s = h.step(1 / 30, o), d = Math.hypot(s.at[0] - was[0], s.at[2] - was[2]); was = s.at;
    const alive = d > 0.005 || s.lift > 0.05 || Math.abs(s.soft) > 0.02 || s.glance !== 0 || !s.down; quiet = alive ? 0 : quiet + 1 / 30; worst = Math.max(worst, quiet);
    if (s.down && d > 0.02) { moved++; if (s.lift < 0.02) glide++; } if (s.lift > 0.3) ups++; squash = Math.min(squash, s.soft);
  }
  assert.ok(worst < 5, `still for ${worst.toFixed(1)} s`); assert.ok(moved > 200 && glide / moved < 0.2, `slides ${glide} of ${moved}`); assert.ok(ups > 200); assert.ok(squash < -0.06 && squash > -0.35, `${squash}`);
});
test('flying with him she is always where he sees her, wherever she was, and never rushes', () => {
  for (const from of [[40, -200, -30], [-3, 0, 60], [0, 0, -52], [200, 90, -100]]) {
    const b = beside(from, () => 0.3); let was = null;
    for (let i = 0; i < 5 * 60; i++) { const at = [...b.step(1 / 60, i / 300)]; if (i > 50) assert.ok(at[2] < -20 && Math.abs(at[0]) < -at[2] * 0.75 && Math.abs(at[1]) < -at[2] * 0.42, `${from}: ${at}`); if (was) assert.ok(gap(at, was) < 3, `${from}: ${gap(at, was)}`); was = at; }
  }
});
test('what is soft swings back to rest and is never torn', () => { const s = spring(); s.push(-40); let least = 0; for (let i = 0; i < 90; i++) least = Math.min(least, s.step(1 / 30)); assert.ok(least >= -0.34 && Math.abs(s.x) < 0.01); });

test('on an island he sees her most of the time, and called she stands before him with nothing between', () => {
  const feet = floor([{ p: [-60, 0, -60, -60, 0, 60, 60, 0, 60, 60, 0, -60], i: [0, 1, 2, 0, 2, 3] }, { p: [-20, 0, 8, -20, 14, 8, 20, 14, 8, 20, 0, 8], i: [0, 1, 2, 0, 2, 3] }]), eye = [0, 2.3, 40], look = [0, 2.3, 20];
  const h = live([0, 20, 30], lcg(5)), o = { place: { at: [0, 0, 0], w: 90, h: 30, floor: 0 }, eye, look, feet, folk: [{ at: [-10, 0, -20] }, { at: [12, 0, 26] }], state: { mood: 'calm', hour: 14 } };
  const sees = (s) => { const c = [s.at[0], s.at[1] + 1.6, s.at[2]], d = c.map((v, i) => v - eye[i]), D = Math.hypot(...d); return -d[2] / D > 0.7 && feet.hit(eye, c) > 0.97; }; let n = 0, all = 0;
  for (let i = 0; i < 300 * 30; i++) { const s = h.step(1 / 30, o); if (i > 150) { all++; n += +sees(s); } } assert.ok(n / all > 0.7, `${(100 * n / all).toFixed()}%`);
  h.call(); let s; for (let i = 0; i < 8 * 30; i++) s = h.step(1 / 30, o); assert.ok(sees(s) && gap(s.at, eye) < 16, `${s.at}`);
});

test('when the ground goes from under her she does not slide on it, and it finds her again', () => {
  const h = live([0, 20, 40], lcg(3)), o = { place: { at: [0, 0, 0], w: 90, h: 30, floor: 0 }, eye: [0, 40, 70], look: [0, 0, 0], folk: [], state: { mood: 'calm', hour: 14 } }, feet = plain();
  let s; for (let i = 0; i < 400; i++) s = h.step(1 / 30, { ...o, feet }); assert.ok(s.down); for (let i = 0; i < 90; i++) { s = h.step(1 / 30, { ...o, feet: null }); assert.equal(s.down, false); }
  for (let i = 0; i < 600; i++) s = h.step(1 / 30, { ...o, feet }); assert.ok(s.down && Math.abs(s.at[1]) < 1e-6);
});
