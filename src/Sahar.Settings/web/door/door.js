// The door: he touches her, she opens, and he is inside her. There he goes round a place, to another island, and on foot; she has her own
// evening (free.js) and comes when he touches her. A touch on her beside him, or Esc step by step, brings her back. One window for one visit.
// The host sends {t:'show'|'update'|'place'|'hide'}; the page answers {t:'ready'|'measured'|'shown'|'event'}. The model: where her drawing
// stands on this window (x, y, size), `busy` (her brain is working), `mood` (her heart's own word), `leave` (bring her back).
import * as T from '../vendor/three/three.module.js';
import { HER } from '../browser/her-name.js';
import { mount } from '../js/sahar-preview.js';
import { ratioFor, meter } from '../hq/logic.js';
import { openAir } from './air.js';
import { openWorld, grains as made, onHer, outline, tint } from './world.js';
import { FEW, MANY, clamp, closing, lens, mix, mix3, opening, slot, smooth, way } from './logic.js';
import { beside, live } from './free.js';
import { herself } from './her.js';
import { NAMES, TALL, rig } from './travel.js';
import { openSound } from './sound.js';

const web = window.chrome?.webview, post = (m) => web?.postMessage(m), el = (id) => document.getElementById(id);
const worldCanvas = el('world'), airCanvas = el('air'), her = el('her'), base = new URL('./', import.meta.url).href;
const BODY = { x: 150, y: 170 };   // the middle of her body in her drawing (300 wide)
const SIZE = 12.5, STANDS = 5.4, FLIES = 7.4;   // how big her drawing is before her palace (45 high), where she must not be lost, and among the people of an island
document.title = HER.pet;

let show = null, model = null, still = false, phase = 'wait', world = null, air = null, wants = true, gone = false;
let began = 0, ready = null, left = 0, raf = 0, last = 0, walk = 0, awake = true, places = null, trip = null, her_ = null, spotNow = null;
const frames = meter(), camera = new T.PerspectiveCamera(50, 1.6, 1, 1500), v = new T.Vector3();
const Y = new T.Vector3(0, 1, 0), up = new T.Vector3(0, 1, 0), tip = new T.Quaternion(), level = new T.Quaternion(); let lean = 0;
const now = () => performance.now() / 1000;
const drawing = new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = no; i.src = 'sahar/sahar.svg'; });

/** His eye now: on the way in as in the film, and then wherever he goes. */
function look(cam, dt = 0) {
  const at = trip ? trip.step(dt, world?.groundOf(trip.id)) : way(clamp(walk));
  // An island leans a little towards him: on foot he stands as its people do, upright on its ground.
  const m = world?.places[trip?.id]?.matrix; lean += ((trip?.mode === 'foot' && trip.id !== 'hall' ? 1 : 0) - lean) * Math.min(1, dt * 2.2);
  if (m) up.set(m[4], m[5], m[6]).normalize(); else if (trip?.id === 'palace') up.set(0, 0.9909, 0.1345); level.setFromUnitVectors(Y, up); tip.identity(); if (lean > 0.001) tip.slerp(level, lean);
  cam.up.copy(Y).applyQuaternion(tip); cam.position.set(...at.pos); v.set(...at.look).sub(cam.position).applyQuaternion(tip).add(cam.position); cam.lookAt(v); cam.updateMatrixWorld(); spotNow = { pos: at.pos, look: v.toArray() };
}

/** Where every grain belongs on the window when he looks as he does now. What is behind him flies out past the edge. */
function aim(count) {
  const w = innerWidth, h = innerHeight, to = new Float32Array(count * 2), { p } = places;
  camera.aspect = w / h; camera.fov = lens(w / h); camera.updateProjectionMatrix(); look(camera);
  for (let i = 0; i < count; i++) {
    v.fromArray(p, i * 3).applyMatrix4(camera.matrixWorldInverse);
    const front = v.z < -1;
    v.applyMatrix4(camera.projectionMatrix);
    to[i * 2] = clamp(((front ? v.x : -v.x) * 0.5 + 0.5) * w, -w, 2 * w);
    to[i * 2 + 1] = clamp((0.5 - (front ? v.y : -v.y) * 0.5) * h, -h, 2 * h);
  }
  return to;
}

