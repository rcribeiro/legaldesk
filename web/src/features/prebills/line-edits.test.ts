import assert from "node:assert/strict";
import { test } from "node:test";

import type { PrebillLine } from "./api.ts";
import {
  keptFields,
  parseMinutes,
  refusals,
  replaceLines,
  reviewBody,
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
  assert.equal(whyNot("restore-original", [edited], ctx({ can: (p) => p === "time-entries.edit-day" })), null);
  assert.equal(whyNot("restore-original", [edited], ctx({ can: () => false })), "no-permission");
  assert.deepEqual(
    keptFields([
      { lineId: "a", ok: true, code: null, message: null, kept: ["workedOn"] },
      { lineId: "b", ok: true, code: null, message: null, kept: ["workedOn", "activityTypeId"] },
      { lineId: "c", ok: true, code: null, message: null },
    ]),
    { fields: ["workedOn", "activityTypeId"], lines: 2 },
  );
});
