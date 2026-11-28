// Runs tests/conformance/expressions.json, the cases the .NET engine also runs (ADR-0023). `npm test`
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

import { ExpressionError, evaluate, evaluateCondition } from "./expressions.ts";

type Case = { id: string; context: Record<string, unknown>; expression: string; expected: unknown };
const file = new URL("../../../tests/conformance/expressions.json", import.meta.url);
const { cases } = JSON.parse(readFileSync(file, "utf8")) as { cases: Case[] };

/** Numbers compare as exact decimals of their shortest form (65 == 65.0); everything else as text. */
const canonical = (v: unknown) => (typeof v === "number" ? String(Number(v.toString())) : String(v));

for (const c of cases) {
  test(c.id, () => {
    const wantsError = typeof c.expected === "object" && c.expected !== null && "error" in c.expected;
    if (wantsError) {
      assert.throws(() => evaluate(c.expression, c.context), ExpressionError);
      return;
    }
    assert.equal(canonical(evaluate(c.expression, c.context)), canonical(c.expected));
  });
}

test("a Condition must return a boolean", () => {
  assert.throws(() => evaluateCondition("1 + 1", {}), ExpressionError);
});

test("syntax errors are ExpressionErrors", () => {
  assert.throws(() => evaluate("1 +", {}), ExpressionError);
});
