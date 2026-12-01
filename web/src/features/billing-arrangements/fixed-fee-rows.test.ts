import assert from "node:assert/strict";
import { test } from "node:test";

import { fixedFeeBody, fixedFeeNumberErrors, fixedFeeOf } from "./fixed-fee-rows.ts";

test("the fields that aren't numbers in the User's language are named instead of sent", () => {
  const row = { ...fixedFeeOf(null, "pt-BR"), baseValue: "5.000,00", periodicityMonths: "um" };
  assert.deepEqual(fixedFeeNumberErrors(row, "pt-BR"), ["fixedFee.periodicityMonths"]);
  assert.deepEqual(fixedFeeNumberErrors({ ...row, periodicityMonths: "1" }, "en"), ["fixedFee.baseValue"]);
});

test("the amount sent is the one read in the User's language", () => {
  assert.equal(fixedFeeBody({ ...fixedFeeOf(null, "pt-BR"), baseValue: "5.000" }, "pt-BR").baseValue, 5000);
  assert.equal(fixedFeeBody({ ...fixedFeeOf(null, "en"), baseValue: "5,000.50" }, "en").baseValue, 5000.5);
});
