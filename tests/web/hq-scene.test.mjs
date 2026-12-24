// 2أ «المقر»: the living island itself, on real three.js with a painter that only counts, a screen of 60 (or any) beats a second
// and a small DOM: who flies where, the lamps, the words, when it draws and when it must not, presses, and leaving nothing behind.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import * as T from '../../src/Sahar.Settings/web/vendor/three/three.module.js';
import { runIsland } from '../../src/Sahar.Settings/web/hq/scene.js';

const STAFF = [1, 2, 3, 4, 5, 6, 7];
const ISLAND = {
  v: 1, file: 'research.glb', still: 'research.jpg',
  camera: { fov: 35, far: { pos: [0, 30, 60], look: [0, 0, 0] }, near: { pos: [0, 12, 30], look: [0, 1, 0] }, min: 6, max: 80 },
  staff: STAFF.map((id) => ({ id, node: `staff_${id}`, rest: { pos: [id * 3 - 12, 1, 0], yaw: 0 }, desk: { pos: [id * 3 - 12, 1, 9], yaw: 1 }, lamp: `lamp_${id}`, label: [0, 1.2, 0], idle: `idle_${id}`, work: `work_${id}` })),
  turn: [{ node: 'dish_1', axis: 'y', speed: 0.05 }], breathe: ['core'],
  dock: { node: 'dock_lantern', label: [0, 2, 14] }, report: { node: 'report_pad', label: [6, 2, 14] },
  boat: { node: 'boat', path: [[-40, 3, 0], [0, 4, 20], [40, 3, 0]], seconds: 24, every: 90 },
};
const news = (over = {}, staff = {}) => ({ ok: true, rev: 1, mind: true, dept: 'البحث', approvals: 0, run: null, ...over,
  staff: STAFF.map((id) => ({ id, name: `م${id}`, line: 'سطر', leader: id === 1, state: 'rest', doing: null, job: null, ...staff[id] })) });
const RUN = { id: 'aaaaaaaaaaaa', q: 'سؤال', state: 'working', report: false };

function model() {
  const g = new T.Group(), add = (name, o) => { o.name = name; g.add(o); return o; };
  const light = new T.MeshStandardMaterial({ emissive: 0xffcc88, emissiveIntensity: 5 }), wood = new T.MeshStandardMaterial();
  for (const id of STAFF) {
    const him = add(`staff_${id}`, new T.Group());
    for (const n of ['body', 'idle', 'work', 'mirror']) { const part = new T.Mesh(new T.SphereGeometry(0.4), new T.MeshStandardMaterial()); part.name = `${n}_${id}`; him.add(part); }
    const post = add(`lamp_${id}`, new T.Group()), bulb = new T.Mesh(new T.SphereGeometry(0.1), light), pole = new T.Mesh(new T.CylinderGeometry(0.05, 0.05, 2), wood);
    bulb.name = `bulb_${id}`; pole.name = `pole_${id}`; bulb.position.y = 1; post.add(bulb, pole);
    post.position.set(id * 3 - 11, 1, 9);
  }
  add('dish_1', new T.Mesh(new T.ConeGeometry(1, 1), new T.MeshStandardMaterial()));
  add('land', new T.Mesh(new T.CylinderGeometry(12, 12, 1), Object.assign(new T.MeshStandardMaterial({ emissive: 0x88aaff, emissiveIntensity: 2 }), { name: 'core' })));
  for (const n of ['dock_lantern', 'report_pad', 'boat']) add(n, new T.Mesh(new T.BoxGeometry(1, 1, 1), new T.MeshStandardMaterial({ emissive: 0xffcc66, emissiveIntensity: 3 })));
  return g;
}