async function begin(m) {
  show = m; model = m.model; still = !!m.still;
  const img = await drawing, w = innerWidth, h = innerHeight, unit = Math.max(0.8, Math.min(w / 1280, h / 800)), n = 300, seen = new OffscreenCanvas(n * 2, n * 2), x = seen.getContext('2d', { willReadFrequently: true });
  x.drawImage(img, 0, 0, n * 2, n * 2);
  const px = x.getImageData(0, 0, n * 2, n * 2).data, body = [], from = new Float32Array(MANY * 2), ca = new Uint8Array(MANY * 4), cb = new Uint8Array(MANY * 4), seeds = new Float32Array(MANY * 2);
  for (let i = 0; i < n * n * 4; i++) { const a = (i % (n * 2)) / 2, b = i / (n * 4); if (px[i * 4 + 3] > 200 && a > 66 && a < 234 && b > 34 && b < 246) body.push(i); }   // herself, not her moon
  // the grains he will see are the grains of her world itself: her skin and the rivers before him, and some for her palace
  const pool = made(MANY * 0.76, MANY * 0.24), order = [], p = new Float32Array(MANY * 3), c = new T.Color();
  camera.aspect = w / h; camera.fov = lens(w / h); camera.updateProjectionMatrix(); look(camera);
  for (let i = 0; i < MANY; i++) {
    const j = (i * 7919) % MANY;   // skin and rivers mixed
    v.fromArray(pool.p, j * 3).project(camera);
    if (v.z < 1 && Math.abs(v.x) < 1.1 && Math.abs(v.y) < 1.1) order.push(j);
  }
  for (let i = 0; i < MANY; i++) {
    if (i % 14 && order.length) { const j = order[i % order.length]; p.set(pool.p.subarray(j * 3, j * 3 + 3), i * 3); c.setRGB(...pool.c.subarray(j * 3, j * 3 + 3)); }
    else { const a = Math.random() * 6.283, y = Math.random(), r = (1 - y) * 42 * Math.sqrt(Math.random()); p.set([r * Math.cos(a), -112 + y * y * 46, 20 + r * Math.sin(a)], i * 3); c.setRGB(0.9, 0.72, 0.85); }
    c.convertLinearToSRGB();
    const top = Math.max(1, c.r, c.g, c.b), k = body[(Math.random() * body.length) | 0], s = model.size / n;
    cb.set([(c.r / top) * 255, (c.g / top) * 255, (c.b / top) * 255, 255], i * 4);
    ca.set([px[k * 4], px[k * 4 + 1], px[k * 4 + 2], 255], i * 4);
    from.set([model.x + (((k % (n * 2)) + Math.random()) / 2) * s, model.y + ((((k / (n * 2)) | 0) + Math.random()) / 2) * s], i * 2);
    seeds.set([Math.random(), Math.random()], i * 2);
  }
  places = { p };
  air = openAir(airCanvas, { from, to: aim(MANY), ca, cb, seeds, unit: unit * clamp(model.size / 250, 0.55, 1.4), centre: [model.x + (BODY.x * model.size) / 300, model.y + (BODY.y * model.size) / 300] });
  load(pool);
  fit();
  face = await mount(her.firstElementChild, { size: 300, reduced: () => still });
  stand(model.x, model.y, model.size, 1, 0);   // she stands exactly where he left her
  await Promise.race([loading, new Promise((r) => setTimeout(r, 2500))]);   // smooth from the first grain; a slow computer waits in the night instead
  post({ t: 'measured', seq: show.seq, w: 1, h: 1 });
}

/** Her drawing on the window: its corner, its width, how clear, how bright round her. */
function stand(x, y, size, clear, glow, tilt = 0) {
  her.style.transform = `translate(${x.toFixed(2)}px, ${y.toFixed(2)}px) scale(${(size / 300).toFixed(4)}) rotate(${tilt.toFixed(4)}rad)`;
  her.style.opacity = clear.toFixed(3);
  her.style.setProperty('--glow', glow.toFixed(3));
}

