// What she does inside, by herself: he comes in, and she has her own evening. Chosen by what is true of her now (her mood, the hour, whether
// her brain works), never the same twice in a row, never in the middle of his view. No drawing here (tests/web/travel.test.mjs).
import { clamp, mix3, smooth } from './logic.js';

/** What she likes, by mood: how often (0 = never). `near`: she comes to him; `away`: she wants to be alone. */
const LIKES = {
  calm: { stroll: 4, sit: 3, gaze: 3, play: 1, near: 2, visit: 3 }, happy: { play: 4, stroll: 3, near: 3, gaze: 1, sit: 1, visit: 4 }, excited: { play: 6, stroll: 3, near: 3, visit: 3 },
  love: { near: 6, play: 2, stroll: 2, gaze: 1, visit: 1 }, cold: { away: 6, gaze: 3, sit: 1 }, dim: { gaze: 5, sit: 4, away: 2 }, sleepy: { sit: 4, nap: 6, gaze: 1 },
};
export const likes = ({ mood = 'calm', hour = 12, busy = false, folk = 0 } = {}) => {
  if (busy) return { work: 1 };
  const base = { ...(LIKES[mood] ?? LIKES.calm) }; if (!folk) delete base.visit;   // somebody to call on
  if (hour >= 23 || hour < 5) { base.nap = (base.nap ?? 0) + 4; base.play = (base.play ?? 0) / 3; }
  return base;
};
export function choose(state, last, dice) {
  const all = Object.entries(likes(state)).filter(([k, v]) => v > 0 && (k !== last || k === 'work')), sum = all.reduce((s, [, v]) => s + v, 0);
  if (!all.length) return 'stroll';
  let at = dice * sum;
  for (const [k, v] of all) { at -= v; if (at <= 0) return k; }
  return all.at(-1)[0];
}
export const STAYS = { stroll: 0.8, sit: 5, gaze: 4, play: 4.5, near: 6, away: 8, nap: 20, work: 7, visit: 5 };

/** Where that is, round the place `p` (its middle, its width) for someone whose eye is at `eye` looking at `look`. */
export function spot(what, p, eye, look, dice) {
  const [a, b] = [dice(), dice()], r = p.w * 0.36, low = p.floor ?? p.at[1] - p.h * 0.1, f = [look[0] - eye[0], 0, look[2] - eye[2]], n = Math.hypot(...f) || 1;
  if (what === 'near') { const side = a < 0.5 ? -1 : 1, d = clamp(n * 0.55, 24, 60); return [eye[0] + (f[0] / n) * d - (f[2] / n) * side * d * 0.55, eye[1] - d * 0.12, eye[2] + (f[2] / n) * d + (f[0] / n) * side * d * 0.55]; }
  if (what === 'work') return [p.at[0] + 6, low + 7, p.at[2] + 24];
  const far = what === 'away' ? 1.25 : what === 'gaze' ? 1.02 : 0.45 + 0.5 * b, turn = Math.atan2(eye[0] - p.at[0], eye[2] - p.at[2]) + (what === 'away' ? 1.6 + a : (a - 0.5) * 2.6);
  return [p.at[0] + Math.sin(turn) * r * far, low + (what === 'play' ? 14 + 10 * b : 4), p.at[2] + Math.cos(turn) * r * far];
}