const ids = new WeakMap(); let lastId = 0;
const idOf = (f) => { if (!ids.has(f)) ids.set(f, ++lastId); return ids.get(f); };
class El extends EventTarget {
  constructor(tag, doc) { super(); this.tagName = tag.toUpperCase(); this.ownerDocument = doc; this.style = {}; this.children = []; this.dataset = {}; this.className = ''; this.textContent = ''; this.hidden = false; this.attrs = {}; this.ears = new Set(); this.offsetWidth = 60; this.offsetHeight = 24; this.clientWidth = 680; this.clientHeight = 440; }
  addEventListener(t, f, o) { this.ears.add(`${t} ${o?.capture ?? o === true} ${idOf(f)}`); super.addEventListener(t, f, o); }
  removeEventListener(t, f, o) { this.ears.delete(`${t} ${o?.capture ?? o === true} ${idOf(f)}`); super.removeEventListener(t, f, o); }
  setAttribute(k, v) { this.attrs[k] = v; }
  append(...c) { for (const x of c) { x.parent = this; this.children.push(x); } }
  remove() { const p = this.parent; if (p) p.children = p.children.filter((x) => x !== this); this.parent = null; }
  getBoundingClientRect() { return { left: 0, top: 0, width: this.clientWidth, height: this.clientHeight }; }
  setPointerCapture() {} releasePointerCapture() {}
  closest(sel) { const k = sel.replace(/[[\]]|data-/g, ''); return k in this.dataset ? this : null; }
}

/** A screen with its own clock: beat(ms) moves time one screen beat at a time and runs what is due. */
function screen({ hz = 60, load = 0 } = {}) {
  const s = { now: 1000, timers: new Map(), frames: new Map(), drawn: 0, next: 1, sees: [], sizes: [] };
  const doc = new El('#document', null);
  doc.visibilityState = 'visible';
  doc.createElement = (t) => new El(t, doc);
  doc.defaultView = {
    devicePixelRatio: 1, performance: { now: () => s.now },
    requestAnimationFrame: (f) => { s.frames.set(s.next, f); return s.next++; }, cancelAnimationFrame: (i) => { s.frames.delete(i); },
    setTimeout: (f, ms) => { s.timers.set(s.next, { f, at: s.now + ms }); return s.next++; }, clearTimeout: (i) => { s.timers.delete(i); },
    IntersectionObserver: class { constructor(f) { this.f = f; s.sees.push(this); } observe() { this.f([{ isIntersecting: true }]); } disconnect() { this.f = () => {}; s.sees = s.sees.filter((x) => x !== this); } },
    ResizeObserver: class { constructor(f) { this.f = f; s.sizes.push(this); } observe() {} disconnect() { s.sizes = s.sizes.filter((x) => x !== this); } },
  };
  const canvas = new El('canvas', doc);
  const painter = {
    domElement: canvas, info: { render: { calls: 12, triangles: 900 } }, gone: 0, lostOn: 0,
    render() { s.drawn++; s.now += load; }, setSize(x, y) { canvas.width = x * this.ratio; canvas.height = y * this.ratio; }, setPixelRatio(v) { this.ratio = v; }, dispose() { this.gone++; }, forceContextLoss() { this.lostOn++; },
  };
  const host = new El('div', doc);
  s.beat = (ms) => {
    for (const end = s.now + ms; s.now < end;) {
      s.now = (Math.floor(s.now / (1000 / hz) + 1e-6) + 1) * (1000 / hz);
      for (const [i, t] of [...s.timers]) if (t.at <= s.now) { s.timers.delete(i); t.f(); }
      const due = [...s.frames.values()]; s.frames.clear();
      for (const f of due) f(s.now);
    }
  };
  s.quiet = () => s.timers.size === 0 && s.frames.size === 0;
  s.show = (v) => { doc.visibilityState = v; doc.dispatchEvent(new Event('visibilitychange')); };
  return { s, doc, host, canvas, painter };
}

function open(opt = {}, first = news()) {
  const w = screen(opt), picks = [], stops = [], m = opt.model ?? model();
  const island = runIsland(w.host, opt.island ?? ISLAND, { scene: new T.Scene(), model: m, renderer: w.painter, last: opt.last }, {
    words: { staff: (n) => (n.state === 'work' ? 'عم يدوّر' : n.state === 'wait' ? 'ناطر دورو' : null), ask: 'موافقة ناطرة', report: 'افتح التقرير' },
    on: { pick: (p) => picks.push(p), stop: (why) => stops.push(why) },
  });
  island.tell(first);
  const at = (name) => { let o = null; m.traverse((x) => { if (x.name === name) o = x; }); return o; };
  const spans = () => w.host.children.flatMap((c) => c.children).filter((x) => x.tagName === 'SPAN' && !x.hidden).map((x) => x.textContent);
  return { ...w, m, island, picks, stops, at, spans };
}
const near = (o, [x, , z]) => Math.hypot(o.position.x - x, o.position.z - z) < 0.5;
const desk = (id) => ISLAND.staff[id - 1].desk.pos, rest = (id) => ISLAND.staff[id - 1].rest.pos;

