import assert from "node:assert/strict";
import { test } from "node:test";

import { feeTypeOptionLabel } from "./fee-type-label.ts";

test("a fee type named as its billing method is listed once; another name shows the method", () => {
  assert.equal(feeTypeOptionLabel("Hora", "Hora"), "Hora");
  assert.equal(feeTypeOptionLabel("HORÁRIO", "horario"), "HORÁRIO");
  assert.equal(feeTypeOptionLabel("Mensalidade", "Fixo – parcelado"), "Mensalidade (Fixo – parcelado)");
});
