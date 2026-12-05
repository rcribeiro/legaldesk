import assert from "node:assert/strict";
import { test } from "node:test";

import { apiCondition, freeSlot, linesApi, savedFilters, SAVED_FILTER_PREFIX } from "./line-filter.ts";

test("hours in the address are sent in whole minutes", () => {
  assert.equal(apiCondition({ field: "billableHours", op: "gt", value: "1.5" }), "billableMinutes:gt:90");
  assert.equal(apiCondition({ field: "workedHours", op: "between", value: "0.25,2" }), "workedMinutes:between:15,120");
});

test("Editado no campo stays one condition over its fields, whatever the join", () => {
  assert.equal(
    apiCondition({ field: "changedFields", op: "in", value: "day,narrative" }),
    "changedFields:in:day,narrative",
  );
  assert.equal(
    linesApi(
      [
        { field: "changedFields", op: "notIn", value: "day,narrative" },
        { field: "edited", op: "eq", value: "true" },
      ],
      "or",
    ),
    "f=changedFields%3AnotIn%3Aday%2Cnarrative&f=edited%3Aeq%3Atrue&join=or",
  );
});

test("the view's API parameters: OU only with more than one condition, the sort in minutes", () => {
  assert.equal(linesApi([], "or"), "");
  assert.equal(linesApi([{ field: "edited", op: "eq", value: "true" }], "or"), "f=edited%3Aeq%3Atrue");
  assert.equal(
    linesApi(
      [
        { field: "edited", op: "eq", value: "true" },
        { field: "state", op: "in", value: "NonBillable" },
      ],
      "or",
      [{ field: "billableHours", descending: true }],
    ),
    "f=edited%3Aeq%3Atrue&f=state%3Ain%3ANonBillable&join=or&sort=-billableMinutes",
  );
});

test("saved filters: one per preference, values that are not filters skipped, the first free slot", () => {
  const values = {
    [`${SAVED_FILTER_PREFIX}1`]: JSON.stringify({ name: "Altos", conditions: ["value:gt:1000"], join: "or" }),
    [`${SAVED_FILTER_PREFIX}2`]: "not json",
    [`${SAVED_FILTER_PREFIX}3`]: JSON.stringify({ name: 3 }),
    "grid.density": "compact",
  };
  assert.deepEqual(savedFilters(values), [
    { slot: `${SAVED_FILTER_PREFIX}1`, filter: { name: "Altos", conditions: ["value:gt:1000"], join: "or" } },
  ]);
  assert.equal(freeSlot(values), `${SAVED_FILTER_PREFIX}4`);
  assert.equal(freeSlot({}), `${SAVED_FILTER_PREFIX}1`);
  const full = Object.fromEntries(Array.from({ length: 20 }, (_, n) => [`${SAVED_FILTER_PREFIX}${n + 1}`, "x"]));
  assert.equal(freeSlot(full), null);
});
