// The life of an island he visits: its people go about it, call on each other and turn to him when he comes near; its dishes turn, its boat
// sails, its lamps breathe. Nobody here plays at work: a lamp is lit only for a real job. `crowd` is rules only (tests/web/life.test.mjs).
import { boatAt, ease, moveOf, turnTo } from '../hq/logic.js';

export const NEAR = 15;   // so near, they see him
const PACE = 2.6, apart = (a, b) => Math.hypot(a[0] - b[0], a[2] - b[2]), face = (a, b) => Math.atan2(-(b[2] - a[2]), b[0] - a[0]);   // they look along +x

/** `people`: [{id, at: [x, y, z] on the ground, yaw}]. step(dt, {feet, eye}) moves them; each has `at`, `yaw`, `what`, `bow` (0 to 1). */
export function crowd(people, dice = Math.random) {
  const all = people.map((p, i) => ({ ...p, home: p.at, what: 'rest', wait: 1 + 5 * ((i * 0.618) % 1), goal: null, friend: null, bow: 0, met: false }));
  const go = (p, goal, friend = null) => { p.goal = goal; p.friend = friend; p.what = 'walk'; p.stuck = 0; };
  function next(p, feet) {
    const d = dice(), others = all.filter((q) => q !== p && q.what !== 'walk' && !all.some((r) => r.friend === q) && apart(p.at, q.at) < 34);
    if (apart(p.at, p.home) > 24) { go(p, p.home); return; }
    if (d < 0.35 && others.length) { const q = others[Math.floor(dice() * others.length)], n = apart(p.at, q.at) || 1, k = Math.max(0, 1 - 3.2 / n); go(p, p.at.map((v, i) => v + (q.at[i] - v) * k), q); return; }
    if (d < 0.8) { const s = feet.some(p.home, 11, dice); if (s) { go(p, s); return; } }
    p.what = 'gaze'; p.wantYaw = p.yaw + (dice() - 0.5) * 2.4; p.wait = 3 + 5 * dice();
  }
  return {
    all,
    /** `wow`: something passes over them, a falling star: everyone stands and follows it. */
    step(dt, { feet, eye, wow = null }) {
      for (const p of all) {
        if (wow) { p.yaw = turnTo(p.yaw, face(p.at, wow), Math.min(1, dt * 3)); p.gaze = Math.min(1, (p.gaze ?? 0) + dt * 2); continue; }
        p.gaze = Math.max(0, (p.gaze ?? 0) - dt * 1.5);
        const near = eye && Math.hypot(...p.at.map((v, i) => v - eye[i])) < NEAR;
        if (near && !p.met) { p.met = true; p.bow = 1; }            // once a visit he is greeted
        if (!near && p.met && eye && apart(p.at, eye) > NEAR * 2) p.met = false;
        p.bow = Math.max(0, p.bow - dt / 1.6);
        if (near && (p.bow > 0 || p.what !== 'walk')) { p.yaw = turnTo(p.yaw, face(p.at, eye), Math.min(1, dt * 4)); if (p.bow > 0) continue; }
        if (p.what === 'walk') {
          const far = apart(p.at, p.goal), s = Math.min(far, PACE * dt), to = far > 0.35 ? feet?.walk(p.at, ((p.goal[0] - p.at[0]) / far) * s, ((p.goal[2] - p.at[2]) / far) * s) : null;
          if (to) { p.yaw = turnTo(p.yaw, face(p.at, p.goal), Math.min(1, dt * 5)); p.stuck = apart(to, p.goal) > far - s * 0.3 ? p.stuck + dt : 0; p.at = to; }
          if (!to || p.stuck > 1) { const q = p.friend; p.what = q && apart(p.at, q.at) < 5 ? 'visit' : 'rest'; p.wait = 4 + 7 * dice(); if (p.what === 'visit') q.wait = Math.max(q.wait, p.wait); else p.friend = null; }
          continue;
        }
        if (p.what === 'visit' && p.friend) { if (!near) p.yaw = turnTo(p.yaw, face(p.at, p.friend.at), Math.min(1, dt * 4)); const q = p.friend; if (q.what !== 'walk' && !near) q.yaw = turnTo(q.yaw, face(q.at, p.at), Math.min(1, dt * 3)); }
        else if (p.what === 'gaze' && !near) p.yaw = turnTo(p.yaw, p.wantYaw, Math.min(1, dt * 1.5));
        if ((p.wait -= dt) <= 0) { p.friend = null; if (feet) next(p, feet); else p.wait = 1; }
      }
    },
  };
}

