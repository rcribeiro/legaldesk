import assert from "node:assert/strict";
import { test } from "node:test";

import { band } from "./month-band.ts";

test("the day's share of its Hours Target falls in LegalDesk 12's four bands", () => {
  assert.equal(band(0, 480), "low");
  assert.equal(band(124, 480), "low"); // 25.8%
  assert.equal(band(125, 480), "partial");
  assert.equal(band(365, 480), "full"); // 76%
  assert.equal(band(480, 480), "full");
  assert.equal(band(481, 480), "over");
  assert.equal(band(60, 0), null); // a day off has no target
});
