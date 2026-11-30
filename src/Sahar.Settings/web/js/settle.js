// 0.25: which draw of the page is the newest, and whether it is done (the test pipe waits on it after «emulate»).
export function drawTracker() {
  let started = 0;
  let finished = 0;
  return {
    begin: () => ++started,
    current: (seq) => seq === started,
    done: (seq) => { if (seq === started) finished = seq; },
    settled: () => finished === started,
  };
}
