// Inside her: the air, her skin of grains seen from within, the rivers of stars, her islands from afar, and her palace alive in the middle.
// Places are those of the approved picture of her body (sahar-bakeoff/blender/being/body.py): x right, y up, z toward him.
import * as T from '../vendor/three/three.module.js';
import { GLTFLoader } from '../vendor/three/GLTFLoader.js';
import { dress, finish } from '../hq/look.js';
import { clamp, lens, smooth } from './logic.js';
import { quietly } from './floor.js';
import { alive as living, falling, star } from './life.js';

const K = 2.4;   // one unit of her drawing
const PALACE = { at: [0, -112, 20], tilt: 0.1349, size: 1.7 }, HEART = [0, -96, 10];
/** The light of her heart by her mood (what it is multiplied by). */
const HEARTS = { calm: [1, 1, 1], happy: [1.25, 1.1, 0.75], excited: [1.5, 0.8, 1.15], love: [1.55, 0.6, 0.8], cold: [0.35, 0.8, 1.5], dim: [0.55, 0.5, 0.8], sleepy: [0.6, 0.5, 1.15] };
const want = new T.Color();
const RIVERS = [[[-84, 100, -10], '#ff8cc6'], [[84, 100, -10], '#4fd9c8'], [[0, -27, 20], '#ff8a8a'], [[-128, -56, 0], '#ffc145'], [[-206, 22, 0], '#a6db6a'], [[206, 22, 0], '#9d86ff'], [[-108, -150, 30], '#9fd0ff'], [[108, -150, 30], '#ff9cf0'], [[130, -52, 0], '#ffb27a']];
const SKIN = ['#f6f0ff', '#dccbff', '#b79bff', '#8f78ff', '#6f68ff', '#8a62f5'].map((c) => new T.Color(c));
const LIFT = 2.4, AIRY = new Set(['env', 's_mist', 'beam', 'beamlav', 'sky', 'mirror', 'shieldshell', 'shieldwire']);   // clouds, light and the shield over the fort: nobody stands on them, and they stop nobody
const LIGHT = 'min( exp2( t * 15.5 - 11. ), vec3( 2.2 ) )';   // the pictures are kept in stops of light, over look.js's own range