/** The moving parts of a live island `m` (three.js), by what its file `info` says. step(dt, t, {feet, eye}) in her world's own measure. */
export function alive(T, m, info, dice) {
  const at = (n) => m.getObjectByName(n), back = new T.Matrix4().copy(m.matrixWorld).invert(), v = new T.Vector3(), tall = v.setFromMatrixColumn(m.matrixWorld, 1).length();
  const out = (p) => v.set(...p).applyMatrix4(m.matrixWorld).toArray(), turn = new T.Matrix4().extractRotation(m.matrixWorld), tilt = Math.atan2(-turn.elements[2], turn.elements[0]);
  const staff = (info.staff ?? []).map((d) => ({ d, node: at(d.node), body: at(`body_${d.id}`), mirror: at(`mirror_${d.id}`) })).filter((s) => s.node);
  const turning = (info.turn ?? []).map((d) => ({ node: at(d.node), name: d.node, axis: (Array.isArray(d.axis) ? new T.Vector3(...d.axis) : new T.Vector3(+(d.axis === 'x'), +(d.axis === 'y'), +(d.axis === 'z'))).normalize(), speed: d.speed ?? 0, swing: d.swing, bob: d.bob, ride: d.ride, on: 0 })).filter((d) => d.node);
  for (const [i, d] of turning.entries()) { d.home = d.node.position.clone(); d.still = d.node.quaternion.clone(); d.odd = i * 1.7; if (d.ride) d.by = turning.find((q) => q.name === d.ride); }
  const glow = []; m.traverse((o) => { if (info.breathe?.includes(o.material?.name) && o.material.emissive) glow.push([o.material, o.material.emissiveIntensity, glow.length * 1.9]); });
  const boat = info.boat && at(info.boat.node), way = boat && new T.CatmullRomCurve3(info.boat.path.slice(0, -1).map((p) => new T.Vector3(...p)), true);
  // Whatever goes about is no ground to stand on and no wall; what only turns to and fro stays one.
  for (const n of [...staff.map((s) => s.node), boat, ...turning.filter((d) => d.bob || d.ride || !d.swing).map((d) => d.node)]) if (n) n.userData.goes = true;
  const turned = new T.Quaternion(); let folk = null, high = [], walks = staff;
  return {
    get folk() { return folk?.all ?? []; },
    step(dt, t, { feet, eye, wow }) {
      if (feet && !folk && staff.length) {   // now there is ground to stand on: how high each floats over it is his own
        const from = staff.map((s) => { const p = out(s.d.rest.pos), y = feet.under(p[0], p[2], p[1] + 0.6) ?? p[1] - 1; return { id: s.d.id, at: [p[0], y, p[2]], yaw: s.d.rest.yaw + tilt, up: p[1] - y }; }), on = from.map((f) => f.up < 2.2 * tall);   // who sits up high keeps his place
        walks = staff.filter((_, i) => on[i]); const go = from.filter((_, i) => on[i]); high = go.map((f) => f.up); folk = crowd(go, dice);
      }
      folk?.step(dt, { feet, eye, wow });
      folk?.all.forEach((p, i) => {
        const s = walks[i], sway = moveOf({ id: p.id, state: 'rest' }, t), bow = Math.sin(Math.PI * p.bow);
        v.set(p.at[0], p.at[1] + high[i], p.at[2]).applyMatrix4(back); s.up = s.up === undefined ? v.y : s.up + (v.y - s.up) * Math.min(1, dt * 6);
        s.node.position.set(v.x, s.up + sway.rise + bow * 0.25 + (p.what === 'walk' ? 0.05 * Math.sin(t * 7 + i) : 0), v.z);
        s.node.rotation.set(0, p.yaw - tilt + sway.yaw * 0.5, sway.tilt - bow * 0.3 + (p.gaze ?? 0) * 0.3, 'YXZ');
        if (s.mirror && s.body) s.mirror.position.y = -2 * s.node.position.y - s.body.position.y;
      });
      for (const d of turning) {   // all the way round, to and fro, up and down, or carried round by another one and never upside down
        if (!d.ride) { d.on += (d.speed * dt) / (d.swing || 1); turned.setFromAxisAngle(d.axis, d.swing ? d.swing * Math.sin(d.on * 1.6) : d.on * 1.6); d.node.quaternion.copy(turned).multiply(d.still); }
        if (d.bob) d.node.position.y = d.home.y + d.bob * Math.sin(t * (0.5 + 0.13 * (d.odd % 1)) + d.odd);
      }
      for (const d of turning) if (d.by) d.node.position.copy(d.home).sub(d.by.home).applyAxisAngle(d.by.axis, d.by.on * 1.6).add(d.by.home);
      for (const [g, full, shift] of glow) g.emissiveIntensity = full * (0.82 + 0.18 * Math.sin(t * 0.9 + shift));
      if (boat) { const k = ease(boatAt(t, { seconds: info.boat.seconds, every: info.boat.seconds + 9 }, 3) ?? 0), go = way.getTangentAt(k); boat.position.copy(way.getPointAt(k)); boat.rotation.set(0, Math.atan2(-go.z, go.x), 0); }
    },
  };
}

