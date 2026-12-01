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

test("an adjustment reads as the User writes it", async () => {
  const { adjustmentText } = await import("./api.ts");
  const number = (v: number, digits = 2) => v.toFixed(digits);
  assert.equal(
    adjustmentText({ adjustment: "AddPercent", percent: -10, amount: null, currency: null }, number, "C"),
    "−10%",
  );
  assert.equal(
    adjustmentText({ adjustment: "AddPercent", percent: 2.5, amount: null, currency: null }, number, "C"),
    "+2.5%",
  );
  assert.equal(
    adjustmentText({ adjustment: "AddAmount", amount: 50, percent: null, currency: "BRL" }, number, "C"),
    "+50.00 BRL",
  );
  assert.equal(
    adjustmentText({ adjustment: "Fixed", amount: 700, percent: null, currency: "BRL" }, number, "C"),
    "700.00 BRL",
  );
  assert.equal(
    adjustmentText({ adjustment: "UseCategoryRate", amount: null, percent: null, currency: null }, number, "C"),
    "C",
  );
});