let seed = 11;
const rnd = () => { seed = (seed + 0x6d2b79f5) | 0; let t = Math.imul(seed ^ (seed >>> 15), 1 | seed); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
const normal = () => Math.sqrt(-2 * Math.log(1 - rnd())) * Math.cos(6.2832 * rnd());

/** Half the width of her body at a height of her drawing (58 the top, 212 the hem): one cubic each side, as in body.py. */
const EDGE = (() => {
  const out = [], b = (t, ...p) => { const s = 1 - t; return s ** 3 * p[0] + 3 * s * s * t * p[1] + 3 * s * t * t * p[2] + t ** 3 * p[3]; };
  for (let i = 0; i <= 200; i++) out.push([b(i / 200, 58, 58, 112, 176), b(i / 200, 120, 168, 206, 200) - 120]);
  return out;
})();
function half(y) {
  let i = 1;
  while (i < EDGE.length - 1 && EDGE[i][0] < y) i++;
  const [a, b] = [EDGE[i - 1], EDGE[i]];
  return Math.max(0.6, a[1] + (b[1] - a[1]) * Math.min(1, Math.max(0, (y - a[0]) / (b[0] - a[0] || 1))));
}

/** Her outline seen from before, as a path (x to the right, y down; her middle at 0, her top at 58, her hem at 208). */
export function outline() {
  const ys = Array.from({ length: 31 }, (_, i) => 58 + i * 4.9), side = (k) => ys.map((y) => `${(k * half(y)).toFixed(1)} ${y.toFixed(1)}`);
  return `M${side(-1).join('L')}${[-3, -2, -1, 0, 1, 2, 3].map((i) => `Q${((i - 0.5) * 2 * half(205) / 7).toFixed(1)} 219 ${((i + 0.5) * 2 * half(205) / 7).toFixed(1)} 205`).join('')}L${side(1).reverse().join('L')}Z`;
}
/** Where a place of her world is on that outline, and its colour. */
export const onHer = (at) => [at[0] / K, 135 - at[1] / K];
export const tint = (at) => RIVERS.map(([p, c]) => [Math.hypot(p[0] - at[0], p[1] - at[1]), c]).sort((a, b) => a[0] - b[0])[0][1];

/** n grains of her skin, then n2 of the rivers: places, colours, brightness. */
export function grains(n, n2) {
  seed = 11;
  const p = new Float32Array((n + n2) * 3), c = new Float32Array((n + n2) * 3), s = new Float32Array(n + n2), col = new T.Color();
  for (let i = 0; i < n;) {
    const y = 58.1 + 150.4 * rnd() ** 0.9, th = 6.2832 * rnd();
    const flow = Math.sin(3 * th + y * 0.055 + 1.2 * Math.sin(2 * th - y * 0.03)) + 0.6 * Math.sin(7 * th - y * 0.11 + 0.8 * Math.sin(3 * th)) + 0.35 * Math.sin(17 * th + y * 0.21);
    if (rnd() > Math.min(1, Math.max(0.06, 0.3 + 0.34 * flow)) || y > 197 + 10.5 * Math.abs(Math.sin(4 * th)) ** 0.55) continue;
    const w = half(y) * (1 + 0.012 * Math.sin(9 * th + y * 0.1));
    p.set([w * Math.cos(th) * K, (135 - y) * K, -Math.sin(th) * w * K * 0.78], i * 3);
    const t = Math.min(0.9999, Math.max(0, (y - 58) / 150 + 0.05 * flow)) * 5, j = Math.floor(t);
    col.copy(SKIN[j]).lerp(SKIN[j + 1], t - j).multiplyScalar(Math.exp(0.75 * normal()));
    c.set([col.r, col.g, col.b], i * 3);
    s[i++] = rnd();
  }
  const from = new T.Color('#c79bff'), to = new T.Color(), a = new T.Vector3(...HEART), q = new T.Vector3();
  for (let i = 0; i < n2; i++) {
    const r = i % 9, t = rnd(), end = new T.Vector3(...RIVERS[r][0]), v = end.clone().sub(a), side = new T.Vector3(-v.y, v.x, 0).normalize();
    const mid = a.clone().add(end).multiplyScalar(0.5).addScaledVector(side, v.length() * (r % 2 ? 0.2 : -0.2)); mid.z -= 60;
    q.copy(a).multiplyScalar((1 - t) ** 2).addScaledVector(mid, 2 * t * (1 - t)).addScaledVector(end, t * t);
    const wide = 0.7 + 2 * Math.sin(t * Math.PI);
    p.set([q.x + normal() * wide, q.y + normal() * wide, q.z + normal() * wide], (n + i) * 3);
    const burst = Math.min(9, (1 - rnd()) ** -0.5 - 1) * 1.1 + 0.35;
    to.set(RIVERS[r][1]); col.copy(from).lerp(to, t).multiplyScalar(burst * Math.min(1, Math.max(0.15, t / 0.25)));
    c.set([col.r, col.g, col.b], (n + i) * 3);
    s[n + i] = rnd();
  }
  return { p, c, s };
}

/** Every paint of a body once: many of its parts share one, and what is made lighter twice is white. */
const paints = (body) => { const all = new Set(); body.traverse((o) => { if (o.material) all.add(o.material); }); return all; };
const picture = (url) => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error('picture')); i.src = url; });
function texture(img) {
  const t = new T.Texture(img);
  Object.assign(t, { colorSpace: T.NoColorSpace, needsUpdate: true });
  return t;
}

