import assert from "node:assert/strict";
import { test } from "node:test";

import { CHANGED, type PrebillLine } from "./api.ts";
import { changeIn, lineChanges, originalText, restoreFieldWhyNot, type OriginalFormats } from "./line-changes.ts";
import type { EditContext } from "./line-edits.ts";

const line = (over: Partial<PrebillLine> = {}): PrebillLine =>
  ({
    id: "l1",
    kind: "Time",
    reviewState: "Approved/Pending",
    edited: true,
    changedFields: CHANGED.billableMinutes | CHANGED.day | CHANGED.value,
    workedMinutes: 120,
    originalMinutes: null,
    originalProductiveMinutes: 90,
    originalValue: 800,
    originalBillable: true,
    originalBilledAs: "CF · Carlos Fictício",
    originalDay: "2026-10-05",
    originalActivityTypeId: "t1",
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

const formats: OriginalFormats = {
  hours: (m) => `${m / 60} h`,
  date: (iso) => iso.split("-").reverse().join("/"),
  money: (v) => `R$ ${v}`,
  billable: (b) => (b ? "cobrável" : "não cobrável"),
  activityType: (id) => (id === "t1" ? "Pesquisa" : null),
  narrative: "o texto original",
  unknown: "o valor original",
};

test("the changes of an edited line, in the grid's column order; none when it isn't edited", () => {
  assert.deepEqual(
    lineChanges(line()).map((c) => c.field),
    ["day", "billableMinutes", "value"],
  );
  assert.deepEqual(lineChanges(line({ edited: false })), []);
  assert.equal(changeIn(line(), "billable")?.field, "billableMinutes");
  assert.equal(changeIn(line(), "narrative"), undefined);
});

test("originals read as they bill: a time that followed the Worked Time reads as it", () => {
  const l = line();
  assert.equal(originalText(l, "billableMinutes", formats), "2 h");
  assert.equal(originalText(l, "productiveMinutes", formats), "1.5 h");
  assert.equal(originalText(l, "day", formats), "05/10/2026");
  assert.equal(originalText(l, "value", formats), "R$ 800");
  assert.equal(originalText(l, "activityType", formats), "Pesquisa");
  assert.equal(originalText(line({ originalActivityTypeId: "t9" }), "activityType", formats), "o valor original");
  assert.equal(originalText(l, "narrative", formats), "o texto original");
  assert.equal(originalText(l, "billable", formats), "cobrável");
});

test("one field goes back by its own Permission; the value follows the fields; a reviewed line first needs its review undone", () => {
  const [day, minutes, value] = lineChanges(line());
  assert.equal(restoreFieldWhyNot(line(), day!, ctx()), null);
  assert.equal(restoreFieldWhyNot(line(), value!, ctx()), "follows-fields");
  assert.equal(
    restoreFieldWhyNot(line(), minutes!, ctx({ can: (p) => p !== "time-entries.edit-billable-time" })),
    "no-permission",
  );
  assert.equal(restoreFieldWhyNot(line({ reviewState: "Approved/Reviewed" }), day!, ctx()), "reviewed");
  assert.equal(restoreFieldWhyNot(line(), day!, ctx({ me: "p2" })), "not-reviewer");
});
