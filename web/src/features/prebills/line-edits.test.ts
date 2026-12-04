import assert from "node:assert/strict";
import { test } from "node:test";

import type { PrebillLine } from "./api.ts";
import {
  changedSince,
  holds,
  isCellField,
  keptFields,
  mayResendStale,
  parseMinutes,
  refusals,
  replaceLines,
  readTyped,
  reviewBody,
  undoSteps,
  untilRefused,
  valueOfField,
  whyNot,
  type EditContext,
} from "./line-edits.ts";

const line = (over: Partial<PrebillLine> = {}): PrebillLine =>
  ({
    id: "l1",
    kind: "Time",
    reviewState: "Approved/Pending",
    edited: false,
    activityZeroesTime: false,
    entryVersion: 3,
    state: "Billable",
    ...over,
  }) as PrebillLine;

const ctx = (over: Partial<EditContext> = {}): EditContext => ({
  prebillState: "InReview",
  review: { state: "InReview", reviewerId: "p1" },
  me: "p1",
  reviewAny: false,
  can: () => true,
  ...over,
});

test("the section's reviewer edits while the section and the Pre-bill are open; others need review-edit", () => {
  assert.equal(whyNot("set-billable-time", [line()], ctx()), null);
  assert.equal(
    whyNot("set-billable-time", [line()], ctx({ review: { state: "Pending", reviewerId: "p2" } })),
    "not-reviewer",
  );
  assert.equal(
    whyNot("set-billable-time", [line()], ctx({ review: { state: "Pending", reviewerId: "p2" }, reviewAny: true })),
    null,
  );
  assert.equal(
    whyNot("set-billable-time", [line()], ctx({ review: { state: "Concluded", reviewerId: "p1" } })),
    "section-concluded",
  );
  assert.equal(whyNot("set-billable-time", [line()], ctx({ prebillState: "Reviewed" })), "not-in-review");
  assert.equal(whyNot("set-day", [line()], ctx({ can: (p) => p !== "time-entries.edit-day" })), "no-permission");
  // Its reviewer on record without "Revisar pré-faturas dos meus casos" edits nothing (owner decision 2026-12-04).
  assert.equal(
    whyNot("set-billable-time", [line()], ctx({ can: (p) => p !== "prebills.review-own" })),
    "no-review-permission",
  );
});

test("a reviewed line is read-only until its review is undone; a zeroing activity refuses time edits", () => {
  const reviewed = line({ reviewState: "Approved/Reviewed" });
  assert.equal(whyNot("edit-narrative", [reviewed], ctx()), "reviewed");
  assert.equal(whyNot("undo-review", [reviewed], ctx()), null);
  assert.equal(whyNot("mark-reviewed", [reviewed], ctx()), "reviewed");
  assert.equal(whyNot("undo-review", [line()], ctx()), "not-reviewed");
  assert.equal(whyNot("set-billable-time", [line({ activityZeroesTime: true })], ctx()), "zeroes-time");
  assert.equal(whyNot("restore-original", [line()], ctx()), "not-edited");
  assert.equal(whyNot("restore-original", [line({ edited: true })], ctx()), null);
  assert.equal(whyNot("set-billable", [line({ kind: "Instalment" })], ctx()), "not-time");
  // A fee instalment is never edited here: that is the reason, even for a reviewer's Profile without the per-action Permission.
  assert.equal(
    whyNot("set-billable-time", [line({ kind: "Instalment" })], ctx({ can: (p) => p === "prebills.review-own" })),
    "not-time",
  );
  assert.equal(whyNot("set-billable", [], ctx()), "none-selected");
});

test("typed times: 0 bills nothing, the rest as the Timesheet reads it", () => {
  assert.equal(parseMinutes("0"), 0);
  assert.equal(parseMinutes("0:00"), 0);
  assert.equal(parseMinutes("1:30"), 90);
  assert.equal(parseMinutes("1,5"), 90);
  assert.equal(parseMinutes("abc"), null);
});

test("the body carries the section's version and each entry's; the answer replaces lines in place", () => {
  const body = reviewBody("set-billable-time", [line()], "m1", 7, { minutes: 30 });
  assert.deepEqual(body, {
    action: "set-billable-time",
    lineIds: ["l1"],
    sectionVersions: { m1: 7 },
    entryVersions: { l1: 3 },
    minutes: 30,
  });
  const pages = new Map([[0, [line(), line({ id: "l2" })]]]);
  const after = replaceLines(pages, [line({ minutes: 30 })]);
  assert.equal(after.get(0)![0]!.minutes, 30);
  assert.equal(after.get(0)![1]!.id, "l2");
});

test("a line put back to its originals replaces the edited one: no longer edited, nothing to restore", () => {
  const pages = new Map([[0, [line({ edited: true, minutes: 30, originalMinutes: null, originalValue: 400 })]]]);
  const after = replaceLines(pages, [line({ edited: false, minutes: 60 })]);
  const restored = after.get(0)![0]!;
  assert.equal(restored.edited, false);
  assert.equal(whyNot("restore-original", [restored], ctx()), "not-edited");
});

