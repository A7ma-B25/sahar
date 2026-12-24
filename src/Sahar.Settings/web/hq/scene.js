// 2أ «المقر»: the living island (docs/superpowers/specs/2026-12-24-sahar-live-island-design.md). Takes an element, the island's json
// and the news; gives back presses. It knows nothing of the bridge, and the words above the staff are the page's (tidy HTML,
// not drawn). The rules are in logic.js. Never a sound; never a picture while nobody can see it.
import * as T from '../vendor/three/three.module.js';
import { GLTFLoader } from '../vendor/three/GLTFLoader.js';
import { OrbitControls } from '../vendor/three/OrbitControls.js';
import { busy, perSecond, spot, lit, frameTime, meter, ratioFor, ease, flight, flightAt, turnTo, boatAt, spread, moveOf } from './logic.js';

const ASPECT = 1.6;       // the island's cameras are made for a picture this wide; a narrower stage opens the lens, so nothing is cut
const DIM = 0.08;         // a lamp that is off still shows as a lamp
const LANDING = 2.6;      // seconds a finished report takes to come down on its place

/** Opens the island in `host`. Rejects without WebGL or without its file. The quiet graphics chip draws: her brain keeps the strong one. */
export async function openIsland(host, island, { base, words, on }) {
  const renderer = new T.WebGLRenderer({ antialias: true, powerPreference: 'low-power' }), scene = new T.Scene();
  let env = null;
  try {
    const { scene: model } = await new GLTFLoader().loadAsync(base + island.file);
    env = dress(renderer, scene, model, island.look ?? {});
    return runIsland(host, island, { scene, model, renderer, env }, { words, on, prepare: (camera) => renderer.compileAsync(scene, camera) });
  } catch (e) {
    env?.dispose();
    renderer.dispose();
    renderer.forceContextLoss();
    throw e;
  }
}

/** The approved pictures' light, from the json's `look`: tone and contrast, lights, what the gold mirrors, thin glass. */
function dress(renderer, scene, model, look) {
  // Their contrast goes inside three's own tone curve, so no second pass is drawn over the picture (once: the curve is shared).
  const curve = 'tonemapping_pars_fragment', at = 'color = log2( color );';
  if (look.contrast) T.ShaderChunk[curve] = T.ShaderChunk[curve].replace(at, `color = ( log2( color ) + 2.473931 ) * ${look.contrast.toFixed(3)} - 2.473931;`);
  renderer.toneMapping = T.AgXToneMapping;
  renderer.toneMappingExposure = look.exposure ?? 1;
  scene.background = new T.Color(look.background ?? '#04061a');
  for (const l of look.lights ?? [{ type: 'ambient', color: '#ffffff', intensity: 1.5 }, { type: 'directional', color: '#ffe6c8', intensity: 3.2, pos: [14, 31, 37] }]) {
    const light = l.type === 'ambient' ? new T.AmbientLight(l.color, l.intensity) : new T.DirectionalLight(l.color, l.intensity);
    if (l.pos) light.position.fromArray(l.pos);
    scene.add(light);
  }
  model.traverse((o) => {   // thin glass: its shine is whole, only what is behind it dims (real glass draws the island twice)
    if (look.glass?.includes(o.material?.name)) Object.assign(o.material, { blending: T.CustomBlending, blendSrc: T.OneFactor, blendDst: T.OneMinusSrcAlphaFactor });
  });
  const round = model.getObjectByName(look.envNode ?? '');   // the sky the metal mirrors: a piece of the file, never drawn itself
  if (!round) return null;
  const room = new T.Scene().add(round), maker = new T.PMREMGenerator(renderer), made = maker.fromScene(room, 0, 0.1, 200);
  maker.dispose();
  scene.environment = made.texture;
  scene.environmentIntensity = look.env ?? 1;
  drop(room);
  return made;
}

/** Gives back the memory of everything under `root`. */
function drop(root) {
  root.traverse((o) => {
    if (o.isLight) o.dispose();
    if (!o.isSprite) o.geometry?.dispose();   // all sprites share the library's one square
    o.material?.dispose();
  });
}

/** A soft round dot (the glow of a lamp, a grain of star dust). */
function dotTexture(n = 32) {
  const px = new Uint8Array(n * n * 4).fill(255);
  for (let i = 0; i < n * n; i++) px[i * 4 + 3] = 255 * Math.max(0, 1 - Math.hypot((i % n) - n / 2 + 0.5, Math.floor(i / n) - n / 2 + 0.5) / (n / 2)) ** 2;
  const t = new T.DataTexture(px, n, n);
  t.magFilter = t.minFilter = T.LinearFilter;
  t.needsUpdate = true;
  return t;
}

