// The door's own rules, without drawing (tests/web/door.test.mjs): when each thing happens, how far he may turn, and the pace.
export const clamp = (x, lo = 0, hi = 1) => Math.min(hi, Math.max(lo, x));
export const smooth = (a, b, x) => { const k = clamp((x - a) / (b - a)); return k * k * (3 - 2 * k); };
export const mix = (a, b, k) => a + (b - a) * k;
export const mix3 = (a, b, k) => a.map((v, i) => mix(v, b[i], k));

/** Seconds from his touch: she scatters, the night is whole, her world comes in, the grains rest. */
export const OPEN = 3.1, NIGHT = 2.1, WALK = 6, BACK = 1.7;
/** Grains: a few while she is still herself, more as she becomes the sky (measured on the quiet chip). */
export const FEW = 40000, MANY = 100000;

/** What is seen `o` seconds after his touch. `ready`: the second her world was ready to be drawn, or null. The night waits for it. */
export function opening(o, ready) {
  const come = ready === null ? o + 1 : Math.max(NIGHT, ready), seen = smooth(come, come + 0.9, o);   // not ready: always a second away
  // While her world is not ready the grains hang just short of their places.
  const k = clamp(o / OPEN), t = ready === null ? Math.min(k, 0.9) : k;
  return { t, her: 1 - smooth(0.05, 0.28, o), night: smooth(0.15, 1.7, o) * (1 - seen), wide: clamp((o - 0.1) / 2.2) ** 1.9, whole: smooth(1.4, NIGHT, o) * (1 - seen),
    world: o >= come, grains: 1 - smooth(come + 0.6, come + 1.6, o), walk: clamp((o - come - 0.4) / WALK), done: o > come + 1.7 };
}

/** The way back, `o` seconds after he asked: everything the other way round, and quicker. */
export function closing(o) {
  const k = clamp((o - 0.3) / BACK), t = 1 - k;
  return { t, grains: smooth(0, 0.3, o), whole: o < 0.45 ? smooth(0, 0.3, o) : 1 - smooth(0.45, 1.2, o), wide: clamp(1 - (o - 0.35) / 1.45) ** 1.6, night: 1 - smooth(1.2, 1.95, o),
    world: o < 0.3, her: smooth(1.7, 1.98, o), done: o >= 2.05 };
}

/** Where he stands and looks on the way to her palace (the film's own path), k from 0 to 1. */
export const FROM = { pos: [46, -80, 236], look: [-6, 20, -40] }, TO = { pos: [32, -60, 112], look: [-4, -90, 4] };
export const way = (k) => { const e = smooth(0, 1, k); return { pos: mix3(FROM.pos, TO.pos, e), look: mix3(FROM.look, TO.look, e) }; };

/** He looks round him: all the way to either side, less up and down (radians). */
export const turned = (yaw, pitch) => ({ yaw: clamp(yaw, -2.4, 2.4), pitch: clamp(pitch, -0.75, 0.9) });

/** The lens: the film's 84 degrees across at 16:10; a narrower window keeps the width, a wider one the height. Returns degrees up and down. */
export function lens(aspect) {
  const across = Math.tan((84 * Math.PI) / 360), high = across / 1.6;
  return (Math.atan(aspect < 1.6 ? across / aspect : high) * 360) / Math.PI;
}

/** Milliseconds between pictures: 30 a second, 20 while her brain needs the computer, 60 while only the grains fly. */
export const slot = ({ busy = false, world = true }) => (!world ? 1000 / 60 : busy ? 50 : 1000 / 30);
