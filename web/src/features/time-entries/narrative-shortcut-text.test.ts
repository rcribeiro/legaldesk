import assert from "node:assert/strict";
import { test } from "node:test";

import { foldWord, replaceWordBefore, wordBefore } from "./narrative-shortcut-text.ts";

test("the word before the caret is found and replaced, ignoring case and accents when matched", () => {
  assert.deepEqual(wordBefore("Elaboração da pi", 16), { word: "pi", start: 14 });
  assert.equal(wordBefore("Elaboração da ", 14), null);
  assert.deepEqual(replaceWordBefore("Elaboração da pi hoje", 16, "petição inicial"), {
    text: "Elaboração da petição inicial hoje",
    caret: 29,
  });
  assert.equal(foldWord("PÍ"), foldWord("pi"));
});
