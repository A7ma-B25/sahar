// Inside her: the air, her skin of grains seen from within, the rivers of stars, her islands from afar, and her palace alive in the middle.
// Places are those of the approved picture of her body (sahar-bakeoff/blender/being/body.py): x right, y up, z toward him.
import * as T from '../vendor/three/three.module.js';
import { GLTFLoader } from '../vendor/three/GLTFLoader.js';
import { dress, finish } from '../hq/look.js';
import { lens } from './logic.js';

const K = 2.4;   // one unit of her drawing
const PALACE = { at: [0, -112, 20], tilt: 0.1349, size: 1.7 }, HEART = [0, -96, 10];
const RIVERS = [[[-84, 100, -10], '#ff8cc6'], [[84, 100, -10], '#4fd9c8'], [[0, -27, 20], '#ff8a8a'], [[-128, -56, 0], '#ffc145'], [[-206, 22, 0], '#a6db6a'], [[206, 22, 0], '#9d86ff'], [[-108, -150, 30], '#9fd0ff'], [[108, -150, 30], '#ff9cf0'], [[130, -52, 0], '#ffb27a']];
const SKIN = ['#f6f0ff', '#dccbff', '#b79bff', '#8f78ff', '#6f68ff', '#8a62f5'].map((c) => new T.Color(c));
const LIFT = 2.4;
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
  const close = () => {
    if (over) return;
    over = true;
    scene.traverse((o) => { if (o.isLight) o.dispose(); o.geometry?.dispose(); if (o.material) { o.material.uniforms?.map?.value?.dispose(); o.material.dispose(); } });
    env?.dispose(); last?.dispose(); renderer.dispose(); renderer.forceContextLoss();
  };
  try {
    const json = (n) => fetch(base + n).then((r) => r.json());
    const [palace, far, sheet, air, { scene: model }] = await Promise.all([json('palace.json'), json('far.json'), picture(base + 'far.webp'), picture(base + 'sky.webp'), new GLTFLoader().loadAsync(base + 'palace.glb')]);
    if (!alive()) { close(); return null; }
    last = finish(T, renderer, palace.look);
    env = dress(T, renderer, scene, model, palace.look);
    scene.background = null;
    // Inside her it is lighter than on its own map: as bright as in the approved picture.
    scene.environmentIntensity *= LIFT; scene.traverse((o) => { if (o.isLight) o.intensity *= LIFT; });
    model.traverse(({ material: m }) => { if (m?.name === 'baked') m.color.multiplyScalar(LIFT); });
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
    // the other islands: pictures, each turned to the middle of his way
    const islands = texture(sheet), n = far.length, at = new Float32Array(n * 12), uv = new Float32Array(n * 8), ix = [], v = new T.Vector3(), eye = new T.Vector3(39, -70, 174), turn = new T.Matrix4(), up = new T.Vector3(0, 1, 0);
    far.forEach((d, i) => {
      const mid = new T.Vector3(...d.at); turn.lookAt(eye, mid, up);
      [[-1, -1], [1, -1], [1, 1], [-1, 1]].forEach(([a, b], j) => { v.set((a * d.w) / 2, (b * d.h) / 2, 0).applyMatrix4(turn).add(mid); at.set(v.toArray(), (i * 4 + j) * 3); uv.set([d.uv[a < 0 ? 0 : 2], d.uv[b < 0 ? 1 : 3]], (i * 4 + j) * 2); });
      ix.push(i * 4, i * 4 + 1, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 3);
    });
    islands.minFilter = T.LinearFilter; islands.generateMipmaps = false;
    const cards = new T.BufferGeometry(); cards.setAttribute('position', new T.BufferAttribute(at, 3)); cards.setAttribute('uv', new T.BufferAttribute(uv, 2)); cards.setIndex(ix);
    const isles = new T.Mesh(cards, own('varying vec2 at; uniform float time; void main() { at = uv; vec3 p = position; p.y += .9 * sin( time * .5 + floor( float( gl_VertexID ) / 4. ) * 1.7 ); gl_Position = projectionMatrix * modelViewMatrix * vec4( p, 1. ); }',
      `uniform sampler2D map; varying vec2 at; void main() { vec4 m = texture2D( map, at ); if ( m.a < .01 ) discard; vec3 t = m.rgb; gl_FragColor = vec4( ${LIGHT}, pow( m.a, 1.9 ) ); }`, { map: { value: islands }, time }, { transparent: false, blending: T.CustomBlending, blendSrc: T.SrcAlphaFactor, blendDst: T.OneMinusSrcAlphaFactor, side: T.DoubleSide }));
    isles.renderOrder = -1; isles.frustumCulled = false;
    scene.add(dome, dots, isles);
    camera.position.set(46, -80, 236); camera.lookAt(-6, 20, -40);
    renderer.setSize(2, 2, false); last.size(2, 2);
    await last.ready(scene, camera);
    if (!alive()) { close(); return null; }
    last.render(scene, camera);   // everything goes to the chip now, before anyone sees it
    return {
      camera, renderer,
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