test('opening: everyone is already where he belongs; the first picture shows no flight', () => {
  const o = open({}, news({ run: RUN }, { 3: { state: 'work', doing: 'search' } }));
  o.s.beat(100);
  assert.ok(near(o.at('staff_3'), desk(3)));
  assert.ok(near(o.at('staff_2'), rest(2)));
  assert.deepEqual(o.spans(), ['عم يدوّر']);
});

test('a job begins: he flies softly to his desk, his lamp lights and one word stands above him; it ends: the lamp and the word go, later he goes home', () => {
  const o = open();
  o.s.beat(500);
  const lamp = () => o.at('bulb_4').material.emissiveIntensity;
  const dark = lamp();
  assert.ok(o.at('idle_4').visible && !o.at('work_4').visible, 'his tools are out while he rests');
  assert.ok(near(o.at('staff_4'), rest(4)));
  assert.deepEqual(o.spans(), []);
  o.island.tell(news({ run: RUN }, { 4: { state: 'work', doing: 'read' } }));
  let z = o.at('staff_4').position.z, step = 0, top = 0;
  for (let i = 0; i < 60 * 8; i++) { o.s.beat(16); const p = o.at('staff_4').position; step = Math.max(step, Math.abs(p.z - z)); z = p.z; top = Math.max(top, p.y); }
  assert.ok(step < 0.6, `a jump of ${step}`);
  assert.ok(top > 1.8, 'no arc over what is between');
  assert.ok(near(o.at('staff_4'), desk(4)));
  assert.ok(lamp() > dark * 3, `${dark} → ${lamp()}`);
  assert.equal(o.at('bulb_5').material.emissiveIntensity, dark, 'only his own lamp');
  assert.equal(o.at('pole_4').material.emissive.getHex(), 0, 'the pole glows');
  assert.ok(o.at('work_4').visible && !o.at('idle_4').visible, 'he works with empty hands');
  assert.deepEqual(o.spans(), ['عم يدوّر']);

  o.island.tell(news({ run: { ...RUN, state: 'done', report: true } }, { 4: { state: 'done' } }));
  o.s.beat(4000);
  assert.ok(near(o.at('staff_4'), desk(4)), 'ten minutes at his desk after it');
  assert.ok(lamp() < dark * 1.5);
  assert.deepEqual(o.spans(), ['افتح التقرير']);
  o.island.tell(news());
  o.s.beat(9000);
  assert.ok(near(o.at('staff_4'), rest(4)));
});

test('news that change in the middle of a flight turn him round from where he is', () => {
  const o = open();
  o.s.beat(200);
  o.island.tell(news({ run: RUN }, { 4: { state: 'work' } }));
  o.s.beat(1500);
  const mid = o.at('staff_4').position.clone();
  o.island.tell(news());
  o.s.beat(34);
  assert.ok(o.at('staff_4').position.distanceTo(mid) < 0.6, 'he jumped');
  o.s.beat(9000);
  assert.ok(near(o.at('staff_4'), rest(4)));
});

test('waiting his turn: at the desk, the lamp off, «ناطر دورو»', () => {
  const o = open({}, news({}, { 6: { state: 'wait' } }));
  o.s.beat(200);
  assert.ok(near(o.at('staff_6'), desk(6)));
  assert.ok(o.at('bulb_6').material.emissiveIntensity < 5 * 0.3);
  assert.ok(!o.at('work_6').visible);
  assert.deepEqual(o.spans(), ['ناطر دورو']);
});

