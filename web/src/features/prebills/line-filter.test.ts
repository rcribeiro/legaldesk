import assert from "node:assert/strict";
import { test } from "node:test";

import {
  apiCondition,
  BUILT_IN_FILTERS,
  FACT_FIELDS,
  filterFailure,
  freeSlot,
  lineFields,
  linesApi,
  savedFilters,
  SAVED_FILTER_PREFIX,
  type LineFieldText,
  usesFacts,
  usesNarrative,
  NARRATIVE_FIELD,
} from "./line-filter.ts";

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

test("the Time Entry's facts: Productive Time in minutes, approval as one condition, offered only with lineFacts", () => {
  assert.equal(apiCondition({ field: "productiveHours", op: "lt", value: "0.75" }), "productiveMinutes:lt:45");
  assert.equal(linesApi([], "and", [{ field: "productiveHours", descending: false }]), "sort=productiveMinutes");
  assert.equal(
    linesApi([{ field: "approval", op: "in", value: "Approved,Rejected" }], "and"),
    "f=approval%3Ain%3AApproved%2CRejected",
  );
  const text = new Proxy({}, { get: (_, key) => (key === "changed" || key === "approvalStates" ? {} : String(key)) });
  const options = {
    amounts: false,
    categories: [],
    professionals: [],
    matters: null,
    activityTypes: [{ id: "a", name: "Audiência" }],
  };
  const keys = (lineFacts: boolean) => lineFields(text as LineFieldText, { ...options, lineFacts }).map((f) => f.key);
  assert.deepEqual(
    keys(true).filter((k) => FACT_FIELDS.has(k)),
    ["workedBy", "activityType", "productiveHours", "billingReviewed", "approval", "office", "practiceGroup"],
  );
  // Descrição (step 8b2b) only inside one section: Todos os casos (a list of Matters) doesn't offer it.
  assert.equal(keys(true).includes(NARRATIVE_FIELD), true);
  assert.equal(
    lineFields(text as LineFieldText, { ...options, lineFacts: true, matters: [] })
      .map((f) => f.key)
      .includes(NARRATIVE_FIELD),
    false,
  );
  assert.deepEqual(
    keys(false).filter((k) => FACT_FIELDS.has(k)),
    [],
  );
  // "Não revisados" reads the facts; the other built-in filters don't.
  assert.deepEqual(
    BUILT_IN_FILTERS.filter((f) => f.facts).map((f) => f.conditions),
    [["billingReviewed:eq:false"]],
  );
});

test("a saved filter on the entry's facts is told apart, so an older Pre-bill disables it with the reason", () => {
  assert.equal(usesFacts(["workedBy:in:a", "edited:eq:true"]), true);
  assert.equal(usesFacts(["approval:notIn:Approved"]), true);
  assert.equal(usesFacts(["productiveHours:gt:1"]), true);
  assert.equal(usesFacts(["edited:eq:true", "billableHours:gt:1"]), false);
  assert.equal(usesFacts([]), false);
  assert.equal(usesFacts(BUILT_IN_FILTERS.find((f) => f.id === "notReviewed")!.conditions), true);
});

test("a 422 line-facts-missing says why; a 400 is a refused filter; anything else an error", () => {
  assert.equal(filterFailure(422, "line-facts-missing"), "factsMissing");
  assert.equal(filterFailure(422, "other"), "error");
  assert.equal(filterFailure(400), "refused");
  assert.equal(filterFailure(500), "error");
  // Descrição joined by OU, or over several sections: each says what to do.
  assert.equal(filterFailure(400, "narrative-needs-and"), "narrativeOr");
  assert.equal(filterFailure(422, "narrative-needs-section"), "narrativeSection");
});

test("Descrição is told apart in the conditions", () => {
  assert.equal(usesNarrative([{ field: "narrative" }, { field: "day" }]), true);
  assert.equal(usesNarrative([{ field: "day" }]), false);
});
