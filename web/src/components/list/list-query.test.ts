import assert from "node:assert/strict";
import { test } from "node:test";

import {
  apiListParams,
  formatCondition,
  formatSort,
  isComplete,
  nextSort,
  operatorsFor,
  parseCondition,
  parseSort,
  withChanges,
} from "./list-query.ts";

test("a click sorts ascending, then descending, then back to the default", () => {
  let sort = nextSort([], "name", false);
  assert.equal(formatSort(sort), "name");
  sort = nextSort(sort, "name", false);
  assert.equal(formatSort(sort), "-name");
  sort = nextSort(sort, "name", false);
  assert.equal(formatSort(sort), "");
});

test("a click on another column replaces the sort; Shift adds a key", () => {
  assert.equal(formatSort(nextSort(parseSort("name,-code"), "openedOn", false)), "openedOn");
  assert.equal(formatSort(nextSort(parseSort("name"), "openedOn", true)), "name,openedOn");
  assert.equal(formatSort(nextSort(parseSort("name,openedOn"), "openedOn", true)), "name,-openedOn");
  assert.equal(formatSort(nextSort(parseSort("name,-openedOn"), "openedOn", true)), "name");
  assert.equal(formatSort(nextSort(parseSort("a,b,c"), "d", true)), "b,c,d");
});

test("conditions round-trip, keeping colons in the value", () => {
  assert.deepEqual(parseCondition("name:contains:a:b"), { field: "name", op: "contains", value: "a:b" });
  assert.deepEqual(parseCondition("taxId:empty"), { field: "taxId", op: "empty", value: "" });
  assert.equal(parseCondition("nonsense"), null);
  assert.equal(formatCondition({ field: "taxId", op: "empty", value: "x" }), "taxId:empty");
  assert.equal(
    formatCondition({ field: "openedOn", op: "between", value: "2024-01-01,2024-12-31" }),
    "openedOn:between:2024-01-01,2024-12-31",
  );
});

test("a condition needs its values", () => {
  assert.equal(isComplete({ field: "a", op: "between", value: "2024-01-01," }), false);
  assert.equal(isComplete({ field: "a", op: "between", value: "1,2" }), true);
  assert.equal(isComplete({ field: "a", op: "contains", value: " " }), false);
  assert.equal(isComplete({ field: "a", op: "notEmpty", value: "" }), true);
});

test("operators follow the field type", () => {
  assert.deepEqual(operatorsFor({ key: "b", label: "B", type: "boolean" }), ["eq"]);
  assert.ok(operatorsFor({ key: "d", label: "D", type: "date", nullable: true }).includes("empty"));
  assert.ok(!operatorsFor({ key: "d", label: "D", type: "date" }).includes("empty"));
  assert.deepEqual(operatorsFor({ key: "e", label: "E", type: "enum" }), ["in", "notIn"]);
});

test("URL changes keep the repeated conditions and pass them to the API", () => {
  const params = new URLSearchParams("page=2&sort=-code&f=name:contains:silva&f=stage:in:Lead,Active");
  const next = withChanges(params, { page: "1", search: "" });
  assert.deepEqual(next.getAll("f"), ["name:contains:silva", "stage:in:Lead,Active"]);
  assert.equal(next.get("page"), "1");
  const cleared = withChanges(params, {}, []);
  assert.deepEqual(cleared.getAll("f"), []);
  assert.equal(apiListParams(params), "&sort=-code&f=name%3Acontains%3Asilva&f=stage%3Ain%3ALead%2CActive");
  assert.equal(apiListParams(new URLSearchParams("page=1")), "");
});

test("the primary key toggles; on the default order it flips direction instead of returning to itself", () => {
  assert.equal(formatSort(nextSort(parseSort("name,-openedOn"), "name", false)), "-name");
  assert.equal(formatSort(nextSort(parseSort("-workedOn,-createdAt"), "workedOn", false, true)), "workedOn");
  assert.equal(formatSort(nextSort(parseSort("-workedOn"), "workedOn", false, false)), "");
});

test("only what parses reaches the API", () => {
  const params = new URLSearchParams(
    "sort=name,drop table,-code,a,b&f=name:contains:silva&f=name:like:x&f=x y:eq:1&f=openedOn:between:2024-01-01&f=taxId:empty",
  );
  assert.equal(decodeURIComponent(apiListParams(params)), "&sort=name,-code,a&f=name:contains:silva&f=taxId:empty");
  assert.equal(parseCondition("stage:in:"), null);
});
