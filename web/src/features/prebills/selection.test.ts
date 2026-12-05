import assert from "node:assert/strict";
import { test } from "node:test";

import { CHANGED, type PrebillLine } from "./api.ts";
import { selectionSummary, zeroUndoPlan } from "./selection.ts";

const line = (over: Partial<PrebillLine>): PrebillLine =>
  ({ id: "l", kind: "Time", state: "Billable", minutes: 60, value: 400, edited: false, ...over }) as PrebillLine;

test("the summary counts every checked line and adds time and value of the billable ones exactly", () => {
  const s = selectionSummary([
    line({ id: "a", minutes: 30, value: 0.1 }),
    line({ id: "b", minutes: 90, value: 0.2 }),
    line({ id: "c", state: "NonBillable", minutes: 60, value: 400 }),
  ]);
  assert.deepEqual(s, { count: 3, minutes: 120, value: 0.3 }); // 0.1 + 0.2 is 0.3 here, not 0.30000000000000004
  assert.equal(selectionSummary([line({ value: 133.3333333333 }), line({ value: 66.6666666667 })]).value, 200);
  assert.equal(selectionSummary([line({ value: null })]).value, null);
  assert.equal(selectionSummary([line({ value: -12.5 }), line({ value: 2.25 })]).value, -10.25);
});

test("undoing Zerar restores untouched times and sets edited ones back, grouped by time", () => {
  const plan = zeroUndoPlan([
    line({ id: "a", minutes: 60 }),
    line({ id: "b", minutes: 30, edited: true, changedFields: CHANGED.billableMinutes }),
    line({ id: "c", minutes: 30, edited: true, changedFields: CHANGED.billableMinutes | CHANGED.value }),
    line({ id: "d", minutes: 45, edited: true, changedFields: CHANGED.day }),
  ]);
  assert.deepEqual(
    plan.restore.map((l) => l.id),
    ["a", "d"],
  );
  assert.deepEqual(
    plan.set.map((s) => [s.minutes, s.lines.map((l) => l.id)]),
    [[30, ["b", "c"]]],
  );
});
