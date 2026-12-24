// 2أ «المقر»: the living island's rules, without drawing (tests/web/hq-logic.test.mjs): who stands where, the pace, when the live
// picture gives up, the flights, the boat, and words that never cover each other. The scene (scene.js) draws what these say.

const OPEN = new Set(['planning', 'working', 'composing']);
const DOING = new Set(['plan', 'search', 'read', 'check', 'write']);

/** Someone really works now. An open request says nothing of it: it may wait for tomorrow, or for Hermes. */
export const busy = (news) => !!news && news.mind !== false && news.staff.some(lit);
/** His question while the request is open, else null. (The last request stays in the news while her mind sleeps.) */
export const asked = (news) => (news && news.mind !== false && OPEN.has(news.run?.state) ? news.run.q : null);
/** Pictures a second at most: 30, and 20 while her brain needs the computer. */
export const perSecond = (news) => (busy(news) ? 20 : 30);

/** Where a member of the staff belongs: his desk while he has a job (or has just done it), else where he rests. */
export const spot = (s) => (['work', 'wait', 'done'].includes(s?.state) ? 'desk' : 'rest');
/** His lamp: only while he really works. */
export const lit = (s) => s?.state === 'work';

/** The string key of what he is doing now. A state or a step the page does not know is never dressed up as another. */
export function nowKey(s) {
  if (s?.state === 'work') return DOING.has(s.doing) ? `hqDo_${s.doing}` : 'hqDo_work';
  return s?.state === 'wait' ? 'hqSt_wait' : s?.state === 'done' ? 'hqSt_done' : 'hqSt_rest';
}
/** The same when it belongs above his head: he works or waits his turn. */
export const wordKey = (s) => (s?.state === 'work' || s?.state === 'wait' ? nowKey(s) : null);

/** How long a frame took: its own work when it came on time, the whole wait when it came late. */
export const frameTime = (wait, slot, work) => (wait > slot * 1.5 ? Math.max(wait, work) : work);

const p95of = (list) => (list.length ? [...list].sort((a, b) => a - b)[Math.ceil(0.95 * list.length) - 1] : 0);

/** The frames of a visit: how many, the 95th percentile of the latest 300, and when to give up (over `limit` ms, `seconds` in a row). */
export function meter(seconds = 10, limit = 50) {
  let frames = 0, latest = [], second = [], start = null, bad = 0;
  return {
    add(now, ms) {
      frames++;
      latest.push(ms);
      if (latest.length > 300) latest.shift();
      second.push(ms);
      start ??= now - ms;
      if (now - start < 1000) return;
      bad = Math.round(p95of(second)) > limit ? bad + 1 : 0;
      second = [];
      start = now;
    },
    /** The page was hidden or has just begun: the wait is not a slow frame. */
    rest() { second = []; start = null; bad = 0; },
    slow: () => bad >= seconds,
    p95: () => p95of(latest),
    frames: () => frames,
  };
}

const MAX_PIXELS = 1.25e6;   // measured on the quiet chip with the finish: 2 million points took 54 ms, 0.9 million 23 (95%)
/** Device pixels a point: the screen's own up to 1.5, and never more than MAX_PIXELS in all. */
export const ratioFor = (w, h, screen) => Math.min(screen || 1, 1.5, Math.sqrt(MAX_PIXELS / Math.max(1, w * h)));

const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
export const ease = (k) => k * k * (3 - 2 * k);
const apart = (a, b) => Math.hypot(b[0] - a[0], b[1] - a[1], b[2] - a[2]);

/** Seconds of a soft flight between two places. */
export const flight = (a, b) => clamp(1.2 + apart(a, b) / 2.4, 1.5, 7);
/** Where he is at k (0 to 1) of it: eased, over a low arc. */
export function flightAt(a, b, k) {
  const e = ease(k), lift = Math.min(2.4, apart(a, b) * 0.2) * 4 * e * (1 - e);
  return [a[0] + (b[0] - a[0]) * e, a[1] + (b[1] - a[1]) * e + lift, a[2] + (b[2] - a[2]) * e];
}

const TURN = Math.PI * 2;
/** From one heading to another by the short way (radians). */
export function turnTo(a, b, k) {
  const d = ((b - a + Math.PI) % TURN + TURN) % TURN - Math.PI;
  return a + d * k;
}

/** How far the boat is on its way at second t (0 to 1), or null between two passes; the first one comes soon after opening. */
export function boatAt(t, { seconds, every }, first = 8) {
  const k = t < first ? 1 : ((t - first) % Math.max(every, seconds)) / seconds;
  return k < 1 ? k : null;
}

/** Keeps the words apart, in place: the first given stays, a later one that would cover it moves up. Boxes hang by their bottom centre. */
export function spread(boxes, gap = 4) {
  const done = [];
  for (const b of boxes) {
    for (let moved = true; moved;) {
      moved = false;
      for (const d of done) {
        if (Math.abs(b.x - d.x) >= (b.w + d.w) / 2 + gap || b.y <= d.y - d.h - gap || b.y - b.h >= d.y + gap) continue;
        b.y = d.y - d.h - gap;
        moved = true;
      }
    }
    done.push(b);
  }
  return boxes;
}

// What each doing looks like: [how much, seconds a swing] of turning (radians), bowing (radians) and rising (the island's metres).
const MOVES = {
  rest: { yaw: [0.12, 11], tilt: [0.02, 7], rise: [0.05, 5.5] },
  plan: { yaw: [0.5, 8], tilt: [0.05, 4], rise: [0.03, 4] },       // from one to the other
  search: { yaw: [0.4, 4.4], tilt: [0.08, 3.1], rise: [0.05, 3] }, // looks around
  read: { yaw: [0.08, 6.5], tilt: [0.12, 3.4], rise: [0.02, 5] },  // follows the lines
  check: { yaw: [0.3, 2.8], tilt: [0.05, 5.6], rise: [0.02, 4] },  // between two sources
  write: { yaw: [0.05, 5], tilt: [0.07, 1.1], rise: [0.015, 0.9] },
};
/** The small movement of what he does at second t: {yaw, tilt, rise}. Each has his own beat. */
export function moveOf(s, t) {
  const m = MOVES[s?.state === 'work' ? s.doing ?? 'read' : 'rest'] ?? MOVES.read, own = (s?.id ?? 0) * 1.7;
  const wave = ([much, seconds], shift) => much * Math.sin((TURN * t) / seconds + own + shift);
  return { yaw: wave(m.yaw, 0), tilt: wave(m.tilt, 1), rise: wave(m.rise, 2) };
}
