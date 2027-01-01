// The sound of a place inside her: every place has one, one press keeps it off, and nothing sounds while she must be quiet.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { CHORDS, openSound } from '../../src/Sahar.Settings/web/door/sound.js';

const places = JSON.parse(readFileSync(new URL('../../src/Sahar.Settings/web/door/places.json', import.meta.url), 'utf8'));
const store = () => { const m = new Map(); return { getItem: (k) => m.get(k) ?? null, setItem: (k, v) => m.set(k, v) }; };
const gains = [];
class Fake { constructor() { this.currentTime = 0; this.sampleRate = 100; this.state = 'running'; this.destination = {}; } param() { const p = { value: 0, setTargetAtTime: (v) => { p.value = v; }, setValueAtTime() {}, linearRampToValueAtTime() {}, exponentialRampToValueAtTime() {} }; return p; }
  node(x = {}) { return { connect: (n) => n, start() {}, stop() {}, ...x }; } createGain() { const g = this.node({ gain: this.param() }); gains.push(g); return g; } createOscillator() { return this.node({ frequency: this.param() }); } createBiquadFilter() { return this.node({ frequency: this.param() }); } createBuffer(_, n) { return { getChannelData: () => new Float32Array(n) }; } createBufferSource() { return this.node(); } close() {} }

test('every place has its chord', () => { for (const id of Object.keys(places)) assert.equal(CHORDS[id]?.length, 4, id); });
test('one press, and it stays off the next time', () => {
  const box = store(), s = openSound(box, Fake); gains.length = 0; s.start(); assert.ok(gains[0].gain.value > 0 && gains[0].gain.value < 0.1); assert.equal(s.press(), false); assert.equal(gains[0].gain.value, 0); s.close();
  assert.equal(openSound(box, Fake).on, false);
});
test('when she must be quiet nothing sounds, and it comes back after', () => {
  const s = openSound(store(), Fake); gains.length = 0; s.hush(true); s.start(); assert.equal(gains[0].gain.value, 0); s.hush(false); assert.ok(gains[0].gain.value > 0); s.close();
});
