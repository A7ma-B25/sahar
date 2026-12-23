// The page ↔ host bridge (plan 0.10c Task 3): requests carry an id; replies echo it. Anything else is a push.
const pending = new Map();
const pushHandlers = [];
let nextId = 1;
const webview = globalThis.chrome && globalThis.chrome.webview;

if (webview) {
  webview.addEventListener('message', (e) => {
    let msg;
    try { msg = JSON.parse(e.data); } catch { return; }
    if (msg && msg.id != null && pending.has(msg.id)) {
      const { resolve, timer } = pending.get(msg.id);
      clearTimeout(timer);
      pending.delete(msg.id);
      resolve(msg);
      return;
    }
    for (const h of pushHandlers) h(msg);
  });
}

// Audit 2026-12-12: how long the page waits for each answer. Longer than the host itself may take (the engine answers
// within 12 s; erasing waits for her to quit and start again; the location asks Windows first), so the page never says
// «ما زبط» for what then happened.
const WAITS = { erase: 60000, locate: 30000, 'mind-forget': 30000, 'mind-big-folder': 45 * 60000 };   // 1ج: the big files (many GB) move between disks
const WAIT = 20000;

/** How long a request of this type waits for its answer (ms). */
export function waitFor(type) { return WAITS[type] ?? WAIT; }

/** Sends {id, type, ...body}; resolves with the reply ({@link waitFor} at most, then {ok:false, error:'timeout'}). */
export function request(type, body = {}) {
  const id = nextId++;
  return new Promise((resolve) => {
    if (!webview) { resolve({ id, type, ok: false, error: 'no-host' }); return; }
    const timer = setTimeout(() => { pending.delete(id); resolve({ id, type, ok: false, error: 'timeout' }); }, waitFor(type));
    pending.set(id, { resolve, timer });
    webview.postMessage(JSON.stringify({ ...body, id, type }));
  });
}

/** A message the host sends unasked ({type:"focus"}). */
export function onPush(handler) { pushHandlers.push(handler); }

/** Tells the host something without waiting (ready, theme). */
export function tell(type, body = {}) {
  if (webview) webview.postMessage(JSON.stringify({ ...body, type }));
}
