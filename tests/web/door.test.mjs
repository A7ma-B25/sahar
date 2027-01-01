// The door: the rules of a visit (no drawing) and what the page and its files promise. The live picture itself is tried on Windows (tests/ui/door.ps1).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, statSync } from 'node:fs';
import { FROM, NIGHT, TO, closing, lens, opening, slot, way } from '../../src/Sahar.Settings/web/door/logic.js';

const web = new URL('../../src/Sahar.Settings/web/', import.meta.url), read = (n) => readFileSync(new URL(n, web), 'utf8');
const every = (from, to, step = 0.02) => Array.from({ length: Math.round((to - from) / step) + 1 }, (_, i) => from + i * step);
/** What covers his screen: her world, or the night over it. */
const covered = (s) => (s.world ? 1 : Math.max(s.whole, 0));

test('he touches her: she is whole at first, her world is whole at the end, and nothing ever jumps', () => {
  const a = opening(0, 0), z = opening(9, 0);
  assert.deepEqual([a.her, a.t, a.world, a.night], [1, 0, false, 0]);
  assert.ok(z.world && z.done && z.walk === 1 && z.grains === 0 && z.whole === 0 && z.night === 0 && z.her === 0);
  for (const key of ['t', 'her', 'night', 'whole', 'grains', 'walk']) {
    const list = every(0, 9).map((o) => opening(o, 0)[key]);
    list.reduce((p, v, i) => { assert.ok(v >= 0 && v <= 1 && Math.abs(v - p) < 0.13, `${key} at ${i * 0.02}: ${p} to ${v}`); return v; });
  }
});

test('her world comes in only behind a whole night, never over his own screen', () => {
  for (const ready of [0, 1, 3.5]) {
    const first = every(0, 9).find((o) => opening(o, ready).world);
    assert.ok(first >= NIGHT && first >= ready);
    assert.ok(opening(first, ready).whole > 0.95, `the night at ${first}: ${opening(first, ready).whole}`);
  }
});

test('a slow computer: the grains wait in the night and she never walks before there is a world', () => {
  const s = opening(30, null);
  assert.ok(!s.world && !s.done && s.walk === 0 && s.whole === 1 && s.grains === 1 && s.t < 1);
});

test('the way back: the night is whole before her world goes, and she is whole before it is over', () => {
  const list = every(0, 2.2).map(closing), last = list.findIndex((s) => !s.world);
  assert.ok(covered(list[last]) > 0.95);
  const end = closing(2.05);
  assert.ok(end.done && end.her === 1 && end.t === 0 && end.night === 0 && end.whole === 0);
});

test('his way in is the film\'s, and the lens fits every window', () => {
  assert.deepEqual(way(0).pos.map(Math.round), FROM.pos);
  assert.deepEqual(way(1).look.map(Math.round), TO.look);
  assert.ok(Math.abs(lens(1.6) - 58.7) < 0.2 && lens(1) > lens(1.6) && lens(2.4) === lens(1.6));
});

test('30 pictures a second inside, 20 while her brain works', () => {
  assert.equal(Math.round(1000 / slot({})), 30);
  assert.equal(1000 / slot({ busy: true }), 20);
});

test('the page: every file is there, the light one, and her name is only where names live', () => {
  const html = read('door.html');
  assert.match(html, /\[hidden\] \{ display: none; \}/);   // a canvas with a display of its own never hides
  assert.match(html, /connect-src 'self' blob:/);
  for (const n of ['palace.glb', 'palace.json', 'far.webp', 'places.json', 'sky.webp']) assert.ok(statSync(new URL('door/' + n, web)).size > 500, n);
  assert.ok(statSync(new URL('door/palace.glb', web)).size < 13e6);
  assert.equal(JSON.parse(read('door/palace.json')).file, 'palace.glb');
  const far = Object.entries(JSON.parse(read('door/places.json'))).filter(([, p]) => p.uv);
  assert.equal(far.length, 9);
  const hall = JSON.parse(read('door/places.json')).hall;
  assert.ok(hall.inside && hall.matrix.length === 16 && JSON.parse(read('door/hall.json')).file === 'hall.glb');
  let all = statSync(new URL('door/palace.glb', web)).size + statSync(new URL('door/hall.glb', web)).size;
  for (const [id, d] of far) {   // every one of them can be gone to, and all together stay a sane download
    const info = JSON.parse(read('door/' + d.live)), file = new URL(info.file, new URL('door/' + d.live, web)), size = statSync(file).size;
    assert.ok(size > 1e6 && size < 13e6 && info.look.glass && d.at.length === 3, id); all += size;
  }
  assert.ok(all < 70e6, `${all}`);
  for (const [id, d] of far) assert.ok(d.matrix.length === 16 && d.uv.every((v) => v >= 0 && v <= 1) && d.uv[0] < d.uv[2] && d.uv[1] < d.uv[3], id);
  for (const n of ['door.js', 'world.js', 'air.js', 'logic.js', 'travel.js', 'free.js']) assert.doesNotMatch(read('door/' + n), /سحر/, n);
});

test('it stops drawing when nobody sees it, and gives back what it took', () => {
  const page = read('door/door.js'), world = read('door/world.js');
  assert.match(page, /visibilitychange[^\n]*cancelAnimationFrame/);
  assert.match(page, /m\.t === 'hide'\) \{ gone = true; cancelAnimationFrame\(raf\); end\(\); air\?\.close\(\)/);
  assert.match(world, /renderer\.dispose\(\); renderer\.forceContextLoss\(\)/);
});
