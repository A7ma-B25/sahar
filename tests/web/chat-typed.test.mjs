// 0.41.4 laptop trial: typing in the chat window never warmed her local brain (the 18 s load waited for «إرسال»).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { typedDue, TYPED_EVERY } from '../../src/Sahar.Settings/web/surfaces/chatviews.js';

test('the first keystroke tells the engine, then at most once per half minute', () => {
  assert.equal(TYPED_EVERY, 30000);
  assert.equal(typedDue(-Infinity, 1000), true);   // chat.js starts from "never"
  assert.equal(typedDue(1000, 1000 + 29999), false);
  assert.equal(typedDue(1000, 1000 + 30000), true);
});