/** Her drawing at a point of her world (her feet when `down`, else the middle of her body), and her touch on the window over it. */
function put(at, o, dt, clear, tilt = 0, { lift = 0, down = false, soft = 0, way = null, glance = 0, air = 1, what = null } = {}) {
  if (still) { lift = soft = 0; way = null; tilt = 0; }   // he asked for little motion: she goes about without hopping
  const cam = world?.camera ?? camera, inside = !!self_?.seen && phase === 'in';
  // Her size changes only while she flies or leaps, never where she stands.
  const goal = trip && down ? STANDS : what === 'lead' || (trip && air < 1) ? (world.groundOf(trip.id) && what !== 'lead' ? mix(FLIES, STANDS, smooth(0, 1, air)) : FLIES) : trip && trip.id !== 'palace' ? FLIES : SIZE;
  big += (goal - big) * Math.min(1, dt * (down ? 9 : 3.2));
  const feet = down ? at : [at[0], at[1] - big * 0.14, at[2]], eye = cam.position.toArray(), far = Math.hypot(...feet.map((q, i) => q - eye[i]));
  // She leans into her way, turns a little to where she goes, and looks there.
  if (way) { v.set(...way).transformDirection(cam.matrixWorldInverse); const fast = Math.hypot(...way), side = v.x * Math.min(1, fast / 6); leaning += (side - leaning) * Math.min(1, dt * 7); quick = clamp((fast - 7) / 20) * +!down; tilt -= leaning * (down ? 0.13 : 0.24); soft += down ? 0 : clamp(fast / 260, 0, 0.1); face?.look(clamp(leaning * 1.3 + glance, -1, 1), v.y * -0.4 * Math.min(1, fast / 10), leaning); }
  if (self_) self_.set(o, { at: feet, lift, size: big, clear, tilt, far, ground: down, up: trip && trip.id !== 'hall' ? level : null, soft, narrow: 0.1 * Math.abs(leaning), quick });
  const chest = [feet[0], feet[1] + lift + big * 0.25, feet[2]], g = trip && world?.groundOf(trip.id), shut = g ? g.hit(eye, chest) < 0.985 : false;
  v.set(...chest).applyMatrix4(cam.matrixWorldInverse);
  const deep = -v.z, size = deep > 2 ? Math.min(innerHeight * 0.9, (big * innerHeight) / (2 * Math.tan((lens(innerWidth / innerHeight) * Math.PI) / 360) * deep)) : 0;
  v.applyMatrix4(cam.projectionMatrix);
  const x = (v.x * 0.5 + 0.5) * innerWidth, y = (0.5 - v.y * 0.5) * innerHeight;
  her.classList.toggle('within', inside);   // the world draws her: the page keeps only her touch
  stand(x - (150 * size) / 300, y - (163 * size) / 300, Math.max(1, size), deep > 2 ? clear : 0, 0.75 + 0.2 * Math.sin(o * 1.7), tilt);
  her.style.pointerEvents = clear < 0.3 || shut ? 'none' : '';   // unseen, she takes no touch
}
let self_ = null, big = SIZE, wow = null, face = null, leaning = 0, quick = 0, beside_ = null, waits = 0;
/** The way in: she walks before him, from his side to the steps of her palace. */
function ahead(o, dt, clear) {
  const e = smooth(0, 1, walk), a = v.set(9.5, -8, -44).applyMatrix4(camera0()).toArray(), at = mix3(a, [29, -92, 52], e);
  at[1] += 9 * Math.sin(e * 3.1416) + 0.7 * Math.sin(o * 2.1) * (0.4 + 0.6 * e); at[0] += 7 * Math.sin(e * 3.1416);
  put(at, o, dt, clear, -0.08 * Math.sin(e * 3.1416)); last_ = at;
}
let last_ = [29, -92, 52];
/** Inside, by herself. While they travel she flies before him. */
function lives(o, dt) {
  const p = world.places[trip.id]; let lead = null;
  // With him all the way, and until he sees the island from above and it has ground for her to come down on.
  waits = trip.mode === 'fly' ? 0 : waits + dt;
  if ((trip.mode === 'fly' && going) || (beside_ && !passing && waits < 6 && trip.mode === 'round' && (waits < 2.3 || !world.groundOf(trip.id)))) {
    beside_ ??= beside(v.set(...her_.at).applyMatrix4(world.camera.matrixWorldInverse).toArray()); const wide = Math.min(1, (innerWidth / innerHeight) / 1.6), c = beside_.step(dt, trip.mode === 'fly' ? trip.k : 1, clamp(waits / 1.2));
    lead = v.set(c[0] * wide, c[1], c[2]).applyMatrix4(world.camera.matrixWorld).toArray();
  } else beside_ = null;
  const folk = world.folk(trip.id), now_ = her_.step(dt, { place: { ...p, floor: trip.id === 'palace' ? -108 : p.floor }, eye: spotNow.pos, look: spotNow.look, lead, wow, feet: trip.mode === 'fly' && going ? null : world.groundOf(trip.id), folk, state: { mood: model.mood, hour: new Date().getHours(), busy: model.busy } });
  her.dataset.what = now_.what; her.dataset.down = now_.down; put(now_.at, o, dt, 1, 0, now_);
}
let going = false, passing = false, turnBack = null, homeNext = false;   // Esc before the door is open; Esc in the air
const pause = (ms) => new Promise((r) => setTimeout(r, ms));
const HALL = { in: [0, -106.5, 27.6], stop: [0, -106.5, 21.5], look: [0, -99.4, 8] };
/** Her palace's door opens: to it, into the light, and he stands in her hall. She goes in before him. */
async function indoors() {
  if (passing || going || trip.id !== 'palace') return;
  passing = true;
  try {
    const read = world.only('hall').catch(() => {}), [x, y, z] = world.places.palace.door, near = [x + 2.5, y - 4, z + 9];
    trip.walk(near, spotNow.pos); her_.to([x, y, z + 2]);
    const no = await Promise.race([pause(1500).then(() => Promise.race([read, pause(8000)])).then(() => false), new Promise((r) => { turnBack = () => r(true); })]);
    turnBack = null;
    if (phase !== 'in') return;
    if (no || !world?.awake('hall')) { trip.go('palace', spotNow.pos); return; }   // he changed his mind, or the hall could not be read
    el('light').classList.add('on'); await pause(520); if (phase !== 'in') return;
    world.within(true); trip.enter('hall', HALL.in, HALL.stop, HALL.look); her_ = live([3.2, -101, 14]);
    await pause(180);
  } finally { el('light').classList.remove('on'); passing = false; turnBack = null; }
}
async function outdoors() {
  if (passing) return;
  passing = true;
  try { el('light').classList.add('on'); await pause(520); if (phase !== 'in') return; world.within(false); const [x, y, z] = world.places.palace.door; trip.leave('palace', [x + 5, y + 7, z + 26]); her_ = live([x + 9, y + 2, z + 10]); await pause(150); world?.only('palace').catch(() => {}); }
  finally { el('light').classList.remove('on'); passing = false; }
}
function settle() {   // he takes the way from here on
  if (trip) return;
  trip = rig(world.places); her_ = live(last_);
  if (walk < 1) trip.seed(spotNow.pos, spotNow.look);
}
function travel(id) {
  settle(); if (id === trip.id && trip.mode === 'round') return false;
  if (!trip.go(id, spotNow.pos)) return false;
  going = true; world.only(id).catch(() => post({ t: 'event', seq: show.seq, kind: 'far' }));   // it stays a picture: he can still go there
  return true;
}
/** Every place has its name; hers is named after her. */
const named = (id) => NAMES[id] ?? `قصر ${HER.pet}`;
/** The little one in the corner: her own shape, a light for every place in her, a ring where he is. A touch on a light takes him there. */
function corner() {
  const box = [-104, 44, 208, 180], nav = el('map'); nav.setAttribute('aria-label', 'وين بدك تروح');
  nav.innerHTML = `<svg viewBox="${box.join(' ')}" aria-hidden="true"><path d="M0 58C-3 50 -10 46 -16 48C-14 55 -7 59 0 58C2 49 8 44 15 46C13 54 7 58 0 58" fill="#8fe0a8"/><path d="${outline()}" fill="rgba(226,210,255,.2)" stroke="#e9dcff" stroke-width="1.6"/></svg>`;
  for (const [id, p] of Object.entries(world.places)) {
    if (p.inside) continue;
    const b = document.createElement('button'), [x, y] = onHer(p.at); b.type = 'button'; b.dataset.id = id; b.setAttribute('aria-label', named(id));
    b.style.cssText = `left:${(((x - box[0]) / box[2]) * 100).toFixed(1)}%;top:${(((y - box[1]) / box[3]) * 100).toFixed(1)}%;--c:${id === 'palace' ? '#fff3d6' : tint(p.at)}`;
    for (const k of ['pointerenter', 'focus']) b.addEventListener(k, () => { const q = b.getBoundingClientRect(); call_(named(id), q.right + 14, q.top + q.height / 2, false); });
    for (const k of ['pointerleave', 'blur']) b.addEventListener(k, () => call_(null));
    b.addEventListener('click', () => toPlace(id)); nav.append(b);
  }
  const b = document.createElement('button'), say = () => { b.textContent = sound.on ? '♪' : '♪̸'; b.classList.toggle('off', !sound.on); b.setAttribute('aria-label', sound.on ? 'سكّت الصوت' : 'شغّل الصوت'); }; b.type = 'button'; b.className = 'note'; b.addEventListener('click', () => { sound.start(); sound.press(); say(); }); say(); nav.append(b);
}
/** Straight to a place from wherever he is, out of her hall first if he is in it. */
async function toPlace(id) {
  if (phase !== 'in' || passing) return;
  settle(); if (trip.id === 'hall') { await outdoors(); if (phase !== 'in' || trip?.id === 'hall') return; if (id === 'palace') return; }
  if (trip.id === id && trip.mode === 'foot') trip.go(id, spotNow.pos); else if (!going) travel(id);
}
let told = null;
const sound = openSound();
for (const k of ['pointerdown', 'keydown']) addEventListener(k, () => { if (phase === 'in') sound.start(); }, { capture: true });
/** A name beside a point of the window (under it, in the middle, when he has just arrived); null takes it away. */
function call_(text, x = 0, y = 0, middle = true) {
  const n = el('name'); clearTimeout(told); n.classList.toggle('on', !!text); if (!text) return;
  n.textContent = text; const w = n.offsetWidth; n.style.transform = `translate(${clamp(middle ? x - w / 2 : x, 8, innerWidth - w - 8).toFixed()}px, ${clamp(y - n.offsetHeight / 2, 8, innerHeight - 50).toFixed()}px)`;
}
/** Every touch is answered: a ring where he goes, a small shake where there is nothing to stand on. */
function mark(x, y, yes) { const m = el('mark'); m.className = ''; m.style.transform = `translate(${x}px, ${y}px)`; void m.offsetWidth; m.className = yes ? 'yes' : 'no'; }
const start = new T.PerspectiveCamera();
function camera0() { const f = way(0); start.position.set(...f.pos); start.lookAt(...f.look); start.updateMatrixWorld(); return start.matrixWorld; }

