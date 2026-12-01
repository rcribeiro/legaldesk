import assert from "node:assert/strict";
import { test } from "node:test";

import { firmMonth } from "./firm-month.ts";

test("the firm's month is Brasília's, not UTC's, at the turn of a month", () => {
  assert.equal(firmMonth(new Date("2026-12-01T00:30:00Z")), "2026-11");
  assert.equal(firmMonth(new Date("2026-12-01T03:30:00Z")), "2026-12");
});
