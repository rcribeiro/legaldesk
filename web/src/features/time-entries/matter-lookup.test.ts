import assert from "node:assert/strict";
import { test } from "node:test";

import { looksLikeCourtNumber } from "./matter-lookup.ts";

test("a CNJ court number is recognised with or without punctuation", () => {
  assert.equal(looksLikeCourtNumber("0001234-56.2026.8.26.0100"), true);
  assert.equal(looksLikeCourtNumber("00012345620268260100"), true);
});

test("Matter codes, CNPJs and words are not court numbers", () => {
  assert.equal(looksLikeCourtNumber("1023/7"), false);
  assert.equal(looksLikeCourtNumber("12.345.678/0001-90"), false);
  assert.equal(looksLikeCourtNumber("avila trab"), false);
});