/** When the next star falls, and where it is now over the place `p`: a little story for everyone who is there. Rules only. */
export function falling(dice = Math.random) {
  const LASTS = 3.4; let wait = 11, k = 1, a = null, b = null;
  return {
    step(dt, p) {
      if (k >= 1) { if ((wait -= dt) > 0) return null; wait = 34 + 26 * dice(); k = 0; const s = dice() < 0.5 ? -1 : 1, d = (dice() - 0.5) * 0.5; a = [p.at[0] - s * p.w * 0.95, p.at[1] + p.w * 0.62, p.at[2] - p.w * (0.35 + d)]; b = [p.at[0] + s * p.w * 0.9, p.at[1] + p.w * (0.26 + d * 0.3), p.at[2] - p.w * 0.1]; }
      k = Math.min(1, k + dt / LASTS); const at = a.map((v, i) => v + (b[i] - v) * k); at[1] += Math.sin(k * Math.PI) * p.w * 0.07;
      return { at, bright: Math.sin(Math.min(1, k * 1.04) * Math.PI) ** 0.6, way: b.map((v, i) => v - a[i]) };
    },
  };
}
/** That star, drawn: a bright head and a long soft tail. */
export function star(T, scene) {
  const g = new T.PlaneGeometry(1, 1), m = new T.ShaderMaterial({ uniforms: { way: { value: new T.Vector3(1, 0, 0) }, much: { value: 0 } }, transparent: true, depthWrite: false, blending: T.AdditiveBlending,
    vertexShader: 'varying vec2 p; uniform vec3 way; void main() { p = uv; vec4 c = viewMatrix * modelMatrix * vec4( 0., 0., 0., 1. ); vec3 w = normalize( ( viewMatrix * vec4( way, 0. ) ).xyz ); vec3 s = normalize( cross( w, normalize( c.xyz ) ) ); c.xyz += w * ( uv.x - .96 ) * 24. + s * ( uv.y - .5 ) * 3.4; gl_Position = projectionMatrix * c; }',
    fragmentShader: 'varying vec2 p; uniform float much; void main() { float y = abs( p.y - .5 ) * 2., tail = pow( p.x, 3. ) * step( p.x, .96 ) * exp( -y * y * 26. / max( .05, p.x ) ), head = exp( -( pow( ( p.x - .96 ) * 14., 2. ) + y * y ) * 7. ); gl_FragColor = vec4( ( vec3( 1., .86, .62 ) * tail * 1.3 + vec3( 1., .96, .88 ) * head * 7. ) * much, 1. ); }' });
  const o = new T.Mesh(g, m); o.frustumCulled = false; o.visible = false; o.renderOrder = 4; scene.add(o);
  return { set(s) { o.visible = !!s; if (!s) return; o.position.set(...s.at); m.uniforms.way.value.set(...s.way); m.uniforms.much.value = s.bright; }, close() { scene.remove(o); g.dispose(); m.dispose(); } };
}
