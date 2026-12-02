import assert from "node:assert/strict";
import { test } from "node:test";

import { editableDecimal, importSources, parseDecimal, ratesQuery } from "./indicators.ts";

test("parseDecimal reads a comma or a point", () => {
  assert.deepEqual(parseDecimal("5,1234"), { value: 5.1234, tooPrecise: false });
  assert.deepEqual(parseDecimal(" 0.33 "), { value: 0.33, tooPrecise: false });
  assert.deepEqual(parseDecimal("-0,1"), { value: -0.1, tooPrecise: false });
});

test("parseDecimal refuses what isn't a number and flags what a JSON number can't carry", () => {
  assert.equal(parseDecimal("5,1.2"), null);
  assert.equal(parseDecimal("abc"), null);
  assert.equal(parseDecimal("5,12345678901")?.tooPrecise, true); // 11 decimals
  assert.equal(parseDecimal("1234567,123456789")?.tooPrecise, true); // 16 digits
});

test("editableDecimal has no grouping, so an edited value parses back", () => {
  assert.equal(editableDecimal(12345.6789, "pt-BR"), "12345,6789");
  assert.equal(editableDecimal(12345.6789, "en-US"), "12345.6789");
  assert.deepEqual(parseDecimal(editableDecimal(1234567.25, "pt-BR")), { value: 1234567.25, tooPrecise: false });
});

test("ratesQuery sends only the filters set, and 'to' only with 'from'", () => {
  assert.equal(ratesQuery({ from: "", to: "", until: "", version: "0-0" }), "r=0-0");
  assert.equal(ratesQuery({ from: "", to: "BRL", until: "", version: "1" }), "r=1");
  assert.equal(
    ratesQuery({ from: "USD", to: "BRL", until: "2027-03-31", version: "1" }),
    "from=USD&to=BRL&until=2027-03-31&r=1",
  );
});

test("importSources tells failed from skipped sources", () => {
  assert.deepEqual(importSources(["ptax:USD", "skipped:sgs:INPC", "nonsense"]), [
    { kind: "ptax", code: "USD", skipped: false },
    { kind: "sgs", code: "INPC", skipped: true },
  ]);
});
