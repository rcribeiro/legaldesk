import assert from "node:assert/strict";
import { test } from "node:test";

import { formatDecimalInput, parseDecimalInput, parseIntegerInput } from "./decimal-input.ts";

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
    ["pt-BR", "R$ 5.000,00", 5000],
    ["pt-BR", "R$ 5.000,00", 5000],
    ["en", "US$ 1,000.50", 1000.5],
    ["en", "1,000.50 USD", 1000.5],
    ["pt-BR", ",5", 0.5],
    ["en", ".5", 0.5],
    ["pt-BR", "10%", 10],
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
    ["pt-BR", ","],
  ] as const;
  for (const [locale, text] of cases) assert.ok(Number.isNaN(parseDecimalInput(text, locale)), `${locale} ${text}`);
});

test("whole-number fields (months, days) refuse decimals", () => {
  assert.equal(parseIntegerInput("3", "pt-BR"), 3);
  assert.ok(Number.isNaN(parseIntegerInput("3,5", "pt-BR")));
  assert.ok(Number.isNaN(parseIntegerInput("3.5", "en")));
  assert.equal(parseIntegerInput("1.200", "pt-BR"), 1200);
});

test("blank is null and a value is written back in the User's language", () => {
  assert.equal(parseDecimalInput("  ", "en"), null);
  assert.equal(formatDecimalInput(5000.5, "pt-BR"), "5000,5");
  assert.equal(formatDecimalInput(5000.5, "en"), "5000.5");
});