/** The dust of the sky: 420 grains in a shell round the island, one piece to draw. */
function starDust(dot) {
  const at = new Float32Array(420 * 3);
  let seed = 7;
  const next = () => (seed = (seed * 16807) % 2147483647) / 2147483647;   // the same sky every time
  for (let i = 0; i < at.length; i += 3) {
    const r = 24 + 44 * next(), a = Math.PI * 2 * next(), y = 1.6 * next() - 0.7, flat = Math.sqrt(Math.max(0, 1 - y * y));
    at.set([r * flat * Math.cos(a), r * y, r * flat * Math.sin(a)], i);
  }
  const g = new T.BufferGeometry();
  g.setAttribute('position', new T.BufferAttribute(at, 3));
  return new T.Points(g, new T.PointsMaterial({ map: dot, color: 0xcfdcff, size: 0.42, transparent: true, depthWrite: false, blending: T.AdditiveBlending, toneMapped: false }));
}

/**
 * Brings the island to life in `host`. `words`: {staff(news of him): his word or null, ask, report}.
 * `on`: {pick({kind: 'staff'|'ask'|'report', id}) or pick(null), stop('slow'|'lost'), alive() at the first picture}.
 * `prepare`: what must be ready before the first picture (the shaders).
 */
export function runIsland(host, island, { scene, model, renderer, env = null }, { words, on, prepare = null }) {
  const doc = host.ownerDocument, view = doc.defaultView, canvas = renderer.domElement;
  const dot = dotTexture(), dust = starDust(dot), frames = meter();
  scene.add(model, dust);

  // ---- the file's pieces ----
  const named = new Map(), painted = new Map();
  model.updateMatrixWorld(true);
  model.traverse((o) => {
    named.set(o.userData.name ?? o.name, o);
    if (o.material) painted.set(o.material.name, o.material);
  });
  const glowing = (name, color, size, over = false) => {   // over: near the floor, which would cut a round glow in two
    const s = new T.Sprite(new T.SpriteMaterial({ map: dot, color, transparent: true, depthWrite: false, depthTest: !over, blending: T.AdditiveBlending, toneMapped: false }));
    s.name = name;
    s.scale.setScalar(size);
    s.visible = false;
    scene.add(s);
    return s;
  };
  /** A light at a node: set(0 to 1) lights the shining parts of that piece alone, and a soft halo round them. */
  function lamp(name, color, size, over) {
    const node = named.get(name), shine = [], box = new T.Box3();
    node?.traverse((o) => {
      if (!o.material?.emissive?.getHex()) return;   // the pole of a lamp does not light
      o.material = o.material.clone();               // lamps may share one paint in the file: each lights alone
      shine.push([o.material, o.material.emissiveIntensity]);
      box.expandByObject(o);
    });
    if (node && !shine.length) box.setFromObject(node);
    const halo = node ? glowing(`halo ${name}`, color, size, over) : null;
    if (halo) box.getCenter(halo.position);
    return {
      at: halo?.position ?? null,
      set(k) {
        for (const [m, full] of shine) m.emissiveIntensity = full * (DIM + (1 - DIM) * k);
        if (!halo) return;
        halo.material.opacity = 0.8 * k;
        halo.visible = k > 0.02;
      },
    };
  }

  // ---- the words above ----
  const layer = doc.createElement('div'), said = [];
  layer.className = 'hq-words';
  /** A word at a moving place; returns say(text or null). */
  function word(kind, id, where) {
    const el = doc.createElement('span'), w = { el, where, x: 0, y: 0, w: 0, h: 0 };
    el.className = `hq-word ${kind}`;
    el.dataset.pick = id ? `${kind}:${id}` : kind;
    el.hidden = true;
    layer.append(el);
    said.push(w);
    return (text) => {
      if (text ? !el.hidden && el.textContent === text : el.hidden) return;
      el.hidden = !text;
      if (!text) return;
      el.textContent = text;
      w.w = el.offsetWidth;
      w.h = el.offsetHeight;
    };
  }

  // ---- who and what lives here ----
  const crew = island.staff.map((d) => {
    const m = { d, node: named.get(d.node), idle: named.get(d.idle), work: named.get(d.work), lamp: lamp(d.lamp, 0xffc070, 2), level: 0, now: null,
      from: d.rest, to: d.rest, k: 1, seconds: 1, at: d.rest.pos, yaw: d.rest.yaw, move: { yaw: 0, tilt: 0, rise: 0 } };
    m.say = word('staff', d.id, () => m.at.map((v, i) => v + d.label[i]));
    return m;
  });
  const dock = { lamp: lamp(island.dock.node, 0xffc648, 4, true), level: 0, say: word('ask', 0, () => island.dock.label) };
  const pad = { lamp: lamp(island.report.node, 0xbfe6ff, 5, true), level: 0, k: 0, say: word('report', 0, () => island.report.label) };
  const falling = glowing('the report on its way', 0xfff0d2, 1.6);
  const turning = island.turn.map((d) => ({ node: named.get(d.node), axis: new T.Vector3(+(d.axis === 'x'), +(d.axis === 'y'), +(d.axis === 'z')), speed: d.speed, swing: d.swing, on: 0 })).filter((d) => d.node);
  const breathing = island.breathe.map((n) => painted.get(n)).filter((m) => m?.emissive).map((m, i) => [m, m.emissiveIntensity, i * 1.9]);
  const boat = named.get(island.boat.node), stops = island.boat.path.map((p) => new T.Vector3(...p));
  const moored = stops[0].equals(stops.at(-1));   // its way ends where it began: there it waits; else it comes from afar and is gone
  const way = new T.CatmullRomCurve3(moored ? stops.slice(0, -1) : stops, moored);

  // ---- the camera ----
  const eye = island.camera, camera = new T.PerspectiveCamera(eye.fov, ASPECT, 0.3, 600);
  // Ctrl and the wheel are the page's own zoom: they pass the island by. (Before the controls, so it hears them first.)
  const pageZoom = (e) => { if (e.ctrlKey) e.stopImmediatePropagation(); };
  host.addEventListener('wheel', pageZoom, { capture: true, passive: true });
  camera.position.set(...eye.far.pos);
  const controls = new OrbitControls(camera, host);
  Object.assign(controls, { enablePan: false, enableDamping: true, dampingFactor: 0.08, rotateSpeed: 0.6, zoomSpeed: 0.7, minDistance: eye.min, maxDistance: eye.max, minPolarAngle: 0.25, maxPolarAngle: 1.5 });
  controls.target.set(...eye.far.look);
  let glide = null;
  controls.addEventListener('start', () => { glide = null; });
  /** The camera goes softly to a view: round the island, never through it. */
  function glideTo(to, seconds) {
    const round = (pos, look) => new T.Spherical().setFromVector3(pos.clone().sub(look)), look = new T.Vector3(...to.look);
    glide = { a: round(camera.position, controls.target), b: round(new T.Vector3(...to.pos), look), from: controls.target.clone(), to: look, k: 0, seconds };
  }

  // ---- time ----
  let news = null, t = 0, last = 0, timer = 0, raf = 0, wide = 0, high = 0, spin = 1;
  let ready = !prepare, onScreen = true, running = false, begun = false, over = false;
  const toward = (a, b, dt, pace = 3) => a + (b - a) * Math.min(1, dt * pace);

  function step(dt) {
    t += dt;
    for (const m of crew) {
      m.k = Math.min(1, m.k + dt / m.seconds);
      m.at = flightAt(m.from.pos, m.to.pos, m.k);
      m.yaw = turnTo(m.from.yaw, m.to.yaw, ease(m.k));
      const there = m.k === 1, want = moveOf(there ? m.now : null, t);
      for (const key of ['yaw', 'tilt', 'rise']) m.move[key] = toward(m.move[key], want[key], dt, 4);
      m.node?.position.set(m.at[0], m.at[1] + m.move.rise, m.at[2]);
      m.node?.rotation.set(0, m.yaw + m.move.yaw, m.move.tilt, 'YXZ');   // the figures look along +X: they bow about Z
      m.level = toward(m.level, there && lit(m.now) ? 1 : 0, dt);
      m.lamp.set(m.level);
      if (m.idle) m.idle.visible = m.level < 0.5;
      if (m.work) { m.work.visible = m.level >= 0.5; m.work.scale.setScalar(ease(Math.max(0.01, m.level * 2 - 1))); }   // his tools come out with his lamp
      m.say(there && m.now ? words.staff(m.now) : null);
    }
    const asks = news?.approvals > 0, waits = !!news?.run?.report && !news.run.opened;   // a report he has opened lies there quietly
    dock.level = toward(dock.level, asks ? 0.8 + 0.2 * Math.sin(t * 2.6) : 0, dt, 5);
    dock.lamp.set(dock.level);
    dock.say(asks ? words.ask : null);
    pad.k = waits ? Math.min(1, pad.k + dt / LANDING) : 0;
    pad.level = toward(pad.level, pad.k === 1 ? 0.9 + 0.1 * Math.sin(t * 1.3) : 0, dt);
    pad.lamp.set(pad.level);
    pad.say(pad.k === 1 ? words.report : null);
    falling.visible = pad.k > 0 && pad.k < 1 && !!pad.lamp.at;
    if (falling.visible) falling.position.copy(pad.lamp.at).setY(pad.lamp.at.y + 9 * (1 - ease(pad.k)));

    spin = toward(spin, busy(news) ? 5 : 1, dt, 1);
    for (const d of turning) {   // all the way round, or to and fro within `swing`
      const by = d.speed * spin * dt, was = d.on;
      if (d.swing) d.on += by / d.swing;
      d.node.rotateOnAxis(d.axis, d.swing ? d.swing * (Math.sin(d.on) - Math.sin(was)) : by);
    }
    for (const [m, full, shift] of breathing) m.emissiveIntensity = full * (0.85 + 0.15 * Math.sin(t * 0.9 + shift));
    dust.rotation.y = t * 0.004;
    dust.material.opacity = 0.7 + 0.15 * Math.sin(t * 0.5);
    if (boat) sail(boatAt(t, island.boat));
    if (glide) {
      const g = glide;
      g.k = Math.min(1, g.k + dt / g.seconds);
      const e = ease(g.k), mix = (a, b) => a + (b - a) * e;
      controls.target.lerpVectors(g.from, g.to, e);
      camera.position.setFromSphericalCoords(mix(g.a.radius, g.b.radius), mix(g.a.phi, g.b.phi), turnTo(g.a.theta, g.b.theta, e)).add(controls.target);
      if (g.k === 1) glide = null;
    }
    controls.update();
  }

  function sail(k) {
    boat.visible = moored || k !== null;
    if (!boat.visible) return;
    const on = moored ? ease(k ?? 0) : k, go = way.getTangentAt(on);   // it leaves its place and comes back to it softly
    boat.position.copy(way.getPointAt(on));
    boat.rotation.set(0, Math.atan2(-go.z, go.x), 0);
    if (!moored) boat.scale.setScalar(ease(Math.max(0.01, Math.min(1, k / 0.06, (1 - k) / 0.06))));   // it never pops in or out
  }

  const p = new T.Vector3();
  const onStage = (at) => { p.set(...at).project(camera); return { x: (p.x / 2 + 0.5) * wide, y: (0.5 - p.y / 2) * high, far: p.z, ahead: p.z < 1 }; };
  function placeWords() {
    const shown = said.filter((w) => !w.el.hidden);
    for (const w of shown) {
      const s = onStage(w.where());
      w.x = Math.min(wide - w.w / 2 - 6, Math.max(w.w / 2 + 6, s.x));
      w.y = Math.min(high - 6, Math.max(w.h + 6, s.y));
      w.far = s.far;
      w.el.style.visibility = s.ahead ? 'visible' : 'hidden';
    }
    shown.sort((a, b) => a.far - b.far);   // the nearer one's word stays at his own head
    for (const w of spread(shown)) w.el.style.transform = `translate(${Math.round(w.x - w.w / 2)}px, ${Math.round(w.y - w.h)}px)`;
  }

  function frame(now) {
    const slot = 1000 / perSecond(news), wait = last ? now - last : slot;
    if (wait < slot - 1) { raf = view.requestAnimationFrame(frame); return; }
    const from = view.performance.now();
    step(Math.min(wait, 100) / 1000);   // after a pause the island goes on; it does not leap
    renderer.render(scene, camera);
    placeWords();
    const work = view.performance.now() - from;
    frames.add(now, frameTime(wait, slot, work));
    last = now;
    if (!begun) { begun = true; on.alive?.(); }
    if (frames.slow()) { stop('slow'); return; }
    // Sleep until just before the next picture is due: the page is not woken at every beat of the screen.
    timer = view.setTimeout(() => { raf = view.requestAnimationFrame(frame); }, Math.max(0, slot - work - 9));
  }
  function sleep() {
    running = false;
    view.clearTimeout(timer);
    view.cancelAnimationFrame(raf);
  }
  /** Draws only while someone can see it: the window shown, the island inside it. */
  function look() {
    const seen = ready && !over && wide > 0 && onScreen && doc.visibilityState === 'visible';
    if (seen === running) return;
    if (!seen) { sleep(); return; }
    running = true;
    last = 0;
    frames.rest();
    raf = view.requestAnimationFrame(frame);
  }
  function fit() {
    if (!host.clientWidth || !host.clientHeight) return;   // out of the page for a moment (a re-draw)
    wide = host.clientWidth;
    high = host.clientHeight;
    renderer.setPixelRatio(ratioFor(wide, high, view.devicePixelRatio));
    renderer.setSize(wide, high, false);
    camera.aspect = wide / high;
    camera.fov = T.MathUtils.radToDeg(2 * Math.atan(Math.tan(T.MathUtils.degToRad(eye.fov) / 2) * Math.max(1, ASPECT / camera.aspect)));
    camera.updateProjectionMatrix();
    if (running) renderer.render(scene, camera);   // a new size empties the picture: never a blank one between
    look();
  }
  function stop(why) {
    if (over) return;
    over = true;
    sleep();
    on.stop(why);
  }
  const lost = (e) => { e.preventDefault(); stop('lost'); };

  // ---- presses ----
  /** What is under a point of the stage: the nearest to the eye; far away each is still a finger wide. */
  function under(e) {
    const box = host.getBoundingClientRect(), x = e.clientX - box.left, y = e.clientY - box.top;
    const things = crew.filter((m) => m.node).map((m) => [{ kind: 'staff', id: m.d.id }, m.node.position, 0.75]);
    if (news?.approvals > 0) things.push([{ kind: 'ask' }, dock.lamp.at, 1.1]);
    if (news?.run?.report) things.push([{ kind: 'report' }, pad.lamp.at, 1.5]);
    let best = null, near = Infinity;
    for (const [pick, at, size] of things) {
      if (!at) continue;
      const s = onStage(at.toArray()), away = camera.position.distanceTo(at);
      const r = Math.max(16, (size * high) / (2 * Math.tan(T.MathUtils.degToRad(camera.fov) / 2) * away));
      if (s.ahead && Math.hypot(s.x - x, s.y - y) <= r && away < near) { best = pick; near = away; }
    }
    return best;
  }
  let down = null;
  const press = (e) => { down = { x: e.clientX, y: e.clientY, word: e.target.closest?.('[data-pick]')?.dataset.pick }; };
  const release = (e) => {
    const d = down;
    down = null;
    if (!d || Math.hypot(e.clientX - d.x, e.clientY - d.y) > 6) return;   // he turned the island
    const [kind, id] = d.word?.split(':') ?? [];
    on.pick(kind ? { kind, ...(id && { id: +id }) } : under(e));
  };
  const hover = (e) => { if (!down) canvas.style.cursor = under(e) ? 'pointer' : 'grab'; };

  const ears = [[host, 'pointerdown', press], [host, 'pointerup', release], [host, 'pointermove', hover], [canvas, 'webglcontextlost', lost], [doc, 'visibilitychange', look]];
  for (const [who, type, f] of ears) who.addEventListener(type, f);
  host.append(canvas, layer);
  const sizes = new view.ResizeObserver(fit), sees = new view.IntersectionObserver((list) => { onScreen = list.at(-1).isIntersecting; look(); });
  sizes.observe(host);
  sees.observe(host);
  glideTo(eye.near, 7);
  step(0);
  fit();
  prepare?.(camera).catch(() => {}).then(() => { ready = true; look(); });

  return {
    camera,
    /** The news, as the page got them. The first ones find everyone already in his place. */
    tell(n) {
      const first = !news;
      news = n;
      for (const m of crew) {
        m.now = n.staff.find((s) => s.id === m.d.id) ?? null;
        const to = m.d[spot(m.now)];
        if (to === m.to) continue;
        m.from = first ? to : { pos: m.at, yaw: m.yaw };
        m.to = to;
        m.k = first ? 1 : 0;
        m.seconds = flight(m.from.pos, to.pos);
      }
      if (first && n.run?.report) pad.k = 1;
    },
    /** «المنظر الأول». */
    home() { glideTo(eye.far, 2.5); },
    /** Numbers only, for settings.log and the tests. */
    numbers: () => ({ frames: frames.frames(), p95: Math.round(frames.p95()), calls: renderer.info.render.calls, triangles: renderer.info.render.triangles }),
    close() {
      if (over === 'closed') return;
      over = 'closed';
      sleep();
      sizes.disconnect();
      sees.disconnect();
      for (const [who, type, f] of ears) who.removeEventListener(type, f);
      host.removeEventListener('wheel', pageZoom, { capture: true });
      controls.dispose();
      drop(scene);
      dot.dispose();
      env?.dispose();
      renderer.dispose();
      renderer.forceContextLoss();
      canvas.remove();
      layer.remove();
    },
  };
}