let loading = null;
function load(pool) {
  loading = openWorld(worldCanvas, base, pool, () => wants && !gone).then((w) => {
    if (!w) return;
    if (!wants) { w.close(); return; }
    world = w; self_ = herself(T, w.scene, her.querySelector('svg')); corner(); fit(); look(world.camera); world.draw(0);
    ready = began ? now() - began : 0;
  }).catch(() => { post({ t: 'event', seq: show.seq, kind: 'lost' }); leave(); });
}

function fit() {
  const w = innerWidth, h = innerHeight, ratio = ratioFor(w, h, devicePixelRatio);
  air?.size(w, h, ratio); world?.size(w, h, ratio);
}

function tick(ms) {
  raf = 0;
  if (gone || !awake) return;
  raf = requestAnimationFrame(tick);
  const gap = slot({ busy: model.busy, world: phase === 'in' || (phase === 'open' && !worldCanvas.hidden) });
  if (last && ms - last < gap - 4) return;
  const t = now(), dt = Math.min(0.4, last ? (ms - last) / 1000 : 0.016);
  if (last) frames.add(ms, ms - last);
  last = ms;
  if (phase === 'open') {
    const o = t - began, s = opening(o, ready);
    if (ready === null && o > 15) { leave(); return; }   // her world will not come: he is not left in the night
    walk = still ? smooth(0, 0.01, s.walk) : s.walk;
    worldCanvas.hidden = !s.world;
    if (s.world) { look(world.camera); world.draw(t); }
    air.draw(s, t, Math.round(mix(FEW, MANY, clamp((o - 0.4) / 1.6))));
    if (s.her > 0) stand(model.x, model.y, model.size, s.her, 0);
    else if (s.world) ahead(t, dt, smooth(0.35, 1.25, s.walk * 6 + 0.4));
    if (s.done) { phase = 'in'; post({ t: 'event', seq: show.seq, kind: 'inside' }); airCanvas.hidden = true; her.classList.add('here'); her.tabIndex = 0; }
  } else if (phase === 'in') {
    const s = opening(t - began, ready); walk = still ? 1 : s.walk;
    if (walk >= 1) settle();
    if (trip && trip.mode !== 'fly') going = false;
    if (homeNext && !going) { homeNext = false; if (trip.id !== 'palace') travel('palace'); }
    if (trip && world.awake(trip.id)) trip.lift();
    steer(); where();
    look(world.camera, dt); world.melt(dt); world.beat(model.mood, t, dt); if (trip) wow = world.live(trip.id, dt, t, spotNow.pos, still || trip.mode === 'fly'); world.draw(t); if (trip) lives(t, dt); else ahead(t, dt, 1);
  } else if (phase === 'back') {
    const o = t - left, s = closing(o);
    if (s.world && world) { look(world.camera); world.draw(t); } else worldCanvas.hidden = true;
    air.draw(s, t, Math.round(mix(MANY, FEW, clamp((o - 0.6) / 1.2))));
    if (s.her > 0) stand(model.x, model.y, model.size, s.her, 0); else her.style.opacity = String(1 - smooth(0, 0.3, o));
    if (s.done) home();
  }
}

