import { test } from 'node:test';
import assert from 'node:assert/strict';
import { pages, visiblePages } from '../../src/Sahar.Settings/web/js/pages/registry.js';

test('registry: visible pages (0.14: her brain is group 2; 0.16: «شخصية سحر» after it) in four groups + foot', () => {
  const ids = ['sahar', 'menu', 'brain', 'persona', 'models', 'you', 'today', 'prayer', 'listen', 'activities', 'general', 'privacy', 'about'];
  const v = visiblePages({ pages: ids });
  assert.deepEqual(v.map((p) => p.id), ids);
  assert.deepEqual(v.map((p) => p.group), [1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 4, 4, 5]);
});

test('registry: all nineteen pages are known (0.17: «العقل أونلاين»; 0.19: «الأدوات»; 0.21: «باب Claude» shown; 0.22: «قلبها»; 0.26: «دفتري»); sounds is not available', () => {
  assert.equal(pages.length, 19);
  assert.equal(pages.findIndex((p) => p.id === 'tools'), pages.findIndex((p) => p.id === 'online') + 1);
  assert.equal(pages.find((p) => p.id === 'sounds').available, false);
  assert.equal(pages.find((p) => p.id === 'claude').available, true);
  assert.deepEqual(visiblePages({ pages: ['sounds', 'claude', 'sahar'] }).map((p) => p.id), ['sahar', 'claude']);
});

test('registry: a page the host does not list is not shown', () => {
  assert.deepEqual(visiblePages({ pages: ['sahar', 'about'] }).map((p) => p.id), ['sahar', 'about']);
});

test('registry: النشاطات (0.13) sits after listening in the prayer/listening group (third since 0.14), with the pulse icon', () => {
  const v = visiblePages({ pages: ['sahar', 'menu', 'prayer', 'listen', 'activities', 'general', 'privacy', 'about'] });
  assert.deepEqual(v.map((p) => p.id), ['sahar', 'menu', 'prayer', 'listen', 'activities', 'general', 'privacy', 'about']);
  const a = v.find((p) => p.id === 'activities');
  assert.equal(a.group, 3);
  assert.equal(a.icon, 'pulse');
});