test("refusals are grouped by code, the most frequent first", () => {
  const grouped = refusals([
    { lineId: "a", ok: false, code: "not-in-period", message: "x" },
    { lineId: "b", ok: true, code: null, message: null },
    { lineId: "c", ok: false, code: "matter-closed", message: "y" },
    { lineId: "d", ok: false, code: "not-in-period", message: "x" },
  ]);
  assert.deepEqual(
    grouped.map((g) => [g.code, g.count]),
    [
      ["not-in-period", 2],
      ["matter-closed", 1],
    ],
  );
});

test("back to original needs any one field's Permission; the kept fields are gathered", () => {
  const edited = line({ edited: true });
  const only = (permission: string) => (p: string) => p === permission || p === "prebills.review-own";
  assert.equal(whyNot("restore-original", [edited], ctx({ can: only("time-entries.edit-day") })), null);
  assert.equal(whyNot("restore-original", [edited], ctx({ can: only("none") })), "no-permission");
  assert.deepEqual(
    keptFields([
      { lineId: "a", ok: true, code: null, message: null, kept: ["workedOn"] },
      { lineId: "b", ok: true, code: null, message: null, kept: ["workedOn", "activityTypeId"] },
      { lineId: "c", ok: true, code: null, message: null },
    ]),
    { fields: ["workedOn", "activityTypeId"], lines: 2 },
  );
});

test("a cell's text is read as the field's value, or says why not", () => {
  const l = line({ day: "2025-03-04", minutes: 60, productiveMinutes: null, narrative: "Pesquisa fictícia" });
  assert.deepEqual(readTyped("billable", "1,5", l, "dmy"), { value: { minutes: 90 } });
  assert.deepEqual(readTyped("billable", "0", l, "dmy"), { value: { minutes: 0 } });
  assert.deepEqual(readTyped("billable", "abc", l, "dmy"), { error: "invalidTime" });
  assert.deepEqual(readTyped("productive", "", l, "dmy"), { value: { minutes: null } });
  assert.deepEqual(readTyped("day", "15", l, "dmy"), { value: { day: "2025-03-15" } });
  assert.deepEqual(readTyped("day", "32", l, "dmy"), { error: "invalidDay" });
  assert.deepEqual(readTyped("narrative", "  ", l, "dmy"), { error: "blank" });
  assert.deepEqual(readTyped("narrative", " Nova ", l, "dmy"), { value: { narrative: "Nova" } });
});

test("a field's value is what Ctrl+D copies, and a line holding it has nothing to save", () => {
  const l = line({ day: "2025-03-04", minutes: 60, billedAsId: "p9", activityTypeId: "t1", narrative: "x" });
  assert.equal(isCellField("billable"), true);
  assert.equal(isCellField("value"), false);
  assert.deepEqual(valueOfField("billable", l), { minutes: 60 });
  assert.deepEqual(valueOfField("billedAs", l), { professionalId: "p9" });
  assert.equal(holds("activity", l, { activityTypeId: "t1" }), true);
  assert.equal(holds("billable", l, { minutes: 90 }), false);
  assert.equal(holds("day", l, valueOfField("day", l)), true);
});

test("a stale section is sent again by itself only for one committed cell, once; any other act asks", () => {
  assert.equal(mayResendStale(true, 1, 0), true);
  assert.equal(mayResendStale(true, 1, 1), false);
  assert.equal(mayResendStale(false, 1, 0), false);
  assert.equal(mayResendStale(false, 200, 0), false);
  assert.equal(mayResendStale(true, 2, 0), false);
});

test("the lines that changed since an act was prepared are counted by entry version", () => {
  const sent = [
    line({ id: "a", entryVersion: 3 }),
    line({ id: "b", entryVersion: 5 }),
    line({ id: "c", entryVersion: 1 }),
  ];
  const fresh = new Map([
    ["a", line({ id: "a", entryVersion: 3 })],
    ["b", line({ id: "b", entryVersion: 6 })],
  ]);
  assert.equal(changedSince(sent, fresh), 2);
  assert.equal(changedSince(sent.slice(0, 1), fresh), 0);
});

test("Desfazer puts back the field, and the billable time a zeroing Activity Type took; nothing for an empty narrative", () => {
  const before = line({ activityTypeId: "t1", minutes: 60, narrative: "x" });
  const zeroed = line({ activityTypeId: "t0", minutes: 0, narrative: "x" });
  assert.deepEqual(undoSteps("activity", before, zeroed), [
    { field: "activity", value: { activityTypeId: "t1" } },
    { field: "billable", value: { minutes: 60 } },
  ]);
  assert.deepEqual(undoSteps("activity", before, line({ activityTypeId: "t2", minutes: 60 })), [
    { field: "activity", value: { activityTypeId: "t1" } },
  ]);
  assert.deepEqual(undoSteps("billable", before, line({ minutes: 30 })), [
    { field: "billable", value: { minutes: 60 } },
  ]);
  assert.deepEqual(undoSteps("narrative", line({ narrative: null }), line({ narrative: "y" })), []);
});

test("Desfazer's steps stop at the first refused one: the time isn't put back when the type wasn't", async () => {
  const ran: string[] = [];
  const run = (answer: boolean) => async (step: string) => {
    ran.push(step);
    return { ok: answer && step !== "activity-refused" };
  };
  assert.equal(await untilRefused(["activity", "billable"], run(true)), 2);
  assert.deepEqual(ran, ["activity", "billable"]);
  ran.length = 0;
  assert.equal(await untilRefused(["activity-refused", "billable"], run(true)), 0);
  assert.deepEqual(ran, ["activity-refused"]);
});
