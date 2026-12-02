import assert from "node:assert/strict";
import { test } from "node:test";

import { parseDecimal } from "./indicators.ts";

test("parseDecimal reads a comma or a point", () => {
  assert.deepEqual(parseDecimal("5,1234"), { value: 5.1234, tooPrecise: false });
  assert.deepEqual(parseDecimal(" 0.33 "), { value: 0.33, tooPrecise: false });
  assert.deepEqual(parseDecimal("-0,1"), { value: -0.1, tooPrecise: false });
});

test("parseDecimal refuses what isn't a number and flags what a JSON number can't carry", () => {
  assert.equal(parseDecimal("5,1.2"), null);
  assert.equal(parseDecimal("abc"), null);
  assert.equal(parseDecimal("5,12345678901")?.tooPrecise, true); // 11 decimals
  assert.equal(parseDecimal("1234567,123456789")?.tooPrecise, true); // 16 digits
});
