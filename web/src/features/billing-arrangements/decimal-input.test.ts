import assert from "node:assert/strict";
import { test } from "node:test";

import { formatDecimalInput, parseDecimalInput } from "./decimal-input.ts";

test("amounts are read in the User's language", () => {
  const cases = [
    ["pt-BR", "5.000", 5000],
    ["pt-BR", "5.000,50", 5000.5],
    ["pt-BR", "5000,5", 5000.5],
    ["pt-BR", "1.234.567,89", 1234567.89],
    ["es", "5.000", 5000],
    ["es", "5.000,50", 5000.5],
    ["en", "5,000", 5000],
    ["en", "5,000.50", 5000.5],
    ["en", "5000.5", 5000.5],
    ["pt-BR", "-2,5", -2.5],
  ] as const;
  for (const [locale, text, value] of cases) assert.equal(parseDecimalInput(text, locale), value, `${locale} ${text}`);
});

test("an amount that isn't a number in the User's language is refused instead of guessed", () => {
  const cases = [
    ["pt-BR", "5,000.50"],
    ["pt-BR", "5,000"],
    ["pt-BR", "5000.50"],
    ["pt-BR", "5.00"],
    ["es", "5,000.50"],
    ["en", "5.000,50"],
    ["en", "5.000"],
    ["en", "5,00"],
    ["pt-BR", "cinco"],
  ] as const;
  for (const [locale, text] of cases) assert.ok(Number.isNaN(parseDecimalInput(text, locale)), `${locale} ${text}`);
});

test("blank is null and a value is written back in the User's language", () => {
  assert.equal(parseDecimalInput("  ", "en"), null);
  assert.equal(formatDecimalInput(5000.5, "pt-BR"), "5000,5");
  assert.equal(formatDecimalInput(5000.5, "en"), "5000.5");
});