/** The same on the ground of the place (floor.js): where she stands for it, or null. `folk`: the people of the island. */
export function stand(what, { feet, place, eye, look, folk = [] }, at, dice) {
  const middle = [place.at[0], place.floor ?? place.at[1], place.at[2]], out = (d) => middle.map((v, i) => (i === 1 ? v : v + (at[i] - v) * d)), f = look.map((v, i) => v - eye[i]), n = Math.hypot(...f) || 1;
  /** Does he see someone who stands there, and how well: 0 behind something or beside his window, 1 in the middle of it. */
  const seen = (g) => { const c = [g[0], g[1] + 1.6, g[2]], d = c.map((v, i) => v - eye[i]), D = Math.hypot(...d) || 1, cos = d.reduce((q, v, i) => q + v * f[i], 0) / (D * n); return cos < 0.78 || feet.hit(eye, c) < 0.97 ? 0 : cos; };
  if (what === 'near') {   // before him, a little to one side, with nothing between
    const flat = Math.hypot(f[0], f[2]) || 1, a0 = Math.atan2(f[2] / flat, f[0] / flat), side = dice() < 0.5 ? -1 : 1;
    for (const far of [9, 7, 11, 13, 5.5]) for (const turn of [0.26, -0.26, 0.42, -0.42, 0.1]) {
      const a = a0 + turn * side, x = eye[0] + Math.cos(a) * far, z = eye[2] + Math.sin(a) * far, y = feet.under(x, z, eye[1] + 1, eye[1] - 7); if (y === null) continue;
      const g = [x, y, z]; if (feet.yard(g) === 1 && seen(g)) return g;
    }
    return null;
  }
  let best = null, top = -1;
  for (let k = 0; k < (what === 'away' ? 1 : 4) && top < 0.86; k++) {   // where he sees her, when there is such a place
    let g;
    if (what === 'visit' && folk.length) { const q = folk[Math.floor(dice() * folk.length)].at; g = feet.some(q, 4, dice) ?? feet.some(q, 8, dice); }
    else if (what === 'away') g = feet.some(out(1.5), place.w * 0.15, dice) ?? feet.some(middle, place.w * 0.4, dice);
    else g = feet.some(what === 'stroll' ? at : middle, place.w * (what === 'stroll' ? 0.2 : 0.34), dice) ?? feet.some(middle, place.w * 0.34, dice);
    if (!g) continue; const s = seen(g); if (s > top) { top = s; best = g; }
  }
  return best;
}

/** Something soft that is pushed and swings back to rest: how much she is stretched (+) or squashed (-). */
export function spring(stiff = 190, calm = 13) {
  let x = 0, v = 0;
  return { get x() { return x; }, push(by) { v += by; }, step(dt) { for (let left = dt; left > 0; left -= 0.012) { const d = Math.min(0.012, left); v += (-stiff * x - calm * v) * d; x = clamp(x + v * d, -0.34, 0.34); } return x; } };
}

/** She flies with him, always where he sees her: a place on his window (x to the right, y up, z away from him), with a soft lag and a swing of
 *  her own. `k` is how far they are on the way: near the end she runs ahead of him. */
export function beside(from, dice = Math.random) {
  const at = [...from], v = [0, 0, 0], side = from[0] > 1 ? 1 : from[0] < -1 ? -1 : dice() < 0.5 ? -1 : 1; let t = 0;
  if (at[2] < -60) for (let i = 0, n = -60 / at[2]; i < 3; i++) at[i] *= n;   // from afar: the same place on his window, nearer
  if (at[2] > -12) at[2] = -12;                                       // never from behind his back: she comes in from the side
  at[0] = clamp(at[0], -Math.abs(at[2]) * 1.25, Math.abs(at[2]) * 1.25); at[1] = clamp(at[1], at[2] * 0.75, -at[2] * 0.75);
  return {
    get v() { return v; },
    /** `there`, 0 to 1: they have arrived, she rises over the place to come down on it. */
    step(dt, k, there = 0) {
      t += dt; const deep = 30 + 26 * smooth(0.62, 1, k), want = [side * deep * (0.34 - 0.2 * smooth(0.62, 1, k)) + 2.6 * Math.sin(t * 1.5), deep * (0.27 * there - 0.07) + 1.7 * Math.sin(t * 2.3 + 1), -deep];
      for (let left = dt; left > 0; left -= 0.02) { const d = Math.min(0.02, left); for (let i = 0; i < 3; i++) { v[i] = clamp(v[i] + ((want[i] - at[i]) * 11 - v[i] * 6.2) * d, -85, 85); at[i] += v[i] * d; } }
      return at;
    },
  };
}

const HOP = 0.4, AIR = 0.7, STRIDE = 1.95, HIGH = 0.72;   // a step of hers: seconds, how much of it in the air, how far, how high
/** She lives: step(dt, {place, eye, look, lead, state, feet, folk}) gives where she is (`at`, her feet when `down`), how high she hops (`lift`),
 *  how she is stretched or squashed (`soft`), where she goes (`way`) and where she glances (`glance`, -1 to 1), and what she does. `lead`: where
 *  she flies with him. With `feet`, the ground of the place, she lives on it: she hops about, and where there is no way she leaps, crouching
 *  first and landing softly. Without it she goes about in the air. */
