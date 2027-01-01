// Going about inside her: round a place, from place to place along a bend (never a straight line), and on foot. No drawing here
// (tests/web/travel.test.mjs). Angles: `turn` round the place, `rise` above it; `near` the distance from its middle.
import { clamp, mix, mix3, smooth } from './logic.js';

const EYE = [39, -70, 174];          // where the pictures of the far islands were taken from: he arrives on that side, so none jumps
const ALL = [-6, 20, -40];           // looking back from far away he sees everything of her, not only the place he left
export const TALL = 2.3, PACE = 9;   // how high his eye is above the ground on foot, and how far a second he walks
/** What each place is called. Hers is named after her by the page. */
export const NAMES = { research: 'البحث', memory: 'الذاكرة', review: 'المراجعة', security: 'الأمن', cyber: 'السيبراني', programming: 'البرمجة', shop: 'علبة الهدية', fun: 'الألعاب النارية', rest: 'الهلال النايم' };
const sub = (a, b) => a.map((v, i) => v - b[i]), add = (a, b) => a.map((v, i) => v + b[i]), size = (a) => Math.hypot(...a);

/** How near and how far he may stand from a place, and where he arrives. */
export const bounds = (p) => ({ min: p.w * 0.42, close: Math.max(9, p.w * 0.1), max: p.id === 'palace' ? 265 : p.w * 1.9, stop: p.id === 'palace' ? 117.7 : p.w * 0.95 });

export function around(at, { turn, rise, near }) {
  return add(at, [near * Math.sin(turn) * Math.cos(rise), near * Math.sin(rise), near * Math.cos(turn) * Math.cos(rise)]);
}
/** The same the other way: the angles of someone who stands at `pos` and looks at `at`. */
export function angles(pos, at) { const d = sub(pos, at), near = size(d); return { turn: Math.atan2(d[0], d[2]), rise: Math.asin(clamp(d[1] / near, -1, 1)), near }; }

export const arrival = (p) => (p.id === 'palace' ? angles([32, -60, 112], p.at) : { ...angles(EYE, p.at), near: bounds(p).stop });

/** Seconds of a flight: a near place is not a jump, a far one not a wait. */
export const lasts = (from, to) => clamp(1.8 + size(sub(to, from)) / 70, 2.6, 5.5);

/** The way from `a` to `b`: it bends out toward him and a little up, as the rivers do. */
export function bend(a, b, k) {
  const e = smooth(0, 1, k), d = sub(b, a), len = size(d), mid = add(mix3(a, b, 0.5), [d[1] * 0.12, Math.abs(d[0]) * 0.08 + len * 0.05, len * 0.22]);
  return a.map((v, i) => (1 - e) ** 2 * v + 2 * e * (1 - e) * mid[i] + e * e * b[i]);
}

