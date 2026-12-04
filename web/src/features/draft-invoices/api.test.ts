import assert from "node:assert/strict";
import { test } from "node:test";

import { documentNumber, draftQuery } from "./api.ts";

test("a document number carries its series prefix", () => {
  assert.equal(documentNumber({ prefix: "SP-", number: 42 }), "SP-42");
  assert.equal(documentNumber({ prefix: null, number: 7 }), "7");
});

test("the query drops empty filters", () => {
  assert.equal(draftQuery({ tab: "awaiting", clientId: "" }, { pageSize: "25" }), "tab=awaiting&pageSize=25");
});