let here_ = null;
/** The corner says where he is; the name of a place is told once when he comes to it. */
function where() {
  const id = trip?.id === 'hall' ? 'palace' : trip?.id ?? 'palace', on = !passing, key = `${id}${going}`; sound.place(trip?.id ?? 'palace'); sound.hush(!!model.quiet);
  el('map').classList.toggle('on', on); if (key === here_) return; const first = here_ === null; here_ = key;
  for (const b of el('map').querySelectorAll('button[data-id]')) b.classList.toggle('now', b.dataset.id === id);
  if (!going && !first) { call_(named(id), innerWidth / 2, innerHeight * 0.88); told = setTimeout(() => call_(null), 2600); }
}
/** She stands where he left her. */
function home() {
  phase = 'home';
  air?.draw({ night: 0, whole: 0, grains: 0 }, 0, 0); stand(model.x, model.y, model.size, 1, 0);
  post({ t: 'event', seq: show.seq, kind: 'home' }); end();
}

/** Bring her back: from inside, or from half way in. */
function leave() {
  if (phase === 'wait') { phase = 'home'; post({ t: 'event', seq: show?.seq ?? 0, kind: 'home' }); end(); return; }
  if (phase === 'back' || phase === 'home') return;
  const o = now() - began, inside = phase === 'in' || opening(o, ready).world;
  phase = 'back'; el('map').classList.remove('on'); call_(null); release(); post({ t: 'event', seq: show.seq, kind: 'leaving' }); her.classList.remove('here', 'within'); self_?.hide(); sound.close(); her.tabIndex = -1; airCanvas.hidden = false;
  if (inside) { look(world.camera); air.aim(aim(MANY)); left = now(); } else left = now() - 0.5 - (1 - clamp(o / 2.1)) * 1.2;   // not in yet: the rest of the way back only
  wants = false;
  if (awake) wake(); else home();   // nobody sees the way back
}
function end() { wants = false; self_?.close(); self_ = null; world?.close(); world = null; worldCanvas.hidden = true; }