export function live(first, dice = Math.random) {
  let what = 'near', at = first, from = first, to = first, k = 1, seconds = 1, stay = 2.5, t = 0, called = false, down = false, goal = null, stuck = 0, lift = 0, high = 0, crouch = 0, was = first, way = [0, 0, 0];
  let hop = 0, heading = null, step = 0, fidget = 2, glance = 0, glanceFor = 0, spot_ = null; const soft = spring();
  const gap = (a, b) => Math.hypot(...a.map((v, i) => v - b[i])), flat = (a, b) => Math.hypot(a[0] - b[0], a[2] - b[2]);
  const head = (point, pace) => { from = at; to = point; k = 0; crouch = 0; seconds = clamp(gap(to, from) / pace, 0.9, 7); high = Math.min(9, seconds * 1.6); goal = spot_ = null; down = false; };
  const leap = (point) => { const far = gap(point, at); from = at; to = point; k = 0; crouch = down ? 0.2 : 0; if (down) soft.push(-3.4); seconds = clamp(0.55 + far * 0.021, 0.6, 2.3); high = clamp(1.1 + far * 0.2, 1.4, 11); spot_ = point; goal = null; };
  const turn = (a, b, most) => a + clamp(Math.atan2(Math.sin(b - a), Math.cos(b - a)), -most, most);
  return {
    get what() { return what; }, get at() { return at; }, get down() { return down; },
    call() { called = true; },
    /** She goes there now, before him. */
    to(point) { what = 'going'; from = at; to = point; k = 0; crouch = 0; seconds = 1.3; stay = 4; down = false; goal = spot_ = null; high = 2; },
    step(dt, { place, eye, look, lead, state = {}, feet = null, folk = [], wow = null }) {
      t += dt; const ease = (v, w, pace) => v + (w - v) * Math.min(1, dt * pace);
      const say = (doing) => { way = dt > 0 ? at.map((v, i) => ease(way[i], (v - was[i]) / dt, 10)) : way; was = at; return { at, what: doing, lift, down, soft: soft.step(dt), way, glance, air: k < 1 && !crouch ? k : 1 }; };
      if (lead) { if (what !== 'lead') was = lead; at = lead; what = 'lead'; from = to = at; k = 1; stay = feet ? 0.1 : 1.6; down = false; goal = spot_ = null; lift = crouch = glance = 0; return say('lead'); }
      const pick = (w) => { const g = feet && stand(w, { feet, place, eye, look, folk }, at, dice); if (!g) return false; if (down && flat(g, at) < 26) { goal = g; stuck = 0; } else leap(g); return true; };
      if (called) { called = false; what = 'near'; stay = 12; if (!(feet && gap(at, eye) < 60 && pick('near'))) head(spot('near', place, eye, look, dice), 34); }
      if (k < 1) {   // in the air
        if (crouch > 0) { crouch -= dt; if (crouch <= 0) { crouch = 0; soft.push(5.5); down = false; } return say('going'); }
        k = Math.min(1, k + dt / seconds); lift = 0;
        if (spot_) {   // a leap: a throw's own curve, and a soft landing
          at = mix3(from, to, k * 0.55 + smooth(0, 1, k) * 0.45); at[1] += 4 * high * k * (1 - k);
          if (k === 1) { at = spot_; down = true; spot_ = null; hop = 0; soft.push(-clamp(2.6 + high * 0.35, 3, 5.5)); }
          return say('going');
        }
        const e = smooth(0, 1, k), p = mix3(from, to, e); p[1] += Math.sin(e * Math.PI) * high; at = at.map((q, i) => ease(q, p[i], 4)); return say('going');
      }
      if (down && feet && wow) { const a = (t * 1.7) % 1; lift = 1.5 * 4 * a * (1 - a); if (a < dt * 1.7) soft.push(-2.6); glance = 0; return say('wow'); }   // a star falls: she jumps for joy
      if (down && feet) {
        let going = false; if ((glanceFor -= dt) <= 0) glance = 0;
        if (goal) {
          const far = flat(goal, at);
          if (hop === 0) {   // a new step: a little turned to where she wants to go, never longer than the way
            if (far < 0.35 || stuck > 1) { if (stuck > 1 && far > 2) { stuck = 0; leap(goal); return say('going'); } goal = null; heading = null; }
            else { const aim = Math.atan2(goal[2] - at[2], goal[0] - at[0]); heading = heading === null ? aim : turn(heading, aim, far < 4 ? 3.2 : 0.75); step = Math.min(STRIDE, far); soft.push(1.5); }
          }
          if (goal) {
            going = true; const a0 = hop, a1 = Math.min(1, hop + dt / HOP), part = (Math.min(AIR, a1) - Math.min(AIR, a0)) / AIR, g = part > 0 ? feet.walk(at, Math.cos(heading) * step * part, Math.sin(heading) * step * part) : at;
            if (part > 0 && (!g || flat(g, at) < step * part * 0.4)) stuck += dt * 2.2; else if (part > 0) stuck = Math.max(0, stuck - dt); if (g) at = g;
            hop = a1; const a = hop / AIR; lift = a < 1 ? HIGH * (step / STRIDE) ** 0.5 * 4 * a * (1 - a) : 0; if (a0 < AIR && a1 >= AIR) soft.push(-2.3); if (hop >= 1) hop = 0;
          }
        } else if ((stay -= dt) <= 0) { const w = choose({ ...state, folk: folk.length }, what, dice()); if (pick(w)) what = w; stay = STAYS[w] * (0.7 + 0.6 * dice()); fidget = 1.2 + dice(); }
        if (!going && k === 1) {
          if (what === 'play') { const a = (t * 1.55) % 1; lift = 1.25 * 4 * a * (1 - a); if (a < dt * 1.55) soft.push(-2.5); }
          else {
            lift = ease(lift, 0, 14);
            if (what !== 'nap' && (fidget -= dt) <= 0) {   // nobody stands like a statue: a glance, a small hop, a step aside
              const d = dice(); fidget = 1.5 + 2.2 * dice();
              if (d < 0.5) { glance = dice() < 0.5 ? -1 : 1; glanceFor = 0.9 + dice(); } else if (d < 0.72) soft.push(3.2);
              else { const a = dice() * 6.283, g = feet.walk(at, Math.cos(a) * 1.3, Math.sin(a) * 1.3); if (g) { goal = g; stuck = 0; heading = null; } }
            }
          }
        }
        return say(going ? 'going' : what);
      }
      lift = 0; if (down) { down = false; goal = spot_ = null; from = to = at; }   // no ground under her any more: she floats where she is
      if ((stay -= dt) <= 0) {
        what = choose({ ...state, folk: feet ? folk.length : 0 }, what, dice()); stay = STAYS[what] * (0.7 + 0.6 * dice());
        if (!pick(what)) head(spot(what, place, eye, look, dice), what === 'stroll' || what === 'nap' ? 7 : 13);
        return say('going');
      }
      const p = [...to];
      if (what === 'play') { p[0] += 5 * Math.sin(t * 1.7); p[1] += 2.5 * Math.sin(t * 3.4); p[2] += 5 * Math.cos(t * 1.7); }
      p[1] += (what === 'nap' || what === 'sit' ? 0.12 : 0.6) * Math.sin(t * 1.9);
      at = at.map((q, i) => ease(q, p[i], 4)); return say(what);
    },
  };
}

/** Is she behind something? `walls`: upright round towers [x, z, radius, from, to]. */
export function hidden(eye, at, walls = []) {
  return walls.some(([x, z, r, lo, hi]) => {
    const dx = at[0] - eye[0], dz = at[2] - eye[2], L = dx * dx + dz * dz || 1, k = ((x - eye[0]) * dx + (z - eye[2]) * dz) / L;
    if (k <= 0 || k >= 0.97) return false;
    const y = eye[1] + (at[1] - eye[1]) * k; return Math.hypot(eye[0] + dx * k - x, eye[2] + dz * k - z) < r * 0.8 && y > lo && y < hi;
  });
}
