import assert from "node:assert/strict";
import { test } from "node:test";

import { monthText, parseMonth } from "./month-text.ts";

test("a month is typed as mm/yyyy or pasted as ISO, and shown as mm/yyyy", () => {
  assert.equal(parseMonth("12/2026"), "2026-12");
  assert.equal(parseMonth(" 1/2027 "), "2027-01");
  assert.equal(parseMonth("2026-03"), "2026-03");
  assert.equal(parseMonth("122026"), "2026-12");
  assert.equal(parseMonth("12 2026"), "2026-12");
  assert.equal(parseMonth("13/2026"), null);
  assert.equal(parseMonth("dezembro"), null);
  assert.equal(parseMonth(""), null);
  assert.equal(monthText("2026-12"), "12/2026");
  assert.equal(monthText(""), "");
});