test('two on one line of sight: the word of the nearer one stays at his own head, the far one’s goes up', () => {
  const o = open({ island: { ...ISLAND, camera: { ...ISLAND.camera, near: { pos: [0, 2, 40], look: [0, 1, 0] } }, staff: ISLAND.staff.map((s) => ({ ...s, desk: { pos: s.id === 2 ? [0, 1, 12] : [0, -1, -12], yaw: 0 } })) } },
    news({ run: RUN }, { 2: { state: 'work' }, 5: { state: 'wait' } }));
  o.s.beat(12000);
  const top = (text) => { const el = o.host.children.flatMap((c) => c.children).find((x) => x.textContent === text && !x.hidden); return +el.style.transform.match(/, (-?\d+)px/)[1]; };
  const head = o.at('staff_2').position.clone().setY(1 + 1.2).project(o.island.camera);
  assert.ok(Math.abs(top('عم يدوّر') + 24 - (0.5 - head.y / 2) * 440) <= 3, 'the nearer word left its owner');
  assert.ok(top('ناطر دورو') < top('عم يدوّر') - 20);
});

test('an approval lights the gold lantern and a finished report its place, each with its words; nothing waiting, nothing lit', () => {
  const o = open();
  o.s.beat(300);
  const lantern = () => o.at('dock_lantern').material.emissiveIntensity, pad = () => o.at('report_pad').material.emissiveIntensity;
  const [l, p] = [lantern(), pad()];
  o.island.tell(news({ approvals: 2 }));
  o.s.beat(2000);
  assert.ok(lantern() > l * 2.5); assert.equal(pad(), p);
  assert.deepEqual(o.spans(), ['موافقة ناطرة']);            // never a number
  o.island.tell(news({ run: { ...RUN, state: 'done', report: true } }));
  o.s.beat(4000);
  assert.ok(lantern() < l * 1.5); assert.ok(pad() > p * 2.5);
  assert.deepEqual(o.spans(), ['افتح التقرير']);
});

test('a report he has opened: its place goes dark and says nothing, and a press on it still opens it', () => {
  const done = { ...RUN, state: 'done', report: true }, o = open({}, news({ run: done }));
  o.s.beat(12000);
  const pad = () => o.at('report_pad').material.emissiveIntensity, lit = pad();
  assert.deepEqual(o.spans(), ['افتح التقرير']);
  o.island.tell(news({ run: { ...done, opened: true } }));
  o.s.beat(4000);
  assert.ok(pad() < lit / 3, `${lit} → ${pad()}`);
  assert.deepEqual(o.spans(), []);
  const v = o.at('report_pad').position.clone().project(o.island.camera), at = { clientX: (v.x / 2 + 0.5) * 680, clientY: (0.5 - v.y / 2) * 440, pointerId: 1, button: 0 };
  for (const type of ['pointerdown', 'pointerup']) o.host.dispatchEvent(Object.assign(new Event(type), at));
  assert.deepEqual(o.picks, [{ kind: 'report' }]);
});

test('a piece that swings goes to and fro and never past its reach', () => {
  const o = open({ island: { ...ISLAND, turn: [{ node: 'dish_1', axis: 'y', speed: 0.06, swing: 0.5 }] } }, news({ run: RUN }, { 1: { state: 'work' } }));
  let lo = 0, hi = 0;
  for (let i = 0; i < 200; i++) { o.s.beat(1000); const q = o.at('dish_1').quaternion, a = 2 * Math.atan2(q.y, q.w); lo = Math.min(lo, a); hi = Math.max(hi, a); }
  assert.ok(hi > 0.45 && hi <= 0.501 && lo < -0.45 && lo >= -0.501, `${lo} … ${hi}`);
});

test('pace: at most 30 pictures a second, 20 while her brain works, on a slow and on a fast screen', () => {
  for (const hz of [60, 75, 144, 165]) {
    const o = open({ hz });
    o.s.beat(1000); let n = o.s.drawn; o.s.beat(10000);
    assert.ok(o.s.drawn - n <= 305 && o.s.drawn - n >= 240, `${hz}: ${o.s.drawn - n} in 10 s`);
    o.island.tell(news({ run: RUN }, { 1: { state: 'wait' } }));
    o.s.beat(1000); n = o.s.drawn; o.s.beat(10000);
    assert.ok(o.s.drawn - n >= 240, 'a request that only waits slows the island');
    o.island.tell(news({ run: RUN }, { 1: { state: 'work' } }));
    o.s.beat(1000); n = o.s.drawn; o.s.beat(10000);
    assert.ok(o.s.drawn - n <= 203 && o.s.drawn - n >= 165, `${hz}: ${o.s.drawn - n} in 10 s while she works`);
  }
});

