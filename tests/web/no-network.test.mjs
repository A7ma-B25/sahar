import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, extname, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = fileURLToPath(new URL('../../src/Sahar.Settings/web', import.meta.url));
function* files(dir) {
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) yield* files(p);
    else yield p;
  }
}

test('no-network: no page file names an address outside https://sahar.settings, and no @import url()', () => {
  let n = 0;
  for (const p of files(web)) {
    if (!['.html', '.css', '.js', '.svg', '.mjs'].includes(extname(p))) continue;
    n++;
    let text = readFileSync(p, 'utf8');
    // 2أ: three.js (vendor/three only) links to papers and docs in its comments; its code is held to the same rule as ours.
    if (p.startsWith(join(web, 'vendor', 'three') + sep)) text = text.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1');
    const urls = text.match(/https?:\/\/[^\s"'`)<>]+/g) ?? [];
    for (const u of urls) {
      // SVG namespaces are names, not requests.
      if (u.startsWith('http://www.w3.org/')) continue;
      // 0.17.1: a pattern with no host (the custom URL's placeholder «https://…/v1», «https://» in a hint) is no request.
      if (!/^https?:\/\/[\p{L}\p{N}]/u.test(u)) continue;
      // 0.19: https://sahar-pictures.example is her Pictures\Sahar folder mapped by the surface host (a reserved name, local).
      assert.ok(u.startsWith('https://sahar.settings') || /^https:\/\/sahar-pictures\.example(?![\w.-])/.test(u), `${p}: ${u}`);
    }
    assert.doesNotMatch(text, /@import\s+url\(/, p);
  }
  assert.ok(n >= 5, `only ${n} files checked`);
});
