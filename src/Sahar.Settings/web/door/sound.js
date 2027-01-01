// The soft sound of a place inside her: a slow chord, a little air, a bell now and then. Made here, no file. Off with one press (he is asked
// nothing again: it is kept), and silent whenever she must be quiet (`quiet` from the engine: the call to prayer, a call, do not disturb).
/** Hertz: the chord, and the bells over it. Every place has its own. */
export const CHORDS = {
  palace: [110, 164.8, 220, 277.2], hall: [98, 146.8, 220, 293.7], research: [98, 146.8, 196, 246.9], memory: [87.3, 130.8, 174.6, 220], review: [103.8, 155.6, 207.7, 261.6], security: [82.4, 123.5, 164.8, 246.9],
  cyber: [92.5, 138.6, 185, 277.2], programming: [110, 146.8, 220, 329.6], shop: [130.8, 164.8, 196, 293.7], fun: [146.8, 185, 220, 329.6], rest: [73.4, 110, 146.8, 185],
};
const BELLS = [2, 2.25, 2.5, 3, 3.375, 4], LOUD = 0.055;

export function openSound(box = globalThis.localStorage, Audio = globalThis.AudioContext) {
  let on = true, quiet = false, a = null, out = null, air = null, voices = [], place = 'palace', bell = 0;
  try { on = box?.getItem('door-sound') !== 'off'; } catch { /* no memory: it plays */ }
  const level = () => { if (a) out.gain.setTargetAtTime(on && !quiet ? LOUD : 0, a.currentTime, 0.5); };
  function tune() { const c = CHORDS[place] ?? CHORDS.palace; voices.forEach((o, i) => o.frequency.setTargetAtTime(c[i >> 1] * (i % 2 ? 1.003 : 0.997), a.currentTime, 1.4)); }
  function ring() {
    clearTimeout(bell); if (!a) return;
    if (on && !quiet && a.state === 'running') { const c = CHORDS[place] ?? CHORDS.palace, o = a.createOscillator(), g = a.createGain(), t = a.currentTime; o.frequency.value = c[2] * BELLS[(Math.random() * BELLS.length) | 0]; g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(0.5, t + 0.02); g.gain.exponentialRampToValueAtTime(0.001, t + 3.2); o.connect(g).connect(out); o.start(t); o.stop(t + 3.3); }
    bell = setTimeout(ring, 3500 + Math.random() * 6500);
  }
  return {
    get on() { return on; },
    /** From his first touch inside (a browser makes no sound before one). */
    start() {
      if (a || !Audio) return; a = new Audio(); out = a.createGain(); out.gain.value = 0; out.connect(a.destination);
      const soft = a.createBiquadFilter(); soft.type = 'lowpass'; soft.frequency.value = 620; soft.connect(out);
      for (let i = 0; i < 8; i++) { const o = a.createOscillator(), g = a.createGain(), w = a.createOscillator(), d = a.createGain(); o.type = i < 4 ? 'triangle' : 'sine'; g.gain.value = 0.2; w.frequency.value = 0.05 + i * 0.013; d.gain.value = 0.11; w.connect(d).connect(g.gain); o.connect(g).connect(soft); o.start(); w.start(); voices.push(o); }
      const n = a.createBuffer(1, a.sampleRate * 2, a.sampleRate), q = n.getChannelData(0); let b = 0; for (let i = 0; i < q.length; i++) { b = b * 0.985 + (Math.random() * 2 - 1) * 0.015; q[i] = b * 3; }
      air = a.createBufferSource(); air.buffer = n; air.loop = true; const g = a.createGain(); g.gain.value = 0.35; air.connect(g).connect(soft); air.start();
      tune(); level(); bell = setTimeout(ring, 2500);
    },
    place(id) { if (id === place) return; place = id; if (a) tune(); },
    hush(q) { if (q !== quiet) { quiet = q; level(); } },
    press() { on = !on; try { box?.setItem('door-sound', on ? 'on' : 'off'); } catch { /* kept for this visit only */ } level(); return on; },
    close() { clearTimeout(bell); const was = a; a = null; if (was) { out.gain.setTargetAtTime(0, was.currentTime, 0.25); setTimeout(() => was.close(), 1200); } },
  };
}
