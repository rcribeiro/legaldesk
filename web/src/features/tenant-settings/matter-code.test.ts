import assert from "node:assert/strict";
import { test } from "node:test";

import { formatMatterCode } from "./matter-code.ts";

test("the format writes the Matter Code as the server does", () => {
  assert.equal(formatMatterCode("{client}/{number}", "1023", "7"), "1023/7");
  assert.equal(formatMatterCode("{client}-{number:3}", "1023", "7"), "1023-007");
  assert.equal(formatMatterCode("{number:6}", "1023", "104234"), "104234");
  assert.equal(formatMatterCode("CS-{client}.{number:2}", "45", "3"), "CS-45.03");
});

test("invalid formats give no example", () => {
  assert.equal(formatMatterCode("{client}", "1023", "7"), null);
  assert.equal(formatMatterCode("{client} {number}", "1023", "7"), null);
  assert.equal(formatMatterCode("{numero}", "1023", "7"), null);
});
