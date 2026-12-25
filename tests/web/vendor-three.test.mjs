// 2أ: three.js 0.187 inside the page folder (no internet, no import map). Each file is the one THIRD-PARTY.txt names, by its
// SHA-256 (LF line ends: a Windows checkout may hold CRLF), and reaches only its neighbours by a relative path.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readdirSync, readFileSync } from 'node:fs';

const dir = new URL('../../src/Sahar.Settings/web/vendor/three/', import.meta.url);
const read = (name) => readFileSync(new URL(name, dir), 'utf8').replaceAll('\r\n', '\n');
const notices = readFileSync(new URL('../../packaging/THIRD-PARTY.txt', import.meta.url), 'utf8');

test('three.js: every file is named in THIRD-PARTY.txt with its SHA-256, and nothing else is in the folder', () => {
  const named = new Map([...notices.matchAll(/^\s+([\w.]+\.js|LICENSE) ([0-9a-f]{64})\s*$/gm)].map((m) => [m[1], m[2]]));
  assert.deepEqual(readdirSync(dir).sort(), [...named.keys()].sort());
  assert.ok(named.size >= 5, `only ${named.size} files named`);
  for (const [name, sha] of named) assert.equal(createHash('sha256').update(read(name)).digest('hex'), sha, name);
});

test('three.js: imports stay inside the folder (the page has no import map), and no code is made from text', () => {
  for (const name of readdirSync(dir).filter((n) => n.endsWith('.js'))) {
    const code = read(name).replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1');
    const from = [...code.matchAll(/^(?:import|export)\b[^;'"]*?from\s*['"]([^'"]+)['"]/gm)].map((m) => m[1]);
    for (const f of from) assert.ok(/^\.\/[\w.]+\.js$/.test(f) && readdirSync(dir).includes(f.slice(2)), `${name} imports ${f}`);
    assert.doesNotMatch(code, /\beval\(|new Function\(|importScripts\(/, name);   // the page's CSP refuses it anyway
  }
});