/** Her world in a canvas. Resolves when its first picture can be drawn at once; `alive()` says whether anyone still wants it. */
export async function openWorld(canvas, base, g, alive = () => true) {
  const renderer = new T.WebGLRenderer({ canvas, powerPreference: 'low-power' });
  const scene = new T.Scene(), camera = new T.PerspectiveCamera(50, 1.6, 1, 1500), time = { value: 0 }, px = { value: 1 };
  let last = null, env = null, over = false;
  const lives = {};   // id -> { model, env, fade }
  const close = () => {
    if (over) return;
    over = true;
    for (const it of Object.values(lives)) it.env?.dispose();
    scene.traverse((o) => { if (o.isLight) o.dispose(); o.geometry?.dispose(); if (o.material) { o.material.uniforms?.map?.value?.dispose(); o.material.dispose(); } });
    env?.dispose(); last?.dispose(); renderer.dispose(); renderer.forceContextLoss();
  };
  try {
    const json = (n) => fetch(base + n).then((r) => r.json());
    const [palace, places, sheet, air, { scene: model }] = await Promise.all([json('palace.json'), json('places.json'), picture(base + 'far.webp'), picture(base + 'sky.webp'), new GLTFLoader().loadAsync(base + 'palace.glb')]);
    if (!alive()) { close(); return null; }
    last = finish(T, renderer, palace.look);
    env = dress(T, renderer, scene, model, palace.look);
    scene.background = null;
    // Inside her it is lighter than on its own map: as bright as in the approved picture.
    scene.environmentIntensity *= LIFT; scene.traverse((o) => { if (o.isLight) o.intensity *= LIFT; });
    for (const m of paints(model)) if (m.name === 'baked') m.color.multiplyScalar(LIFT);
    model.position.set(...PALACE.at); model.rotation.x = PALACE.tilt; model.scale.setScalar(PALACE.size);
    scene.add(model);
    const own = (vertexShader, fragmentShader, uniforms, more) => new T.ShaderMaterial({ vertexShader, fragmentShader, uniforms, depthWrite: false, ...more });
    // the air: a picture all the way round him
    const sky = texture(air); sky.wrapS = T.RepeatWrapping; sky.minFilter = T.LinearFilter; sky.generateMipmaps = false;
    const dome = new T.Mesh(new T.SphereGeometry(900, 32, 20), own('varying vec3 d; void main() { d = position; gl_Position = projectionMatrix * vec4( mat3( modelViewMatrix ) * position, 1. ); }',
      `uniform sampler2D map; varying vec3 d; void main() { vec3 n = normalize( d ); vec3 t = texture2D( map, vec2( atan( n.x, -n.z ) / 6.2831853 + .5, asin( n.y ) / 3.1415927 + .5 ) ).rgb; gl_FragColor = vec4( ${LIGHT}, 1. ); }`, { map: { value: sky } }, { side: T.BackSide, depthTest: false }));
    dome.renderOrder = -3; dome.frustumCulled = false;
    // her skin and the rivers
    const dust = new T.BufferGeometry();
    dust.setAttribute('position', new T.BufferAttribute(g.p, 3)); dust.setAttribute('c', new T.BufferAttribute(g.c, 3)); dust.setAttribute('s', new T.BufferAttribute(g.s, 1));
    const dots = new T.Points(dust, own(`attribute vec3 c; attribute float s; uniform float time, px; varying vec3 col;
      void main() { vec4 q = modelViewMatrix * vec4( position + .6 * vec3( sin( time * .6 + s * 40. ), cos( time * .5 + s * 33. ), sin( time * .4 + s * 27. ) ), 1. ); gl_Position = projectionMatrix * q;
        float near = 240. / max( 60., -q.z ), size = px * clamp( near, .75, 2.2 ) * ( 1.35 + 1.1 * step( .985, s ) ); gl_PointSize = max( size, 1.25 );
        col = c * .85 * clamp( near, .5, 1.6 ) * ( .8 + .2 * sin( time * 2. + s * 60. ) ) * min( 1., size / 1.25 ); }`,
    'varying vec3 col; void main() { vec2 d = gl_PointCoord * 2. - 1.; float r = dot( d, d ); if ( r > 1. ) discard; gl_FragColor = vec4( col * ( 1. - r * .8 ), 1. ); }',
    { time, px }, { blending: T.AdditiveBlending, transparent: false }));
    dots.renderOrder = -2; dots.frustumCulled = false;
    // the other islands: pictures, each turned to the middle of his way, each with its own veil (`fade`) for when it comes to life
    const sheetMap = texture(sheet), eye = new T.Vector3(39, -70, 174), cards = new T.Group(), far = {};
    sheetMap.minFilter = T.LinearFilter; sheetMap.generateMipmaps = false;
    Object.entries(places).filter(([, p]) => p.uv).forEach(([id, p], i) => {
      const g = new T.PlaneGeometry(p.w, p.h), uv = g.attributes.uv;
      for (let k = 0; k < 4; k++) uv.setXY(k, p.uv[uv.getX(k) ? 2 : 0], p.uv[uv.getY(k) ? 3 : 1]);
      const card = new T.Mesh(g, own('varying vec2 at; uniform float time, shift; void main() { at = uv; vec4 w = modelMatrix * vec4( position, 1. ); w.y += .9 * sin( time * .5 + shift ); gl_Position = projectionMatrix * viewMatrix * w; }',
        `uniform sampler2D map; uniform float fade; varying vec2 at; void main() { vec4 m = texture2D( map, at ); if ( m.a < .01 ) discard; vec3 t = m.rgb; gl_FragColor = vec4( ${LIGHT}, pow( m.a, 1.9 ) * fade ); }`,
        { map: { value: sheetMap }, time, fade: { value: 1 }, shift: { value: i * 1.7 } }, { transparent: false, blending: T.CustomBlending, blendSrc: T.SrcAlphaFactor, blendDst: T.OneMinusSrcAlphaFactor, side: T.DoubleSide }));
      card.position.set(...p.at); card.lookAt(eye); card.renderOrder = -1; card.frustumCulled = false; cards.add(card); far[id] = card;
    });
    scene.add(dome, dots, cards);
    camera.position.set(46, -80, 236); camera.lookAt(-6, 20, -40);
    renderer.setSize(2, 2, false); last.size(2, 2);
    await last.ready(scene, camera);
    if (!alive()) { close(); return null; }
    last.render(scene, camera);   // everything goes to the chip now, before anyone sees it
    // ---- one island at a time comes to life; the others stay pictures ----
    const ray = new T.Raycaster(), point = new T.Vector2();   // id -> { model, env, fade } or a promise
    const forget = (id) => {
      const it = lives[id]; delete lives[id];
      if (far[id]) { far[id].visible = true; far[id].material.uniforms.fade.value = 1; far[id].material.depthTest = true; far[id].renderOrder = -1; far[id].material.uniforms.shift.value %= 100; }
      if (!it?.model) return;
      if (it.twin) scene.remove(it.twin);
      scene.remove(it.model); it.model.traverse((o) => { o.geometry?.dispose(); o.material?.dispose(); }); it.env.dispose();
    };
    /** Her hall: a floor that mirrors it, a heart whose colour is hers, and nothing of the outside but her sky through the open roof. */
    function indoors(m, mark) {
      mark.fade = 1; m.visible = false;
      const glassy = [], twin = new T.Group(), up = m.matrix.clone();
      m.traverse((o) => { if (o.material) o.material.side = T.DoubleSide; if (o.material?.name === 'floor') { Object.assign(o.material, { transparent: true, opacity: 0.8 }); o.renderOrder = 3; glassy.push(o); } if (o.material?.name === 'heart') mark.heart = o.material; });
      m.traverse((o) => { if (o.isMesh && !glassy.includes(o) && !o.material.transparent) { const c = new T.Mesh(o.geometry, o.material); c.applyMatrix4(new T.Matrix4().copy(m.matrixWorld).invert().multiply(o.matrixWorld)); twin.add(c); } });
      twin.matrixAutoUpdate = false; twin.matrix.copy(up).multiply(new T.Matrix4().makeScale(1, -1, 1)); twin.visible = false; scene.add(twin); twin.updateMatrixWorld(true); mark.twin = twin;
      mark.full = mark.heart?.color.clone();
      // the light in the middle of her heart
      const light = new T.Mesh(new T.PlaneGeometry(1, 1), own('varying vec2 p; void main() { p = uv * 2. - 1.; vec4 c = viewMatrix * modelMatrix * vec4( 0., 0., 0., 1. ); c.z += 1.4; c.xy += position.xy * 9.; gl_Position = projectionMatrix * c; }',
        'uniform vec3 tint; varying vec2 p; void main() { float r = max( 0., 1. - length( p ) ); gl_FragColor = vec4( tint * ( r * r * .5 + pow( r, 9. ) * 7. ), 1. ); }', { tint: { value: new T.Color(1, 0.62, 0.9) } }, { blending: T.AdditiveBlending, transparent: true }));
      light.position.set(0, 10.6, 0); light.frustumCulled = false; light.renderOrder = 5; m.add(light); light.updateMatrixWorld(true); mark.light = light.material.uniforms.tint.value;
    }
    /** The island `id` is read, dressed and set exactly where its picture is; its shaders are ready before it is seen. */
    async function wake(id) {
      const p = places[id];
      if (!p?.live || !p.matrix || lives[id]) return;
      const mark = lives[id] = {}, info = await json(p.live), { scene: m } = await new GLTFLoader().loadAsync(new URL(info.file, new URL(p.live, base)).href);
      if (over || lives[id] !== mark) { m.traverse((o) => { o.geometry?.dispose(); o.material?.dispose(); }); return; }
      const room = new T.Scene(), made = dress(T, renderer, room, m, info.look), lift = p.lift ?? 1;
      m.getObjectByName('sky')?.removeFromParent();
      for (const x of paints(m)) if (x.isMeshStandardMaterial) { x.envMap = made.texture; x.envMapIntensity = lift; } else if (x.name === 'baked') x.color.multiplyScalar(lift);
      for (const s of info.staff ?? []) {   // they are there, at rest: nobody here plays at work
        const node = m.getObjectByName(s.node), work = m.getObjectByName(s.work), lamp = m.getObjectByName(s.lamp);
        node?.position.set(...s.rest.pos); node?.rotation.set(0, s.rest.yaw, 0, 'YXZ'); if (work) work.visible = false;
        const mirror = m.getObjectByName(`mirror_${s.id}`), body = m.getObjectByName(`body_${s.id}`); if (mirror && body && node) mirror.position.y = -2 * node.position.y - body.position.y;
        lamp?.traverse((o) => { if (o.material?.emissive?.getHex()) { o.material = o.material.clone(); o.material.emissiveIntensity *= 0.25; } });
      }
      m.matrixAutoUpdate = false; m.matrix.fromArray(p.matrix); m.visible = false; scene.add(m); m.updateMatrixWorld(true);
      await last.ready(scene, camera);
      if (over || lives[id] !== mark) { scene.remove(m); made.dispose(); m.traverse((o) => { o.geometry?.dispose(); o.material?.dispose(); }); return; }
      Object.assign(mark, { model: m, env: made, fade: 0, life: info.turn?.length || info.staff?.length ? living(T, m, info) : null }); m.visible = true;
      if (p.inside) { indoors(m, mark); return; }
      const card = far[id]; card.material.depthTest = false; card.renderOrder = 9;   // the picture lies over it and melts
      card.material.uniforms.shift.value += -time.value * 0.5 - card.material.uniforms.shift.value;   // it holds still while it does
    }
    model.updateMatrixWorld(true); const home = palace.staff?.length ? living(T, model, palace) : null, lifeOf = (id) => (id === 'palace' ? home : lives[id]?.life);
    const sky_ = falling(), shot = star(T, scene); let wow = null;
    /** Does this go about, or is it a picture in the floor? It is no ground then. */
    const goes = (o) => { for (let q = o; q; q = q.parent) if (q.userData.goes || q.name.startsWith('mirror')) return true; return false; };
    /** The ground of the place he is in, made quietly once it lives; only one is kept. */
    let ground = { id: null, f: null };
    function groundOf(id) {
      const body = id === 'palace' ? model : lives[id]?.model;
      if (!body) { if (ground.id !== id) ground = { id: null, f: null }; return null; }
      if (ground.id === id && ground.body === body) return ground.f;
      const mine = ground = { id, body, f: null }, parts = [], q = new T.Vector3();
      (async () => {
        const all = []; body.traverse((o) => { if (o.isMesh && o.geometry?.index && !AIRY.has(o.material.name) && !goes(o)) all.push(o); });
        for (const o of all) {
          const a = o.geometry.attributes.position, p = new Float32Array(a.count * 3);
          for (let i = 0; i < a.count; i++) { if (i % 20000 === 19999) { await new Promise((ok) => setTimeout(ok, 12)); if (over || ground !== mine) return; } q.fromBufferAttribute(a, i).applyMatrix4(o.matrixWorld); p[i * 3] = q.x; p[i * 3 + 1] = q.y; p[i * 3 + 2] = q.z; }
          parts.push({ p, i: o.geometry.index.array });
        }
        const f = await quietly(parts, () => !over && ground === mine); if (f && ground === mine) mine.f = f;
      })();
      return null;
    }
    return {
      camera, renderer, places,
      groundOf,
      /** What is under a point of the window on the place `id`: where it is, or null. */
      pointAt(id, x, y) {
        const f = groundOf(id); if (!f) return null;
        ray.setFromCamera(point.set(x, y), camera); const a = ray.ray.origin.toArray(), b = ray.ray.direction.clone().multiplyScalar(420).add(ray.ray.origin).toArray(), k = f.hit(a, b);
        return k < 1 ? a.map((v, i) => v + (b[i] - v) * k) : null;
      },
      /** This island lives, every other one is a picture again. */
      only(id) { for (const k of Object.keys(lives)) if (k !== id) forget(k); return wake(id).catch((e) => { if (!lives[id]?.model) forget(id); throw e; }); },   // not read: the next touch tries again
      awake: (id) => !!lives[id]?.model,
      scene,
      /** The people of this island, where they stand now. */
      folk: (id) => lifeOf(id)?.folk ?? [],
      /** Its life goes on: a little later than before. */
      live(id, dt, t, eye, still) { const s = still || places[id].inside || (id !== 'palace' && !lives[id]?.model) ? null : sky_.step(dt, places[id]); shot.set(s); wow = s?.at ?? null; lifeOf(id)?.step(dt, t, { feet: groundOf(id), eye, wow }); return wow; },
      /** In her hall, or out of it. */
      within(on) { const h = lives.hall; if (h?.model) { h.model.visible = on; h.twin.visible = on; } model.visible = cards.visible = !on; },
      /** Her heart takes the colour of how she is; it beats. */
      beat(mood, t, dt) { const h = lives.hall; if (!h?.heart) return; h.tint ??= new T.Color(1, 1, 1); h.tint.lerp(want.set(...(HEARTS[mood] ?? HEARTS.calm)), Math.min(1, dt * 0.8)); h.light.setRGB(1, 0.62, 0.9).multiply(h.tint); h.heart.color.copy(h.full).multiply(h.tint).multiplyScalar(0.9 + 0.16 * Math.sin(t * 1.5) ** 8 + 0.08 * Math.sin(t * 1.5 + 0.7) ** 8); },
      /** Is this point of the window on her palace's door? */
      atDoor(x, y) { const v = new T.Vector3(...places.palace.door).applyMatrix4(camera.matrixWorldInverse), deep = -v.z; if (deep < 2) return false; v.applyMatrix4(camera.projectionMatrix); const s = 1 / (deep * Math.tan((camera.fov * Math.PI) / 360)); return ((x - v.x) / ((6.5 * s) / camera.aspect)) ** 2 + ((y - v.y) / (7.5 * s)) ** 2 < 1; },
      melt(dt) { for (const [id, it] of Object.entries(lives)) if (it.model && it.fade < 1 && far[id]) { it.fade = Math.min(1, it.fade + dt / 0.9); far[id].material.uniforms.fade.value = 1 - smooth(0, 1, it.fade); far[id].material.uniforms.shift.value -= dt * 0.5; if (it.fade === 1) far[id].visible = false; } },
      /** The place under a point of the window (-1 to 1), nearest first, or null. */
      placeAt(x, y, not) {
        let best = null, close = Infinity; const v = new T.Vector3();
        for (const [id, p] of Object.entries(places)) {
          if (id === not || p.inside) continue;
          v.set(...p.at).applyMatrix4(camera.matrixWorldInverse); const deep = -v.z; if (deep < 5) continue;
          v.applyMatrix4(camera.projectionMatrix); const s = 1 / (deep * Math.tan((camera.fov * Math.PI) / 360));
          const wide = Math.max(0.04, p.w * 0.42 * s / camera.aspect), high = Math.max(0.05, p.h * 0.45 * s);
          if (((x - v.x) / wide) ** 2 + ((y - v.y) / high) ** 2 < 1 && deep < close) { best = id; close = deep; }
        }
        return best;
      },
      /** Ground he can stand on under a point of the window, or null. Walls between him and it stop him before them. */
      groundAt(x, y) {
        const bodies = [model, ...Object.values(lives).map((a) => a.model)].filter((b) => b?.visible), n = new T.Vector3();
        const first = (far) => { ray.far = far; return ray.intersectObjects(bodies, true).find((h) => h.face && !AIRY.has(h.object.material.name)); };
        const flat = (h) => n.copy(h.face.normal).transformDirection(h.object.matrixWorld).y > 0.75;
        ray.setFromCamera(point.set(x, y), camera);
        const hit = first(400);
        if (!hit || flat(hit)) return hit?.point.toArray() ?? null;
        const from = hit.point.clone().addScaledVector(ray.ray.direction, -1.8);   // a wall, a column: the ground before it
        ray.set(from, new T.Vector3(0, -1, 0));
        const under = first(45);
        return under && flat(under) ? under.point.toArray() : null;
      },
      /** Walking from `a` to `b` (his eye): how far he can go, 0 to 1. */
      free(a, b) {
        const bodies = [model, ...Object.values(lives).map((q) => q.model)].filter((b) => b?.visible), d = new T.Vector3(...b).sub(new T.Vector3(...a)), len = d.length();
        ray.set(new T.Vector3(...a), d.normalize()); ray.far = len + 2.4; const hit = ray.intersectObjects(bodies, true).find((h) => !AIRY.has(h.object.material.name));
        return hit ? clamp((hit.distance - 2.4) / len) : 1;
      },
      size(w, h, ratio) {
        renderer.setPixelRatio(1); renderer.setSize(Math.round(w * ratio), Math.round(h * ratio), false);
        last.size(Math.round(w * ratio), Math.round(h * ratio));
        px.value = ratio * (h / 900) * 1.05; camera.aspect = w / h; camera.fov = lens(w / h); camera.updateProjectionMatrix();
      },
      draw(t) { time.value = t; last.render(scene, camera); },
      close,
    };
  } catch (e) { close(); throw e; }
}
