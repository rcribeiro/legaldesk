import assert from "node:assert/strict";
import { test } from "node:test";

import { matching } from "./narrative-match.ts";

test("suggestions complete the typed text ignoring case and accents, newest first", () => {
  const items = ["Análise do contrato", "Reunião com o cliente", "analise preliminar"];
  assert.deepEqual(matching(items, "an"), ["Análise do contrato", "analise preliminar"]);
  assert.deepEqual(matching(items, "REU"), ["Reunião com o cliente"]);
  assert.deepEqual(matching(items, ""), items);
  assert.deepEqual(matching(items, "Análise do contrato"), []);
});