test('hidden, minimised, or scrolled away: not one picture and not one timer; back: it goes on from there', () => {
  const o = open();
  o.s.beat(2000);
  assert.ok(o.s.drawn > 30);
  o.s.show('hidden');
  let n = o.s.drawn;
  assert.ok(o.s.quiet(), 'something still waits to run');
  o.s.beat(3600 * 1000);
  assert.equal(o.s.drawn, n);
  const turn = o.at('dish_1').quaternion.clone();
  o.s.show('visible');
  o.s.beat(100);
  assert.ok(o.s.drawn > n);
  assert.ok(o.at('dish_1').quaternion.angleTo(turn) < 0.05, 'an hour of turning at once');
  assert.deepEqual(o.stops, []);                              // the hour is not a slow picture

  o.s.sees[0].f([{ isIntersecting: false }]);
  n = o.s.drawn;
  o.s.beat(5000);
  assert.equal(o.s.drawn, n);
  assert.ok(o.s.quiet());
  o.s.show('visible');                                        // the window comes back but the island is still out of sight
  o.s.beat(500);
  assert.equal(o.s.drawn, n);
  o.s.sees[0].f([{ isIntersecting: true }]);
  o.s.beat(500);
  assert.ok(o.s.drawn > n);
});

test('a tired computer: ten seconds of late pictures and it stops itself, once, and says why', () => {
  const o = open({ hz: 60, load: 90 });
  o.s.beat(9000);
  assert.deepEqual(o.stops, []);
  o.s.beat(6000);
  assert.deepEqual(o.stops, ['slow']);
  const n = o.s.drawn;
  o.s.beat(5000);
  assert.equal(o.s.drawn, n);
  assert.ok(o.s.quiet());
  o.canvas.dispatchEvent(new Event('webglcontextlost', { cancelable: true }));   // the driver falls after it had already stopped
  assert.deepEqual(o.stops, ['slow']);
});

test('the computer froze for a minute in plain sight: the island goes on from there, it does not leap', () => {
  const o = open();
  o.s.beat(2000);
  const turn = o.at('dish_1').quaternion.clone();
  o.s.now += 60000;
  o.s.beat(100);
  assert.ok(o.at('dish_1').quaternion.angleTo(turn) < 0.05);
});

test('the drawing is lost (the driver fell): it stops and says so', () => {
  const o = open();
  o.s.beat(500);
  const e = new Event('webglcontextlost', { cancelable: true });
  o.canvas.dispatchEvent(e);
  assert.ok(e.defaultPrevented);
  assert.deepEqual(o.stops, ['lost']);
  assert.ok(o.s.quiet());
});

test('presses: on a member of the staff, on nothing, on a word; a drag is not a press', () => {
  const o = open({}, news({ approvals: 1 }, { 2: { state: 'work' } }));
  o.s.beat(12000);                                            // the camera has come near
  const cam = o.island.camera, spot3 = (name) => { const v = o.at(name).position.clone().project(cam); return [(v.x / 2 + 0.5) * 680, (0.5 - v.y / 2) * 440]; };
  const press = (x, y, to = [x, y], target = o.host) => {
    const ev = (t, [px, py]) => Object.assign(new Event(t, { cancelable: true, bubbles: true }), { clientX: px, clientY: py, pageX: px, pageY: py, pointerId: 1, pointerType: 'mouse', button: 0 });
    const down = ev('pointerdown', [x, y]); if (target !== o.host) Object.defineProperty(down, 'target', { value: target });
    o.host.dispatchEvent(down); o.host.dispatchEvent(ev('pointerup', to)); o.doc.dispatchEvent(ev('pointerup', to));
  };
  press(...spot3('staff_5'));
  assert.deepEqual(o.picks.pop(), { kind: 'staff', id: 5 });
  press(4, 4);
  assert.equal(o.picks.pop(), null);
  const n = o.picks.length;
  press(...spot3('staff_5'), [spot3('staff_5')[0] + 60, 20]);
  assert.equal(o.picks.length, n, 'a turn of the island opened a card');
  const word = o.host.children.flatMap((c) => c.children).find((x) => x.textContent === 'موافقة ناطرة');
  press(10, 10, [10, 10], word);
  assert.deepEqual(o.picks.pop(), { kind: 'ask' });
});

