import assert from "node:assert/strict";
import { test } from "node:test";

import { CHANGED, type PrebillLine } from "./api.ts";
import { selectionSummary, zeroUndoPlan, zeroUndoTargets, type ZeroedLine } from "./selection.ts";

const line = (over: Partial<PrebillLine>): PrebillLine =>
  ({
    id: "l",
    kind: "Time",
    state: "Billable",
    minutes: 60,
    value: 400,
    edited: false,
    entryVersion: 1,
    ...over,
  }) as PrebillLine;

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

test("the summary rounds the exact sum to cents half away from zero, as the server's Money.Round", () => {
  // 0,005 + 0,010 = 0,015 exactly → 0,02 (the double 0.015 would format as 0,01).
  assert.equal(selectionSummary([line({ value: 0.005 }), line({ value: 0.01 })]).value, 0.02);
  assert.equal(selectionSummary([line({ value: 0.125 }), line({ value: 0.12 })]).value, 0.25); // 0,245 → 0,25
  assert.equal(selectionSummary([line({ value: -0.005 }), line({ value: -0.01 })]).value, -0.02);
  assert.equal(selectionSummary([line({ value: 0.0049 })]).value, 0);
});

const zeroed = (id: string, before: Partial<PrebillLine>): ZeroedLine => ({
  before: line({ id, entryVersion: 1, ...before }),
  after: line({ id, entryVersion: 2, minutes: 0, value: 0, edited: true, changedFields: CHANGED.billableMinutes }),
});

test("Desfazer leaves a line changed since Zerar as it is, and counts it", () => {
  const all = [zeroed("a", {}), zeroed("b", {}), zeroed("c", {})];
  const now = new Map<string, PrebillLine>([
    ["a", all[0]!.after], // as Zerar left it
    ["b", { ...all[1]!.after, entryVersion: 3, minutes: 45 }], // the User set 0:45 after Zerar
    ["c", { ...all[2]!.after, entryVersion: 3 }], // saved again (another field), time still 0
  ]);
  const targets = zeroUndoTargets(all, (id) => now.get(id));
  assert.deepEqual(
    targets.lines.map((z) => z.after.id),
    ["a"],
  );
  assert.equal(targets.changed, 2);
  // A line the grid no longer holds is judged by Zerar's answer (the server's version check still guards it).
  assert.equal(zeroUndoTargets(all, () => undefined).changed, 0);
});

test("undoing Zerar restores untouched times and sets edited ones back, grouped by time, with Zerar's versions", () => {
  const plan = zeroUndoPlan([
    zeroed("a", { minutes: 60 }),
    zeroed("b", { minutes: 30, edited: true, changedFields: CHANGED.billableMinutes }),
    zeroed("c", { minutes: 30, edited: true, changedFields: CHANGED.billableMinutes | CHANGED.value }),
    zeroed("d", { minutes: 45, edited: true, changedFields: CHANGED.day }),
  ]);
  assert.deepEqual(
    plan.restore.map((l) => [l.id, l.entryVersion]),
    [
      ["a", 2],
      ["d", 2],
    ],
  );
  assert.deepEqual(
    plan.set.map((s) => [s.minutes, s.lines.map((l) => [l.id, l.entryVersion])]),
    [
      [
        30,
        [
          ["b", 2],
          ["c", 2],
        ],
      ],
    ],
  );
});
