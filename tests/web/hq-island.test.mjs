// 2أ «المقر»: the island's files (web/hq/research.*) keep the agreement the scene is built on (docs/superpowers/specs/
// 2026-12-24-sahar-live-island-design.md): its names, places, size, and nothing the page's safety line (CSP) would refuse.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync, statSync } from 'node:fs';

const dir = new URL('../../src/Sahar.Settings/web/hq/', import.meta.url), file = new URL('research.json', dir);
const skip = !existsSync(file) && 'the island is not in this folder yet';
const island = skip ? null : JSON.parse(readFileSync(file, 'utf8'));
/** The json part of a .glb. */
const inside = (name) => { const b = readFileSync(new URL(name, dir)); return JSON.parse(b.subarray(20, 20 + b.readUInt32LE(12)).toString('utf8')); };
const spot = (p) => Array.isArray(p) && p.length === 3 && p.every(Number.isFinite);
const away = (v) => Math.hypot(...v.pos.map((x, i) => x - v.look[i]));

test('island: its json is what the scene reads', { skip }, () => {
  assert.equal(island.v, 1);
  const c = island.camera;
  for (const v of [c.far, c.near]) assert.ok(spot(v.pos) && spot(v.look) && away(v) >= c.min && away(v) <= c.max, 'a view outside the camera’s own limits');
  assert.deepEqual(island.staff.map((s) => s.id).sort(), [1, 2, 3, 4, 5, 6, 7]);
  for (const s of island.staff) {
    for (const place of [s.rest, s.desk]) assert.ok(spot(place.pos) && Math.abs(place.yaw) <= Math.PI * 2, `${s.node}: a place, and radians`);
    assert.ok(spot(s.label) && Math.hypot(...s.label) < 4, `${s.node}: its label goes with him, so it is measured from him`);
  }
  assert.ok(spot(island.dock.label) && spot(island.report.label));
  assert.ok(island.boat.path.length > 1 && island.boat.path.every(spot) && island.boat.every >= island.boat.seconds);
  for (const d of island.turn) assert.ok('xyz'.includes(d.axis) && Number.isFinite(d.speed));
  assert.ok(statSync(new URL(island.still, dir)).size < 1024 * 1024);
});

test('island: its look has what the finish reads (look.js)', { skip }, () => {
  const { look } = island;
  assert.match(look.background, /^#[0-9a-f]{6}$/i);
  assert.ok(look.lights.length && look.lights.every((l) => ['ambient', 'directional'].includes(l.type) && l.intensity > 0 && (l.type === 'ambient' || spot(l.pos))));
  assert.ok(Array.isArray(look.glass) && typeof look.envNode === 'string');
});

test('island: every piece and paint the json names is in the file', { skip }, () => {
  const g = inside(island.file), nodes = new Set(g.nodes.map((n) => n.name)), paints = new Map(g.materials.map((m) => [m.name, m]));
  const asked = [...island.staff.flatMap((s) => [s.node, s.lamp, s.idle, s.work]), ...island.turn.map((d) => d.node), island.dock.node, island.report.node, island.boat.node, island.look?.envNode];
  assert.deepEqual(asked.filter((n) => n && !nodes.has(n)), []);
  assert.deepEqual(island.breathe.filter((n) => !paints.get(n)?.emissiveFactor), [], 'a paint that is to breathe and gives no light');
});

test('island: at most 8 MB, 400 thousand triangles and 150 pieces with the scene’s own', { skip }, () => {
  const g = inside(island.file);
  let triangles = 0, pieces = 0;
  for (const n of g.nodes) for (const p of g.meshes[n.mesh]?.primitives ?? []) { pieces++; triangles += g.accessors[p.indices ?? p.attributes.POSITION].count / 3; }
  assert.ok(statSync(new URL(island.file, dir)).size <= 8 * 1024 * 1024);
  assert.ok(triangles <= 400000, `${triangles}`);
  assert.ok(pieces + 2 < 150, `${pieces}`);   // and the dust and the falling report (the finish draws no pieces of the island)
});

test('island: nothing the page may not open: no pictures inside (they need blob: in the CSP), no packing that needs a decoder, no real glass', { skip }, () => {
  const g = inside(island.file);
  assert.equal(g.images?.length ?? 0, 0);
  assert.deepEqual((g.extensionsRequired ?? []).filter((x) => x !== 'KHR_mesh_quantization'), []);
  assert.ok(!(g.extensionsUsed ?? []).includes('KHR_materials_transmission'), 'real glass draws the island twice');
});