test('the camera: comes near by itself, keeps its limits, and «المنظر الأول» takes it back to the first view', () => {
  const o = open();
  o.s.beat(60);
  const cam = o.island.camera, far = new T.Vector3(...ISLAND.camera.far.pos), close = new T.Vector3(...ISLAND.camera.near.pos);
  assert.ok(cam.position.distanceTo(far) < 1);
  o.s.beat(12000);
  assert.ok(cam.position.distanceTo(close) < 0.5, `${cam.position.toArray()}`);
  for (let i = 0; i < 40; i++) { o.host.dispatchEvent(Object.assign(new Event('wheel', { cancelable: true }), { deltaY: -400, deltaMode: 0, clientX: 300, clientY: 200 })); o.s.beat(50); }
  assert.ok(cam.position.distanceTo(new T.Vector3(...ISLAND.camera.near.look)) >= ISLAND.camera.min - 0.01);
  o.island.home();
  o.s.beat(6000);
  assert.ok(cam.position.distanceTo(far) < 0.5, `${cam.position.toArray()}`);
});

test('leaving: the drawing, its memory, its listeners and its watchers all go, and nothing runs after', () => {
  const o = open({}, news({ approvals: 1 }, { 2: { state: 'work' } }));
  o.s.beat(1000);
  const kept = new Set();                                      // what the graphics chip holds
  o.m.traverse((x) => { if (x.isMesh) for (const held of [x.geometry, x.material]) { kept.add(held); held.addEventListener('dispose', () => kept.delete(held)); } });
  assert.ok(kept.size > 40);
  const n = o.s.drawn;
  o.island.close();
  o.s.beat(2000);
  o.s.show('hidden'); o.s.show('visible');
  o.s.beat(2000);
  assert.equal(o.s.drawn, n);
  assert.equal(kept.size, 0, 'shapes or paints stay in memory');
  assert.equal(o.painter.gone, 1);
  assert.equal(o.painter.lostOn, 1);
  assert.deepEqual([...o.host.ears], [], 'a listener stays on the element');
  assert.deepEqual([...o.doc.ears], [], 'a listener stays on the page');
  assert.deepEqual([...o.canvas.ears], [], 'a listener stays on the drawing');
  assert.deepEqual([o.s.sees.length, o.s.sizes.length, o.host.children.length], [0, 0, 0]);
  assert.ok(o.s.quiet());
  o.island.tell(news());                                       // a late answer, after he left
  o.island.close();
  assert.equal(o.painter.gone, 1);
  assert.deepEqual(o.stops, []);
});

test('the approved finish: every picture goes through it, at the real size of the drawing, and it closes with the island', () => {
  const did = { drawn: 0, sizes: [], gone: 0 };
  const o = open({ last: { render(scene, camera) { assert.ok(scene.isScene && camera.isCamera); did.drawn++; }, size: (...a) => did.sizes.push(a), dispose() { did.gone++; } } });
  o.s.beat(1000);
  assert.ok(did.drawn > 20);
  assert.equal(o.s.drawn, 0, 'a picture without the finish');
  o.doc.defaultView.devicePixelRatio = 1.5;
  o.host.clientWidth = 1000; o.host.clientHeight = 600;
  const n = did.drawn;
  o.s.sizes[0].f();
  assert.deepEqual(did.sizes, [[680, 440], [1500, 900]]);
  assert.equal(did.drawn, n + 1, 'a blank picture between two sizes');
  o.island.close(); o.island.close();
  assert.equal(did.gone, 1);
});

