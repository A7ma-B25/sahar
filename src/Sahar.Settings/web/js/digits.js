// Digits (0.26.1, #6): Western 0-9 everywhere he reads, in each digit's fixed cell so times never jiggle.
// Arabic-Indic / Persian digits are only ever accepted as input; `shown` maps them to Latin.
const INDIC = /[\u0660-\u0669\u06F0-\u06F9\u066A\u066B]/g;

export function shown(s) {
  return String(s).replace(INDIC, (d) => {
    const c = d.charCodeAt(0);
    if (c === 0x066A) return '%';
    if (c === 0x066B) return '.';
    return String(c >= 0x06F0 ? c - 0x06F0 : c - 0x0660);
  });
}

const isDigit = (ch) => (ch >= '0' && ch <= '9') || (ch >= '\u0660' && ch <= '\u0669') || (ch >= '\u06F0' && ch <= '\u06F9');

/** Fills el with text nodes and one <span class="d"> per digit (never innerHTML). */
export function cells(el, text) {
  const doc = el.ownerDocument;
  const parts = [];
  let run = '';
  for (const ch of String(text)) {
    if (isDigit(ch)) {
      if (run) { parts.push(doc.createTextNode(run)); run = ''; }
      const d = doc.createElement('span');
      d.className = 'd';
      d.textContent = ch;
      parts.push(d);
    } else run += ch;
  }
  if (run) parts.push(doc.createTextNode(run));
  el.replaceChildren(...parts);
}
