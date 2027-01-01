// Going about inside her: round a place, from place to place along a bend (never a straight line), and on foot. No drawing here
// (tests/web/travel.test.mjs). Angles: `turn` round the place, `rise` above it; `near` the distance from its middle.
import { clamp, mix, mix3, smooth } from './logic.js';

const EYE = [39, -70, 174];          // where the pictures of the far islands were taken from: he arrives on that side, so none jumps
const ALL = [-6, 20, -40];           // looking back from far away he sees everything of her, not only the place he left
export const TALL = 2.3;             // how high his eye is above the ground on foot
const sub = (a, b) => a.map((v, i) => v - b[i]), add = (a, b) => a.map((v, i) => v + b[i]), size = (a) => Math.hypot(...a);

/** How near and how far he may stand from a place, and where he arrives. */
export const bounds = (p) => ({ min: p.w * 0.42, max: p.id === 'palace' ? 265 : p.w * 1.9, stop: p.id === 'palace' ? 117.7 : p.w * 0.95 });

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
  const middle = () => { const p = places[id], b = bounds(p); return id === 'palace' ? mix3(p.at, ALL, smooth(b.stop, b.max, now.near)) : p.at; };
  const face = (yaw, pitch) => [Math.sin(yaw) * Math.cos(pitch), Math.sin(pitch), -Math.cos(yaw) * Math.cos(pitch)];
  return {
    get id() { return id; }, get mode() { return mode; }, get k() { return flight ? flight.k : 1; },
    /** He took over on the way in: from where he stands now, still coming closer. */
    seed(pos, at) { now = angles(pos, at); look = at; want = { ...arrival(places[id]) }; flight = { k: 0, seconds: 2.4, a: pos, from: at, soft: true }; mode = 'fly'; },
    /** To another place (or back round this one from the ground). False when he is there already. */
    go(to, pos) {
      if ((mode === 'fly' && !flight.soft) || (to === id && mode !== 'foot')) return false;   // still coming closer to her palace he may change his mind
      flight = { k: 0, seconds: 0, a: pos, from: look }; id = to; want = { ...arrival(places[to]) };
      flight.seconds = lasts(pos, around(places[to].at, want)); mode = 'fly'; foot = null; own = false; slow = 0;
      return true;
    },
    /** It lives now: he rises slowly until he sees its ground (unless he has taken the view himself). */
    lift() { if (mode === 'round' && id !== 'palace' && !own) { own = true; slow = 1; want.rise = Math.max(want.rise, 0.46); want.near = places[id].w * 0.68; } },
    /** On foot to a point of the ground (his eye is TALL above it). */
    walk(ground, pos) {
      const to = add(ground, [0, TALL, 0]), far = size(sub(to, pos)), d = sub(look, pos);
      const yaw = foot ? foot.yaw : Math.atan2(d[0], -d[2]), pitch = foot ? foot.pitch : clamp(Math.asin(d[1] / size(d)), -0.5, 0.2);
      foot = { a: pos, b: to, k: 0, seconds: clamp(far / 11, 0.8, 3.2), yaw, pitch, wantYaw: yaw, wantPitch: foot ? foot.wantPitch : 0 }; mode = 'foot';
    },
    /** Through a door: at once somewhere else, already walking in from `from` to `to` (the ground), looking at `at`. */
    enter(to_, from, to, at) {
      id = to_; mode = 'foot'; flight = null; const a = add(from, [0, TALL, 0]), b = add(to, [0, TALL, 0]), d = sub(at, b), yaw = Math.atan2(d[0], -d[2]), pitch = Math.asin(d[1] / size(d));
      foot = { a, b, k: 0, seconds: 2.6, yaw, pitch, wantYaw: yaw, wantPitch: pitch };
    },
    /** Out again: before the door, and slowly back to where a place is seen whole. */
    leave(to, pos) { id = to; mode = 'round'; foot = null; own = false; now = angles(pos, places[to].at); want = { ...arrival(places[to]) }; slow = 1; },
    drag(dx, dy) {   // in parts of the window
      if (mode === 'foot') { foot.wantYaw -= dx * 1.9; foot.wantPitch = clamp(foot.wantPitch + dy * 1.2, -1.1, 1.2); }
      else { own = true; slow = 0; want.turn -= dx * 3.2; want.rise = clamp(want.rise + dy * 1.6, id === 'palace' ? 0.02 : -0.5, 1.25); }
    },
    /** The wheel. On foot, stepping back lifts him off the ground: true. */
    wheel(by) {
      if (mode === 'foot') return by > 0;
      const b = bounds(places[id]); want.near = clamp(want.near * Math.exp(by / 900), b.min, b.max); return false;
    },
    step(dt) {
      const soft = (a, b, pace) => a + (b - a) * Math.min(1, dt * pace);
      if (mode === 'foot') {
        foot.k = Math.min(1, foot.k + dt / foot.seconds); foot.yaw = soft(foot.yaw, foot.wantYaw, 8); foot.pitch = soft(foot.pitch, foot.wantPitch, 6);
        const pos = mix3(foot.a, foot.b, smooth(0, 1, foot.k)); look = add(pos, face(foot.yaw, foot.pitch).map((v) => v * 20)); return { pos, look };
      }
      if (mode === 'fly') {
        flight.k = Math.min(1, flight.k + dt / flight.seconds); now = { ...want };
        const to = around(middle(), want), pos = flight.soft ? mix3(flight.a, to, smooth(0, 1, flight.k)) : bend(flight.a, to, flight.k);
        look = mix3(flight.from, middle(), smooth(0, 0.85, flight.k)); if (flight.k === 1) { flight = null; mode = 'round'; }
        return { pos, look };
      }
      for (const key of ['turn', 'rise', 'near']) now[key] = soft(now[key], want[key], slow ? 1.3 : 6);
      look = middle(); return { pos: around(look, now), look };
    },
  };
}