/** His place and look, moment by moment. `places`: {id: {id, at, w}}. */
export function rig(places, start = 'palace') {
  let id = start, mode = 'round', now = arrival(places[start]), want = { ...now }, flight = null, foot = null, look = places[start].at, own = false, slow = 0;
  let keys = { on: 0, side: 0, turn: 0 }, off = [0, 0, 0], wantOff = [0, 0, 0];   // keys held down; what he came nearer to, from the middle of the place
  const middle = () => { const p = places[id], b = bounds(p); return add(id === 'palace' ? mix3(p.at, ALL, smooth(b.stop, b.max, now.near)) : p.at, off); };
  const clear = () => { off = [0, 0, 0]; wantOff = [0, 0, 0]; };
  const face = (yaw, pitch) => [Math.sin(yaw) * Math.cos(pitch), Math.sin(pitch), -Math.cos(yaw) * Math.cos(pitch)];
  return {
    get id() { return id; }, get mode() { return mode; }, get k() { return flight ? flight.k : 1; },
    /** He took over on the way in: from where he stands now, still coming closer. */
    seed(pos, at) { now = angles(pos, at); look = at; want = { ...arrival(places[id]) }; flight = { k: 0, seconds: 2.4, a: pos, from: at, soft: true }; mode = 'fly'; },
    /** To another place (or back round this one from the ground). False when he is there already. */
    go(to, pos) {
      if ((mode === 'fly' && !flight.soft && !flight.up) || (to === id && mode !== 'foot')) return false;   // still coming closer to her palace, or only rising from the ground, he may change his mind
      flight = { k: 0, seconds: 0, a: pos, from: look, up: to === id }; id = to; clear(); want = { ...arrival(places[to]) };
      flight.seconds = lasts(pos, around(places[to].at, want)); mode = 'fly'; foot = null; own = false; slow = 0;
      return true;
    },
    /** It lives now: slowly he comes to where its own picture was taken from (unless he has taken the view himself). */
    lift() {
      const p = places[id]; if (mode !== 'round' || id === 'palace' || own) return;
      own = true; slow = 1; const w = p.view; if (!w) { want.rise = Math.max(want.rise, 0.46); want.near = p.w * 0.68; return; }
      want = { turn: want.turn + Math.atan2(Math.sin(w.turn - want.turn), Math.cos(w.turn - want.turn)), rise: w.rise, near: clamp(w.near, p.w * 0.3, p.w * 1.9) }; wantOff = w.off;
    },
    /** On foot to a point of the ground (his eye is TALL above it); `face`: where he looks when he is there, {yaw, pitch}. */
    walk(ground, pos, turned) {
      const to = add(ground, [0, TALL, 0]), far = size(sub(to, pos)), d = sub(look, pos);
      const yaw = foot ? foot.yaw : Math.atan2(d[0], -d[2]), pitch = foot ? foot.pitch : clamp(Math.asin(d[1] / size(d)), -0.5, 0.2);
      const round = turned ? yaw + Math.atan2(Math.sin(turned.yaw - yaw), Math.cos(turned.yaw - yaw)) : yaw;   // the short way round
      foot = { air: mode !== 'foot', a: pos, b: to, k: 0, seconds: clamp(far / 11, 0.8, 3.2), yaw, pitch, wantYaw: round, wantPitch: turned ? turned.pitch ?? 0 : foot ? foot.wantPitch : 0 }; mode = 'foot'; clear();
    },
    /** Keys held down: `on` forward (-1 back), `side` to the right, `turn` to the right. In the air they bring him nearer and round. */
    hold(next) { keys = { ...keys, ...next }; if (mode !== 'foot' && (keys.on || keys.side || keys.turn)) { own = true; slow = 0; } },
    /** As near as the keys bring him in the air: the next step is the ground. */
    get close() { return mode === 'round' && now.near < bounds(places[id]).min * 1.06; },
    /** Through a door: at once somewhere else, already walking in from `from` to `to` (the ground), looking at `at`. */
    enter(to_, from, to, at) {
      id = to_; mode = 'foot'; flight = null; const a = add(from, [0, TALL, 0]), b = add(to, [0, TALL, 0]), d = sub(at, b), yaw = Math.atan2(d[0], -d[2]), pitch = Math.asin(d[1] / size(d));
      foot = { a, b, k: 0, seconds: 2.6, yaw, pitch, wantYaw: yaw, wantPitch: pitch }; clear();
    },
    /** Out again: before the door, and slowly back to where a place is seen whole. */
    leave(to, pos) { id = to; clear(); mode = 'round'; foot = null; own = false; now = angles(pos, places[to].at); want = { ...arrival(places[to]) }; slow = 1; },
    drag(dx, dy) {   // in parts of the window
      if (mode === 'foot') { foot.wantYaw -= dx * 1.9; foot.wantPitch = clamp(foot.wantPitch + dy * 1.2, -1.1, 1.2); }
      else { own = true; slow = 0; want.turn -= dx * 3.2; want.rise = clamp(want.rise + dy * 1.6, id === 'palace' ? 0.02 : -0.5, 1.25); }
    },
    /** The wheel, towards `point` (what is under his pointer) when he comes nearer. On foot, stepping back lifts him off the ground: true. */
    wheel(by, point) {
      if (mode === 'foot') return by > 0;
      const p = places[id], b = bounds(p), was = want.near, base = sub(middle(), off); own = true; slow = 0;
      want.near = clamp(was * Math.exp(by / 900), by < 0 && point ? b.close : Math.min(b.min, was), b.max);
      if (by < 0 && point) wantOff = mix3(wantOff, sub(point, base).map((v) => clamp(v, -p.w * 0.6, p.w * 0.6)), 1 - want.near / was);
      else if (by > 0) wantOff = mix3(wantOff, [0, 0, 0], clamp((want.near - was) / Math.max(1, b.stop - was)));
      return false;
    },
    /** `feet`: the ground (floor.js) he walks over while a key is held. */
    step(dt, feet) {
      const soft = (a, b, pace) => a + (b - a) * Math.min(1, dt * pace);
      if (mode === 'foot') {
        foot.k = Math.min(1, foot.k + dt / foot.seconds); foot.yaw = soft(foot.yaw, foot.wantYaw, 8); foot.pitch = soft(foot.pitch, foot.wantPitch, 6);
        let pos = mix3(foot.a, foot.b, smooth(0, 1, foot.k));
        foot.pace = soft(foot.pace ?? 0, keys.on || keys.side ? 1 : 0, 7); foot.spin = soft(foot.spin ?? 0, keys.turn, 9); foot.wantYaw += foot.spin * dt * 1.7;
        if (feet && (keys.on || keys.side) && !(foot.air && foot.k < 1)) {   // still coming down: the keys wait for the ground
          foot.air = false;
          const len = Math.hypot(keys.on, keys.side), far = (PACE * foot.pace * dt) / len, [s, c] = [Math.sin(foot.yaw), Math.cos(foot.yaw)];
          const g = foot.g && foot.k === 1 ? foot.g : sub(pos, [0, TALL, 0]), to = feet.walk(g, (s * keys.on + c * keys.side) * far, (-c * keys.on + s * keys.side) * far) ?? g;
          foot.g = to; foot.k = 1; pos = [to[0], soft(pos[1], to[1] + TALL, 10), to[2]]; foot.a = foot.b = pos;
        } else foot.g = null;
        look = add(pos, face(foot.yaw, foot.pitch).map((v) => v * 20)); return { pos, look };
      }
      if (mode === 'fly') {
        flight.k = Math.min(1, flight.k + dt / flight.seconds); now = { ...want };
        const to = around(middle(), want), pos = flight.soft ? mix3(flight.a, to, smooth(0, 1, flight.k)) : bend(flight.a, to, flight.k);
        look = mix3(flight.from, middle(), smooth(0, 0.85, flight.k)); if (flight.k === 1) { flight = null; mode = 'round'; }
        return { pos, look };
      }
      if (keys.on) want.near = clamp(want.near * Math.exp(-keys.on * dt * 0.9), Math.min(want.near, bounds(places[id]).min), bounds(places[id]).max);
      want.turn += (keys.side - keys.turn) * dt * 0.9; off = off.map((v, i) => soft(v, wantOff[i], slow ? 1.3 : 6));
      for (const key of ['turn', 'rise', 'near']) now[key] = soft(now[key], want[key], slow ? 1.3 : 6);
      look = middle(); return { pos: around(look, now), look };
    },
  };
}
