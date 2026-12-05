import assert from "node:assert/strict";
import { test } from "node:test";

import { numberCondition } from "./number-filter.ts";

test("a typed number or range becomes the list's number condition", () => {
  assert.equal(numberCondition(" 98 "), "number:eq:98");
  assert.equal(numberCondition("90-120"), "number:between:90,120");
  assert.equal(numberCondition("120 – 90"), "number:between:90,120");
  assert.equal(numberCondition("90 a 120"), "number:between:90,120");
  assert.equal(numberCondition("7-7"), "number:eq:7");
  assert.equal(numberCondition(""), undefined);
  assert.equal(numberCondition("abc"), null);
  assert.equal(numberCondition("9-"), null);
});
