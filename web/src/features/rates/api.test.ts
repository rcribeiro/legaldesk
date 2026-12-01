import assert from "node:assert/strict";
import { test } from "node:test";

import { parseRate } from "./api.ts";

test("a rate is typed in the User's language, with at most four decimals", () => {
  assert.equal(parseRate("1.234,56", "pt-BR"), 1234.56);
  assert.equal(parseRate("450,5", "es"), 450.5);
  assert.equal(parseRate("450.5", "pt-BR"), 450.5);
  assert.equal(parseRate("1,234.56", "en"), 1234.56);
  assert.equal(parseRate("0", "en"), 0);
  assert.equal(parseRate("-1", "pt-BR"), null);
  assert.equal(parseRate("1,23456", "pt-BR"), null);
  assert.equal(parseRate("abc", "en"), null);
  assert.equal(parseRate("", "en"), null);
});
