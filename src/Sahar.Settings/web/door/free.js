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
export const STAYS = { stroll: 2, sit: 14, gaze: 9, play: 8, near: 7, away: 16, nap: 30, work: 8, visit: 9 };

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
  const middle = [place.at[0], place.floor ?? place.at[1], place.at[2]], out = (d) => middle.map((v, i) => (i === 1 ? v : v + (at[i] - v) * d));
  if (what === 'visit' && folk.length) { const q = folk[Math.floor(dice() * folk.length)].at; return feet.some(q, 4, dice) ?? feet.some(q, 8, dice); }
  if (what === 'near') { const f = [look[0] - eye[0], look[2] - eye[2]], n = Math.hypot(...f) || 1, side = dice() < 0.5 ? -1 : 1; return feet.some([eye[0] + (f[0] / n) * 9 - (f[1] / n) * side * 4, eye[1] - 2, eye[2] + (f[1] / n) * 9 + (f[0] / n) * side * 4], 3, dice); }
  if (what === 'away') return feet.some(out(1.5), place.w * 0.15, dice) ?? feet.some(middle, place.w * 0.4, dice);
  return feet.some(what === 'stroll' ? at : middle, place.w * (what === 'stroll' ? 0.2 : 0.34), dice) ?? feet.some(middle, place.w * 0.34, dice);
}

const WALKS = 4.6;
/** She lives: step(dt, {place, eye, look, lead, state, feet, folk}) gives where she is (`at`, her feet when `down`), how high she hops (`lift`)
 *  and what she does. `lead`: a point ahead of him while they travel. With `feet`, the ground of the place, she lives on it: she walks there,
 *  and where there is no way she leaps. Without it she goes about in the air. */
export function live(first, dice = Math.random) {
  let what = 'near', at = first, from = first, to = first, k = 1, seconds = 1, stay = 2.5, t = 0, called = false, down = false, goal = null, stuck = 0, lift = 0, high = 0;
  const head = (point, pace) => { from = at; to = point; k = 0; seconds = clamp(Math.hypot(...to.map((v, i) => v - from[i])) / pace, 0.9, 7); high = Math.min(9, seconds * 1.6); goal = null; down = false; };
  const leap = (point) => { const far = Math.hypot(...point.map((v, i) => v - at[i])); head(point, far > 30 ? 22 : 9); seconds = clamp(seconds, 0.7, 3.5); high = Math.min(8, 1.5 + far * 0.16); goal = point; };
  return {
    get what() { return what; }, get at() { return at; }, get down() { return down; },
    call() { called = true; },
    /** She goes there now, before him. */
    to(point) { what = 'going'; from = at; to = point; k = 0; seconds = 1.3; stay = 4; down = false; goal = null; },
    step(dt, { place, eye, look, lead, state = {}, feet = null, folk = [], wow = null }) {
      t += dt; const soft = (v, w, pace) => v + (w - v) * Math.min(1, dt * pace);
      if (lead) { at = at.map((v, i) => v + (lead[i] - v) * Math.min(1, dt * 2.6)); what = 'lead'; from = to = at; k = 1; stay = feet ? 0.2 : 1.6; down = false; goal = null; lift = 0; return { at, what, lift, down }; }
      const pick = (w) => { const g = feet && stand(w, { feet, place, eye, look, folk }, at, dice); if (!g) return false; if (down && Math.hypot(g[0] - at[0], g[2] - at[2]) < 26) { goal = g; stuck = 0; k = 1; } else leap(g); return true; };
      if (called) { called = false; what = 'near'; stay = 12; if (!(feet && Math.hypot(...at.map((v, i) => v - eye[i])) < 60 && pick('near'))) head(spot('near', place, eye, look, dice), 34); }
      if (k < 1) {   // in the air
        k = Math.min(1, k + dt / seconds); const e = smooth(0, 1, k), p = mix3(from, to, e); p[1] += Math.sin(e * Math.PI) * high;
        at = goal ? p : at.map((q, i) => soft(q, p[i], 4)); lift = 0; if (k === 1 && goal) { at = goal; down = true; goal = null; }
        return { at, what: 'going', lift, down };
      }
      if (down && feet && wow) { lift = soft(lift, 0.9 * Math.abs(Math.sin(t * 5)), 14); return { at, what: 'wow', lift, down }; }   // a star falls: she jumps for joy
      if (down && feet) {
        let going = false;
        if (goal) {
          const dx = goal[0] - at[0], dz = goal[2] - at[2], far = Math.hypot(dx, dz), s = Math.min(far, WALKS * dt), g = far > 0.3 ? feet.walk(at, (dx / far) * s, (dz / far) * s) : null;
          if (far <= 0.3) goal = null;
          else { going = true; stuck = !g || Math.hypot(goal[0] - g[0], goal[2] - g[2]) > far - s * 0.3 ? stuck + dt : 0; if (g) at = g; if (stuck > 0.5) { stuck = 0; leap(goal); } }
        } else if ((stay -= dt) <= 0) { const w = choose({ ...state, folk: folk.length }, what, dice()); if (pick(w)) what = w; stay = STAYS[w] * (0.7 + 0.6 * dice()); }
        lift = soft(lift, going ? 0.45 * Math.abs(Math.sin(t * 6)) : what === 'play' ? 1.7 * Math.abs(Math.sin(t * 3.1)) : what === 'sit' || what === 'nap' ? 0 : 0.12 + 0.12 * Math.sin(t * 1.9), 14);
        return { at, what: going ? 'going' : what, lift, down };
      }
      lift = 0;
      if ((stay -= dt) <= 0) {
        what = choose({ ...state, folk: feet ? folk.length : 0 }, what, dice()); stay = STAYS[what] * (0.7 + 0.6 * dice());
        if (!pick(what)) head(spot(what, place, eye, look, dice), what === 'stroll' || what === 'nap' ? 7 : 13);
        return { at, what: 'going', lift, down };
      }
      const p = [...to];
      if (what === 'play') { p[0] += 5 * Math.sin(t * 1.7); p[1] += 2.5 * Math.sin(t * 3.4); p[2] += 5 * Math.cos(t * 1.7); }
      p[1] += (what === 'nap' || what === 'sit' ? 0.12 : 0.6) * Math.sin(t * 1.9);
      at = at.map((q, i) => soft(q, p[i], 4)); return { at, what, lift, down };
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