function wake() { if (awake && !gone && !raf && phase !== 'wait' && phase !== 'home') { last = 0; frames.rest(); raf = requestAnimationFrame(tick); } }
document.addEventListener('visibilitychange', () => { awake = !document.hidden; if (awake) wake(); else { cancelAnimationFrame(raf); raf = 0; if (phase === 'back') home(); } });
addEventListener('resize', fit);
/** One step back: off the ground, to her palace, and then to his screen. */
function back() {
  if (passing) { turnBack?.(); return; }
  if (phase === 'in' && trip) { if (trip.id === 'hall') { outdoors(); return; } if (trip.mode === 'foot') { trip.go(trip.id, spotNow.pos); return; } if (trip.id !== 'palace') { if (going) homeNext = true; else travel('palace'); return; } }
  leave();
}
/** Keys by their place on the keyboard: the same in Arabic and in English. */
const KEYS = { ArrowUp: 'up', KeyW: 'up', ArrowDown: 'down', KeyS: 'down', ArrowLeft: 'left', ArrowRight: 'right', KeyA: 'west', KeyD: 'east' }, down = new Set();
const release = () => { down.clear(); if (held) held.long = false; trip?.hold({ on: 0, side: 0, turn: 0 }); };
addEventListener('keydown', (e) => {
  if (e.key === 'Escape') { e.preventDefault(); back(); return; }
  if (phase !== 'in' || e.ctrlKey || e.altKey || e.metaKey) return;
  if (KEYS[e.code]) { e.preventDefault(); settle(); down.add(KEYS[e.code]); }
  else if (e.key === '+' || e.key === '=' || e.key === '-') { settle(); trip.wheel(e.key === '-' ? 160 : -160); }
});
addEventListener('keyup', (e) => { down.delete(KEYS[e.code]); });
addEventListener('blur', () => release());
/** What is held down, key or finger, every picture. */
function steer() {
  if (!trip) return;
  if (passing) { trip.hold({ on: 0, side: 0, turn: 0 }); return; }   // through a door the way is hers
  const is = (k) => +down.has(k), finger = held?.long && trip.mode === 'foot';
  trip.hold({ on: finger ? 1 : is('up') - is('down'), side: is('east') - is('west'), turn: finger ? (Math.abs(held.x / innerWidth - 0.5) < 0.08 ? 0 : (held.x / innerWidth - 0.5) * 1.6) : is('right') - is('left') });
  if (is('up') && trip.mode === 'round' && trip.close) { const g = world.pointAt(trip.id, 0, -0.15), f = world.groundOf(trip.id); if (f && !(g && land(g))) { const any = f.any(world.places[trip.id].at); if (any) land(any); } }
}
/** Down to the ground at a point of it, or before the thing that is there. False when nobody can stand there. */
function land(p) {
  const f = world.groundOf(trip.id), flat = f.under(p[0], p[2], p[1] + 0.4, p[1] - 0.4) !== null && f.yard(p) === 1;   // a roof's edge, a table: a thing to look at, not ground
  if (flat && trip.mode === 'foot') { trip.walk(along(f, p), spotNow.pos); return true; }
  const s = flat ? f.land(p, world.places[trip.id].at) : f.before(p, spotNow.pos); if (!s) return false;
  trip.walk(trip.mode === 'foot' ? along(f, s.at) : s.at, spotNow.pos, { yaw: s.yaw, pitch: s.pitch ?? -0.06 }); return true;
}
/** On foot: as far towards `to` as the ground lets him. */
function along(f, to) {
  let g = [spotNow.pos[0], spotNow.pos[1] - TALL, spotNow.pos[2]];
  for (let i = 0; i < 160; i++) { const d = [to[0] - g[0], to[2] - g[2]], n = Math.hypot(...d); if (n < 0.3) break; const k = Math.min(0.5, n) / n, q = f.walk(g, d[0] * k, d[1] * k); if (!q || Math.hypot(to[0] - q[0], to[2] - q[2]) > n - 0.02) break; g = q; }
  return g;
}
let held = null;
const at = (e) => [(e.clientX / innerWidth) * 2 - 1, 1 - (e.clientY / innerHeight) * 2];
let over_ = false, pulled = false;   // a pull that began on her is a pull, not a touch
for (const el of [worldCanvas, her]) el.addEventListener('pointerdown', (e) => { if (phase === 'in' && e.button === 0) { held = { x: e.clientX, y: e.clientY, moved: false, long: false, on: el }; const h = held; setTimeout(() => { if (held === h && !h.moved && h.on === worldCanvas && phase === 'in') { h.long = true; if (trip?.mode !== 'foot') touch(...at(e)); } }, 380); pulled = false; el.setPointerCapture(e.pointerId); } });
for (const el of [worldCanvas, her]) el.addEventListener('pointermove', (e) => {
  if (!held) {
    if (phase !== 'in' || !world) return;
    const here = trip?.id ?? 'palace', far = here === 'hall' || e.currentTarget !== worldCanvas ? null : world.placeAt(...at(e), here), door = here === 'palace' && world.atDoor(...at(e));
    worldCanvas.classList.toggle('there', door || !!far);
    if (!going && (far || door)) { over_ = true; call_(far ? named(far) : 'ادخل', e.clientX, e.clientY - 46); } else if (over_) { over_ = false; call_(null); }
    return;
  }
  if (held.long) { held.x = e.clientX; held.y = e.clientY; return; }   // he walks where he points
  if (!held.moved && Math.hypot(e.clientX - held.x, e.clientY - held.y) < 6) return;
  if (!held.moved) { held.moved = pulled = true; settle(); worldCanvas.classList.add('turning'); }
  trip.drag((e.clientX - held.x) / innerWidth, (e.clientY - held.y) / innerHeight); held.x = e.clientX; held.y = e.clientY;
});
for (const el of [worldCanvas, her]) el.addEventListener('pointerup', (e) => { const h = held; held = null; worldCanvas.classList.remove('turning'); if (h && !h.moved && !h.long && h.on === worldCanvas && phase === 'in') touch(...at(e)); });
worldCanvas.addEventListener('pointercancel', () => { held = null; worldCanvas.classList.remove('turning'); });
/** A touch: the ground under it if he is near enough to stand there, else the island he means. */
function touch(x, y) {
  settle(); if (going || passing) return;
  if (trip.id === 'palace' && world.atDoor(x, y)) { indoors(); return; }
  const point = world.pointAt(trip.id, x, y) ?? (world.groundOf(trip.id) ? null : world.groundAt(x, y)), far = trip.id === 'hall' ? null : world.placeAt(x, y, trip.id), ring = (yes) => mark(((x + 1) / 2) * innerWidth, ((1 - y) / 2) * innerHeight, yes);
  if (point && !(far && Math.hypot(...point.map((q, i) => q - spotNow.pos[i])) > 190)) {
    if (!world.groundOf(trip.id)) { trip.walk(point, spotNow.pos); ring(true); } else ring(land(point));
  } else if (far) { ring(true); travel(far); } else ring(false);
}
for (const el of [worldCanvas, her]) el.addEventListener('wheel', (e) => { if (phase !== 'in') return; settle(); if (passing) return; if (trip.wheel(e.deltaY, e.deltaY < 0 && trip.mode === 'round' ? world.pointAt(trip.id, ...at(e)) : null)) { if (trip.id === 'hall') outdoors(); else trip.go(trip.id, spotNow.pos); } }, { passive: true });
worldCanvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); if (wants) { post({ t: 'event', seq: show.seq, kind: 'lost' }); leave(); } });
/** A touch on her: beside him, they go back to his screen; far off, she comes. */
her.addEventListener('click', () => {
  if (phase !== 'in' || pulled) return;
  const far = trip ? Math.hypot(...her_.at.map((q, i) => q - spotNow.pos[i])) : 0; if (!trip || her_.what === 'near' || far < (trip.mode === 'foot' ? 11 : trip.id === 'palace' ? 62 : 0)) leave(); else her_.call();
});

