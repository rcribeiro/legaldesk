import assert from "node:assert/strict";
import { test } from "node:test";

import { dayIn } from "./holidays.ts";

test("a yearly holiday falls on its day and month each year; 29 February only in leap years", () => {
  assert.equal(dayIn({ date: "2000-12-25", everyYear: true }, 2027), "2027-12-25");
  assert.equal(dayIn({ date: "2027-02-08", everyYear: false }, 2030), "2027-02-08");
  assert.equal(dayIn({ date: "2000-02-29", everyYear: true }, 2028), "2028-02-29");
  assert.equal(dayIn({ date: "2000-02-29", everyYear: true }, 2027), null);
  assert.equal(dayIn({ date: "2000-02-29", everyYear: true }, 2100), null);
});