test('his picture in the shiny floor stays under his feet: he flies up, it goes down', () => {
  const o = open();
  o.at('body_4').position.y = -0.2;
  o.s.beat(300);
  const under = () => o.at('staff_4').position.y + o.at('mirror_4').position.y, over = () => o.at('staff_4').position.y + o.at('body_4').position.y;
  o.island.tell(news({ run: RUN }, { 4: { state: 'work' } }));
  let top = 0;
  for (let i = 0; i < 60 * 6; i++) { o.s.beat(16); top = Math.max(top, over()); assert.ok(Math.abs(under() + over()) < 1e-9, `${over()} over, ${under()} under`); }
  assert.ok(top > 1.6);
});

test('pieces the file lacks do not break it', () => {
  const o = open({ island: { ...ISLAND, turn: [{ node: 'nowhere', axis: 'y', speed: 1 }], breathe: ['no such paint'], boat: { ...ISLAND.boat, node: 'none' }, dock: { node: 'none', label: [0, 0, 0] }, staff: [...ISLAND.staff, { id: 9, node: 'missing', rest: ISLAND.staff[0].rest, desk: ISLAND.staff[0].desk, lamp: 'missing', label: [0, 1, 0] }] } }, news({ approvals: 1 }));
  o.s.beat(1000);
  assert.ok(o.s.drawn > 10);
  assert.deepEqual(o.spans(), ['موافقة ناطرة']);             // the words do not hang on the drawing
});

test('a boat whose way ends where it began waits at its place between two passes', () => {
  const way = [[20, 3, 12], [0, 4, 28], [-27, 6, 4], [0, 8, -28], [26, 5, 1], [20, 3, 12]];
  const o = open({ island: { ...ISLAND, boat: { ...ISLAND.boat, path: way } } });
  const off = () => o.at('boat').position.distanceTo(new T.Vector3(...way[0]));
  o.s.beat(5000);
  assert.ok(o.at('boat').visible && off() < 0.01 && o.at('boat').scale.x === 1);
  let far = 0, step = 0, last = o.at('boat').position.clone();
  for (let i = 0; i < 40 * 30; i++) { o.s.beat(33); far = Math.max(far, off()); step = Math.max(step, o.at('boat').position.distanceTo(last)); last = o.at('boat').position.clone(); }
  assert.ok(far > 30 && step < 1, `${far} ${step}`);
  assert.ok(o.at('boat').visible && off() < 0.01, 'it did not come back to its place');
});

test('the boat passes and is gone; the telescopes turn faster while a research runs; the soft lights breathe', () => {
  const o = open();
  const seen = []; for (let i = 0; i < 50; i++) { o.s.beat(1000); seen.push(o.at('boat').visible); }
  assert.ok(seen.includes(true) && !seen[2] && !seen[45], seen.map(Number).join(''));
  const heading = () => { const q = o.at('dish_1').quaternion; return 2 * Math.atan2(q.y, q.w); };
  const spin = () => { const a = heading(); o.s.beat(5000); return ((heading() - a) % (Math.PI * 2) + Math.PI * 2) % (Math.PI * 2); };
  const calm = spin();
  assert.ok(calm > 0.15 && calm < 0.35, `${calm}`);
  o.island.tell(news({ run: RUN }, { 1: { state: 'wait' } }));
  o.s.beat(3000);
  assert.ok(spin() < calm * 1.2, 'the telescopes hurry for a request nobody is on');
  o.island.tell(news({ run: RUN }, { 1: { state: 'work' } }));
  o.s.beat(3000);
  assert.ok(spin() > calm * 2);
  const light = []; for (let i = 0; i < 12; i++) { o.s.beat(1000); light.push(o.at('land').material.emissiveIntensity); }
  assert.ok(Math.max(...light) - Math.min(...light) > 0.1 && Math.min(...light) > 1, `${light}`);
});

test('its numbers: pictures drawn, the 95th percentile, pieces and triangles; numbers only', () => {
  const o = open({ load: 4 });
  o.s.beat(5000);
  const n = o.island.numbers();
  assert.equal(n.frames, o.s.drawn);
  assert.equal(n.p95, 4);
  assert.deepEqual([n.calls, n.triangles], [12, 900]);
  assert.ok(Object.values(n).every((v) => typeof v === 'number'));
});
