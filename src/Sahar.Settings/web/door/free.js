// What she does inside, by herself: he comes in, and she has her own evening. Chosen by what is true of her now (her mood, the hour, whether
// her brain works), never the same twice in a row, never in the middle of his view. No drawing here (tests/web/travel.test.mjs).
import { clamp, mix3, smooth } from './logic.js';

/** What she likes, by mood: how often (0 = never). `near`: she comes to him; `away`: she wants to be alone. */
const LIKES = {
  calm: { stroll: 4, sit: 3, gaze: 3, play: 1, near: 2 }, happy: { play: 4, stroll: 3, near: 3, gaze: 1, sit: 1 }, excited: { play: 6, stroll: 3, near: 3 },
  love: { near: 6, play: 2, stroll: 2, gaze: 1 }, cold: { away: 6, gaze: 3, sit: 1 }, dim: { gaze: 5, sit: 4, away: 2 }, sleepy: { sit: 4, nap: 6, gaze: 1 },
};
export const likes = ({ mood = 'calm', hour = 12, busy = false } = {}) => {
  if (busy) return { work: 1 };
  const base = { ...(LIKES[mood] ?? LIKES.calm) };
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
export const STAYS = { stroll: 2, sit: 14, gaze: 9, play: 8, near: 7, away: 16, nap: 30, work: 8 };

/** Where that is, round the place `p` (its middle, its width) for someone whose eye is at `eye` looking at `look`. */
export function spot(what, p, eye, look, dice) {
  const [a, b] = [dice(), dice()], r = p.w * 0.36, low = p.floor ?? p.at[1] - p.h * 0.1, f = [look[0] - eye[0], 0, look[2] - eye[2]], n = Math.hypot(...f) || 1;
  if (what === 'near') { const side = a < 0.5 ? -1 : 1, d = clamp(n * 0.55, 24, 60); return [eye[0] + (f[0] / n) * d - (f[2] / n) * side * d * 0.55, eye[1] - d * 0.12, eye[2] + (f[2] / n) * d + (f[0] / n) * side * d * 0.55]; }
  if (what === 'work') return [p.at[0] + 6, low + 7, p.at[2] + 24];
  const far = what === 'away' ? 1.25 : what === 'gaze' ? 1.02 : 0.45 + 0.5 * b, turn = Math.atan2(eye[0] - p.at[0], eye[2] - p.at[2]) + (what === 'away' ? 1.6 + a : (a - 0.5) * 2.6);
  return [p.at[0] + Math.sin(turn) * r * far, low + (what === 'play' ? 14 + 10 * b : 4), p.at[2] + Math.cos(turn) * r * far];
}

/** She lives: step(dt, {place, eye, look, lead, state}) gives where she is and what she does. `lead`: a point ahead of him while they travel. */
export function live(first, dice = Math.random) {
  let what = 'near', at = first, from = first, to = first, k = 1, seconds = 1, stay = 2.5, t = 0, called = false;
  const head = (point, pace) => { from = at; to = point; k = 0; seconds = clamp(Math.hypot(...to.map((v, i) => v - from[i])) / pace, 0.9, 7); };
  return {
    get what() { return what; }, get at() { return at; },
    call() { called = true; },
    /** She goes there now, before him. */
    to(point) { what = 'going'; from = at; to = point; k = 0; seconds = 1.3; stay = 4; },
    step(dt, { place, eye, look, lead, state }) {
      t += dt;
      if (lead) { at = at.map((v, i) => v + (lead[i] - v) * Math.min(1, dt * 2.6)); what = 'lead'; from = to = at; k = 1; stay = 1.6; return { at, what }; }
      if (called) { called = false; what = 'near'; head(spot('near', place, eye, look, dice), 34); stay = 12; }
      if (k < 1) k = Math.min(1, k + dt / seconds);
      else if ((stay -= dt) <= 0) { what = choose(state, what, dice()); head(spot(what, place, eye, look, dice), what === 'stroll' || what === 'nap' ? 7 : 13); stay = STAYS[what] * (0.7 + 0.6 * dice()); }
      const e = smooth(0, 1, k), p = mix3(from, to, e); p[1] += Math.sin(e * Math.PI) * Math.min(9, seconds * 1.6);
      if (what === 'play' && k === 1) { p[0] += 5 * Math.sin(t * 1.7); p[1] += 2.5 * Math.sin(t * 3.4); p[2] += 5 * Math.cos(t * 1.7); }
      p[1] += (what === 'nap' || what === 'sit' ? 0.12 : 0.6) * Math.sin(t * 1.9);
      at = at.map((q, i) => q + (p[i] - q) * Math.min(1, dt * 4)); return { at, what: k < 1 ? 'going' : what };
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
