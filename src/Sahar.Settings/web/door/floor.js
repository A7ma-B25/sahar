// The ground of a place, kept so that it can be asked many times a second: what is under his feet, what stands before him, where it is good to
// stand. The triangles lie in a grid seen from above. No drawing here (tests/web/floor.test.mjs). Everything in her world's own measure.
const CELL = 2.5, STEP = 1.6, DROP = 3.2, KNEE = 1.3, ROOM = 0.9, HEAD = 4, LOW = 3.1;   // a stair he climbs, a step he goes down, where a wall stops him, how near, and how much there must be over one's head

/** `parts`: [{ p: corners x y z, i: three corners a triangle }], already where they stand. `eye`: how high he sees. */
export function floor(parts, eye) { const g = made(parts, eye); for (;;) { const s = g.next(); if (s.done) return s.value; } }
/** The same, a few milliseconds at a time, so that no picture waits for it. `alive()` false: nobody wants it any more (null). */
export async function quietly(parts, alive = () => true, eye) {
  const g = made(parts, eye);
  for (;;) { const t = performance.now(); while (performance.now() - t < 5) { const s = g.next(); if (s.done) return s.value; } await new Promise((ok) => setTimeout(ok, 12)); if (!alive()) return null; }
}
function* made(parts, eye = 2.3) {
  let n = 0, x0 = Infinity, z0 = Infinity, x1 = -Infinity, z1 = -Infinity;
  for (const { p, i } of parts) { n += i.length / 3; for (let k = 0; k < p.length; k += 3) { if (k % 60000 === 0) yield; x0 = Math.min(x0, p[k]); x1 = Math.max(x1, p[k]); z0 = Math.min(z0, p[k + 2]); z1 = Math.max(z1, p[k + 2]); } }
  const T = new Float32Array(n * 9), wide = Math.max(1, Math.ceil((x1 - x0) / CELL) || 1), deep = Math.max(1, Math.ceil((z1 - z0) / CELL) || 1);
  let t = 0;
  for (const { p, i } of parts) for (let k = 0; k < i.length; k++) { if (k % 60000 === 0) yield; const c = i[k] * 3; T[t++] = p[c]; T[t++] = p[c + 1]; T[t++] = p[c + 2]; }
  const cx = (x) => Math.min(wide - 1, Math.max(0, Math.floor((x - x0) / CELL))), cz = (z) => Math.min(deep - 1, Math.max(0, Math.floor((z - z0) / CELL)));
  const each = function* (see) { for (let k = 0; k < n; k++) { if (k % 15000 === 0) yield; const o = k * 9, a = cx(Math.min(T[o], T[o + 3], T[o + 6])), b = cx(Math.max(T[o], T[o + 3], T[o + 6])), c = cz(Math.min(T[o + 2], T[o + 5], T[o + 8])), d = cz(Math.max(T[o + 2], T[o + 5], T[o + 8])); for (let z = c; z <= d; z++) for (let x = a; x <= b; x++) see(z * wide + x, k); } };
  const from = new Uint32Array(wide * deep + 1); yield* each((c) => { from[c + 1]++; }); for (let c = 0; c < wide * deep; c++) from[c + 1] += from[c];
  const list = new Uint32Array(from[wide * deep]), at = from.slice(); yield* each((c, k) => { list[at[c]++] = k; });

  /** The highest ground at (x, z) between `low` and `top`, or null. */
  function under(x, z, top, low = -Infinity) {
    if (!n || x < x0 || x > x1 || z < z0 || z > z1) return null;
    const c = cz(z) * wide + cx(x); let best = null;
    for (let q = from[c]; q < from[c + 1]; q++) {
      const o = list[q] * 9, ax = T[o], az = T[o + 2], bx = T[o + 3] - ax, bz = T[o + 5] - az, dx = T[o + 6] - ax, dz = T[o + 8] - az, det = bx * dz - bz * dx;
      if (Math.abs(det) < 1e-9) continue;
      const u = ((x - ax) * dz - (z - az) * dx) / det, w = (bx * (z - az) - bz * (x - ax)) / det; if (u < -1e-4 || w < -1e-4 || u + w > 1.0001) continue;
      const by = T[o + 4] - T[o + 1], dy = T[o + 7] - T[o + 1], y = T[o + 1] + u * by + w * dy; if (y > top || y < low || (best !== null && y <= best)) continue;
      const nx = by * dz - bz * dy, nz = bx * dy - by * dx; if (Math.abs(det) > 0.7 * Math.hypot(nx, det, nz)) best = y;
    }
    return best;
  }
  /** How far along a -> b the first thing stands, 0 to 1; 1 when the way is free. */
  function hit(a, b) {
    const d = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], steps = Math.max(1, Math.ceil(Math.hypot(d[0], d[2]) / (CELL * 0.4))); let best = 1, last = -1;
    for (let s = 0; s <= steps; s++) {
      const k = s / steps, x = a[0] + d[0] * k, z = a[2] + d[2] * k; if (x < x0 || x > x1 || z < z0 || z > z1) continue;
      const c = cz(z) * wide + cx(x); if (c === last) continue; last = c; if (best < k - 1.5 / steps) break;
      for (let q = from[c]; q < from[c + 1]; q++) {
        const o = list[q] * 9, ux = T[o + 3] - T[o], uy = T[o + 4] - T[o + 1], uz = T[o + 5] - T[o + 2], vx = T[o + 6] - T[o], vy = T[o + 7] - T[o + 1], vz = T[o + 8] - T[o + 2];
        const px = d[1] * vz - d[2] * vy, py = d[2] * vx - d[0] * vz, pz = d[0] * vy - d[1] * vx, det = ux * px + uy * py + uz * pz; if (Math.abs(det) < 1e-9) continue;
        const sx = a[0] - T[o], sy = a[1] - T[o + 1], sz = a[2] - T[o + 2], u = (sx * px + sy * py + sz * pz) / det; if (u < 0 || u > 1) continue;
        const qx = sy * uz - sz * uy, qy = sz * ux - sx * uz, qz = sx * uy - sy * ux, w = (d[0] * qx + d[1] * qy + d[2] * qz) / det; if (w < 0 || u + w > 1) continue;
        const r = (vx * qx + vy * qy + vz * qz) / det; if (r > 1e-4 && r < best) best = r;
      }
    }
    return best;
  }
  const up = (g, h) => [g[0], g[1] + h, g[2]], ahead = (g, yaw, far) => [g[0] + Math.sin(yaw) * far, g[1], g[2] - Math.cos(yaw) * far];
  const see = (g, yaw, far) => far * hit(up(g, eye), up(ahead(g, yaw, far), eye));
  const room = (q) => { let least = 6; for (let i = 0; i < 8; i++) least = Math.min(least, see(q, i * 0.7854, 6)); return least; };
  function one(g, dx, dz) {
    const len = Math.hypot(dx, dz); if (len < 1e-6) return null;
    const x = g[0] + dx, z = g[2] + dz, y = under(x, z, g[1] + STEP, g[1] - DROP); if (y === null) return null;
    for (const h of [KNEE, eye]) if (hit(up(g, h), [x + (dx / len) * ROOM, Math.max(g[1], y) + h, z + (dz / len) * ROOM]) < 1) return null;
    if (y <= g[1] + 0.05 && hit([x, y + KNEE, z], [x, y + LOW, z]) < 1 && hit([g[0], g[1] + KNEE, g[2]], [g[0], g[1] + LOW, g[2]]) === 1) return null;   // too low to go in under
    return [x, y, z];
  }
  /** How much ground there is round him to walk on, 0 to 1: a yard has enough, a table, a roof's edge or a floating leaf has not. */
  const WAY = 1.5, ENOUGH = 18;
  function yard(g) {
    const seen = new Set(['0,0']), next = [[0, 0, g[1]]];
    for (let k = 0; k < next.length && next.length < ENOUGH; k++) {
      const [a, b, y] = next[k];
      for (const [u, w] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { const key = `${a + u},${b + w}`; if (seen.has(key)) continue; seen.add(key); const h = under(g[0] + (a + u) * WAY, g[2] + (b + w) * WAY, y + STEP, y - STEP); if (h !== null) next.push([a + u, b + w, h]); }
    }
    return Math.min(1, next.length / ENOUGH);
  }
  return {
    size: n, under, hit, yard,
    /** One small step over the ground from `g`: where he is then. Along a wall he slides; at an edge he stays (null). */
    walk: (g, dx, dz) => one(g, dx, dz) ?? (Math.abs(dx) > Math.abs(dz) ? one(g, dx, 0) ?? one(g, 0, dz) : one(g, 0, dz) ?? one(g, dx, 0)),
    /** He comes down about here: an open spot near it, and the best way to look (towards `middle`, far, not out into the night). */
    land(g, middle) {
      let at = g, best = room(g) + yard(g) * 8;
      for (const far of [3, 6]) for (let i = 0; i < 8; i++) {
        const q = ahead(g, i * 0.7854 + far, far), y = under(q[0], q[2], g[1] + STEP, g[1] - STEP); if (y === null) continue;
        q[1] = y; const s = room(q) + yard(q) * 8 - far * 0.3; if (s > best) { best = s; at = q; }
      }
      const home = Math.atan2(middle[0] - at[0], -(middle[2] - at[2])); let yaw = home, top = -Infinity;
      for (let i = 0; i < 16; i++) { const a = home + i * 0.3927, far = see(at, a, 40), s = (far >= 40 ? 9 : Math.min(far, 24)) + 20 * Math.cos(a - home); if (s > top) { top = s; yaw = a; } }
      return { at, yaw };
    },
    /** Some spot of a yard not farther than `far` from `round`, or null. */
    some(round, far, dice) {
      for (let k = 0; k < 14; k++) {
        const q = ahead(round, dice() * 6.2832, far * Math.sqrt(dice())); let top = round[1] + 14;
        for (let i = 0, over = Infinity; i < 4; i++) { const y = under(q[0], q[2], top, round[1] - 14); if (y === null) break; const g = [q[0], y, q[2]]; if (over - y > HEAD && yard(g) === 1 && room(g) > 1.2) return g; over = y; top = y - 0.3; }
      }
      return null;
    },
    /** Somewhere to come down when he points at nothing in particular: the yard nearest to `middle`, or null. */
    any(middle) {
      for (let far = 4; far < 45; far += 4) for (let i = 0; i < 12; i++) { const q = ahead(middle, i * 0.5236 + far, far); let top = middle[1] + 30; for (let k = 0, over = Infinity; k < 6; k++) { const y = under(q[0], q[2], top, middle[1] - 30); if (y === null) break; const g = [q[0], y, q[2]]; if (over - y > HEAD && yard(g) === 1 && room(g) > 1.5) return g; over = y; top = y - 0.3; } }
      return null;
    },
    /** To look at the thing at `p`: a place before it, on the side of `eyes`, from which it is seen; or null. */
    before(p, eyes) {
      const side = Math.atan2(eyes[0] - p[0], -(eyes[2] - p[2]));
      for (const far of [8, 6, 11, 4.5, 15]) for (const a of [0, 0.5, -0.5, 1, -1, 1.7, -1.7]) {
        const q = ahead(p, side + a, far), y = under(q[0], q[2], p[1] + 1, p[1] - 30); if (y === null) continue; q[1] = y; if (yard(q) < 1) continue;
        const e = up(q, eye), to = [p[0] - e[0], p[1] - e[1], p[2] - e[2]], d = Math.hypot(...to); if (hit(e, p) * d < d - 1.2) continue;
        return { at: q, yaw: Math.atan2(to[0], -to[2]), pitch: Math.max(-1, Math.min(0.9, Math.asin(to[1] / d))) };
      }
      return null;
    },
  };
}
