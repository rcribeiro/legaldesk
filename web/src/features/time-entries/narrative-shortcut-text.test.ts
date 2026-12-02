import assert from "node:assert/strict";
import { test } from "node:test";

import { foldWord, replaceWordBefore, WORD_CHARS, wordBefore } from "./narrative-shortcut-text.ts";

test("the word before the caret is found and replaced, ignoring case and accents when matched", () => {
  assert.deepEqual(wordBefore("Elaboração da pi", 16), { word: "pi", start: 14 });
  assert.equal(wordBefore("Elaboração da ", 14), null);
  assert.deepEqual(replaceWordBefore("Elaboração da pi hoje", 16, "petição inicial"), {
    text: "Elaboração da petição inicial hoje",
    caret: 29,
  });
  assert.equal(foldWord("PÍ"), foldWord("pi"));
});

test("a word is never expanded from inside another word", () => {
  // "pi" with the caret between "pi" and "ano" is part of "piano", not the abbreviation.
  assert.equal(wordBefore("o piano", 4), null);
  assert.equal(replaceWordBefore("o piano", 4, "petição inicial"), null);
  // Before a space or punctuation, or at the end, it is a whole word.
  assert.deepEqual(wordBefore("a pi, b", 4), { word: "pi", start: 2 });
  assert.deepEqual(wordBefore("a pi", 4), { word: "pi", start: 2 });
});

test("an abbreviation the field can expand is made of word characters only", () => {
  assert.ok(WORD_CHARS.test("p.i"));
  assert.ok(WORD_CHARS.test("pet-ini_2"));
  assert.ok(!WORD_CHARS.test("p/i"));
  assert.ok(!WORD_CHARS.test("pi!"));
});