function hear(m) {
  if (m.t === 'show' && !show) begin(m).catch(() => post({ t: 'event', seq: m.seq, kind: 'close' }));
  else if (m.t === 'update' && show && m.model) { if ('busy' in m.model) model.busy = !!m.model.busy; if (m.model.mood) model.mood = m.model.mood; if ('quiet' in m.model) model.quiet = !!m.model.quiet; if (m.model.leave) leave(); }
  else if (m.t === 'place' && phase === 'wait') {
    // Her picture is on the window; the engine takes hers away when it hears 'open', and only then she scatters.
    requestAnimationFrame(() => requestAnimationFrame(() => { post({ t: 'shown', seq: m.seq }); post({ t: 'event', seq: m.seq, kind: 'open' }); setTimeout(() => { if (phase !== 'wait') return; phase = 'open'; began = now(); wake(); }, 60); }));
  } else if (m.t === 'hide') { gone = true; cancelAnimationFrame(raf); end(); air?.close(); air = null; }
}
web?.addEventListener('message', (e) => hear(e.data));
/** Numbers only, for the log and the tests. */
window.__state = () => ({ phase, frames: frames.frames(), p95: Math.round(frames.p95()), ready: ready && Math.round(ready * 1000), walk: +walk.toFixed(2), hidden: worldCanvas.hidden, place: trip?.id ?? 'palace', how: trip?.mode ?? 'way', alive: trip ? world?.awake(trip.id) ?? false : false, she: her.dataset.what ?? null, down: her.dataset.down === 'true', at: spotNow?.pos.map((q) => Math.round(q * 10) / 10), folk: trip ? world?.folk(trip.id).length ?? 0 : 0 });
window.__go = (id) => phase === 'in' && !passing && (id === 'hall' ? (settle(), indoors(), true) : trip?.id === 'hall' ? (outdoors(), true) : travel(id));   // the UI test's finger on an island
post({ t: 'ready' });
