import assert from "node:assert/strict";
import { test } from "node:test";

import type { Permission } from "@/auth/access";

import type { PrebillLine } from "./api.ts";
import {
  currentTotalBody,
  directionWhyNot,
  editTotalBody,
  editTotalCode,
  editTotalWhyNot,
  firstOf,
  introOf,
  protectedByReason,
  refusedLines,
  residueOf,
  validTarget,
} from "./edit-total.ts";
import type { EditContext } from "./line-edits.ts";

const ALL: Permission[] = [
  "billing.view-amounts",
  "time-entries.edit-billable-time",
  "prebills.lower-total",
  "prebills.raise-total",
];
const granted =
  (...permissions: Permission[]) =>
  (p: Permission) =>
    permissions.includes(p);

const section = (over: Partial<EditContext> = {}): EditContext => ({
  prebillState: "InReview",
  review: { state: "InReview", reviewerId: "carla" },
  me: "carla",
  reviewAny: false,
  can: granted(...ALL),
  ...over,
});

const line = (over: Partial<PrebillLine> = {}): PrebillLine =>
  ({ id: "l1", kind: "Time", reviewState: "Approved/Pending", activityZeroesTime: false, ...over }) as PrebillLine;

test("Edit Total needs the Pre-bill in review, amounts, Billable Time and a direction Permission", () => {
  const base = { scope: "prebill" as const, prebillState: "InReview" as const };
  assert.equal(editTotalWhyNot({ ...base, can: granted(...ALL) }), null);
  assert.equal(editTotalWhyNot({ ...base, prebillState: "Reviewed", can: granted(...ALL) }), "not-in-review");
  assert.equal(
    editTotalWhyNot({ ...base, can: granted("time-entries.edit-billable-time", "prebills.lower-total") }),
    "no-amounts",
  );
  assert.equal(
    editTotalWhyNot({ ...base, can: granted("billing.view-amounts", "prebills.lower-total") }),
    "no-billable-time",
  );
  assert.equal(
    editTotalWhyNot({ ...base, can: granted("billing.view-amounts", "time-entries.edit-billable-time") }),
    "no-total",
  );
  // Lowering only (the Faturista) is enough to open it; the direction is checked on the preview.
  assert.equal(
    editTotalWhyNot({
      ...base,
      can: granted("billing.view-amounts", "time-entries.edit-billable-time", "prebills.lower-total"),
    }),
    null,
  );
});

test("a section, a selection or a line also needs the section open and the User its reviewer", () => {
  const can = granted(...ALL);
  assert.equal(editTotalWhyNot({ scope: "section", prebillState: "InReview", can, section: section() }), null);
  assert.equal(
    editTotalWhyNot({
      scope: "section",
      prebillState: "InReview",
      can,
      section: section({ review: { state: "Concluded", reviewerId: "carla" } }),
    }),
    "section-concluded",
  );
  assert.equal(
    editTotalWhyNot({ scope: "section", prebillState: "InReview", can, section: section({ me: "bruno" }) }),
    "not-reviewer",
  );
  assert.equal(
    editTotalWhyNot({
      scope: "section",
      prebillState: "InReview",
      can,
      section: section({ me: "bruno", reviewAny: true }),
    }),
    null,
  );
});

test("a section, a Professional's row or the Pre-bill above 500 stored lines is disabled up front", () => {
  const can = granted(...ALL);
  const ctx = { prebillState: "InReview" as const, can, section: section() };
  assert.equal(editTotalWhyNot({ ...ctx, scope: "section", count: 500 }), null);
  assert.equal(editTotalWhyNot({ ...ctx, scope: "section", count: 501 }), "too-large");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "professional", count: 501 }), "too-large");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "prebill", count: 200_000 }), "too-large");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "prebill", count: 12 }), null);
});

test("a selection needs 1–500 time lines; a line one, not Reviewed nor of a type that zeroes time", () => {
  const can = granted(...ALL);
  const ctx = { prebillState: "InReview" as const, can, section: section() };
  assert.equal(editTotalWhyNot({ ...ctx, scope: "selection", lines: [] }), "none-selected");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "selection", lines: [line(), line({ id: "l2" })] }), null);
  const many = Array.from({ length: 501 }, (_, i) => line({ id: `l${i}` }));
  assert.equal(editTotalWhyNot({ ...ctx, scope: "selection", lines: many }), "too-many");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "selection", lines: [line({ kind: "Instalment" })] }), "not-time");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "line", lines: [line(), line({ id: "l2" })] }), "one-line");
  assert.equal(
    editTotalWhyNot({ ...ctx, scope: "line", lines: [line({ reviewState: "Approved/Reviewed" })] }),
    "reviewed",
  );
  assert.equal(editTotalWhyNot({ ...ctx, scope: "line", lines: [line({ activityZeroesTime: true })] }), "zeroes-time");
  assert.equal(editTotalWhyNot({ ...ctx, scope: "line", lines: [line()] }), null);
});

test("lowering needs lower-total and raising raise-total (Example 2: a Faturista can't raise)", () => {
  const faturista = granted("billing.view-amounts", "time-entries.edit-billable-time", "prebills.lower-total");
  assert.equal(directionWhyNot("lower", faturista), null);
  assert.equal(directionWhyNot("raise", faturista), "no-raise");
  assert.equal(directionWhyNot("lower", granted("prebills.raise-total")), "no-lower");
});

test("the body names the scope; applying sends back the preview's section versions and a justification", () => {
  assert.deepEqual(editTotalBody({ scope: "section", matterId: "m3", code: "0412/0002" }, 2000, { preview: true }), {
    scope: "section",
    target: 2000,
    preview: true,
    matterId: "m3",
  });
  assert.deepEqual(
    editTotalBody({ scope: "selection", matterId: "m3", lineIds: ["a", "b"] }, 500, {
      preview: false,
      sectionVersions: { m3: 7 },
      justification: "  acordo com o cliente ",
    }),
    {
      scope: "selection",
      target: 500,
      preview: false,
      lineIds: ["a", "b"],
      sectionVersions: { m3: 7 },
      justification: "acordo com o cliente",
    },
  );
  assert.deepEqual(
    editTotalBody({ scope: "professional", professionalId: "p", name: "Ana", categoryId: null, rate: 600 }, 100, {
      preview: true,
      sectionVersions: { m: 1 },
    }),
    { scope: "professional", target: 100, preview: true, professionalId: "p", categoryId: null, rate: 600 },
  );
  assert.deepEqual(editTotalBody({ scope: "prebill" }, 0, { preview: true }), {
    scope: "prebill",
    target: 0,
    preview: true,
  });
});

test("a target is a number ≥ 0 with at most 2 decimals", () => {
  assert.equal(validTarget(2050), 2050);
  assert.equal(validTarget(2.05), 2.05);
  assert.equal(validTarget(0), 0);
  assert.equal(validTarget(null), null);
  assert.equal(validTarget(-1), null);
  assert.equal(validTarget(1.005), null);
  assert.equal(validTarget(Number.NaN), null);
});

test("the residue (Example 2: reached 2.040,00, target 2.050,00 → −10,00; Example 1: exact)", () => {
  assert.deepEqual(residueOf({ residue: -10 }), { exact: false, sign: "−", amount: 10 });
  assert.deepEqual(residueOf({ residue: 4.5 }), { exact: false, sign: "+", amount: 4.5 });
  assert.deepEqual(residueOf({ residue: 0 }), { exact: true });
  assert.deepEqual(residueOf({ residue: 0.0000001 }), { exact: true });
});

test("lists show their first rows and count the rest; protected lines count by reason", () => {
  assert.deepEqual(firstOf([1, 2, 3], 2), { shown: [1, 2], more: 1 });
  assert.deepEqual(firstOf([1], 20), { shown: [1], more: 0 });
  const p = (reason: string) => ({
    lineId: "x",
    matterId: "m",
    matterCode: "c",
    professionalName: "n",
    day: "2025-03-01",
    minutes: 60,
    value: 400,
    reason,
  });
  assert.deepEqual(protectedByReason([p("reviewed"), p("activity-protected"), p("reviewed")]), [
    { reason: "reviewed", count: 2 },
    { reason: "activity-protected", count: 1 },
  ]);
});

test("refusals: the answer's code or its first problem's; the refused lines of a 409", () => {
  assert.equal(editTotalCode({ code: "stale", problems: [] }), "stale");
  assert.equal(editTotalCode({ problems: [{ code: "nothing-to-adjust" }] }), "nothing-to-adjust");
  assert.equal(editTotalCode({ code: "something-else", problems: [] }), null);
  assert.deepEqual(refusedLines({ lines: [{ lineId: "a", code: "x", message: "y" }] }), [
    { lineId: "a", code: "x", message: "y" },
  ]);
  assert.deepEqual(refusedLines(undefined), []);
});

test("the current total is read from the server for every scope, with Edit Total's body and no target", () => {
  assert.deepEqual(currentTotalBody({ scope: "section", matterId: "m1", code: "0001" }), {
    scope: "section",
    matterId: "m1",
  });
  assert.deepEqual(currentTotalBody({ scope: "prebill" }), { scope: "prebill" });
  assert.deepEqual(currentTotalBody({ scope: "selection", matterId: "m", lineIds: ["a", "b"] }), {
    scope: "selection",
    lineIds: ["a", "b"],
  });
  assert.deepEqual(currentTotalBody({ scope: "line", matterId: "m", lineIds: ["a"] }), {
    scope: "line",
    lineIds: ["a"],
  });
  assert.deepEqual(
    currentTotalBody({ scope: "professional", professionalId: "x", name: "Ana", categoryId: "c", rate: 400 }),
    {
      scope: "professional",
      professionalId: "x",
      categoryId: "c",
      rate: 400,
    },
  );
});

test("each scope opens with its own words", () => {
  assert.deepEqual(introOf({ scope: "selection", matterId: "m", lineIds: ["a", "b", "c"] }), {
    key: "intro.selection",
    values: { n: "3" },
  });
  assert.deepEqual(introOf({ scope: "section", matterId: "m", code: "0001" }), {
    key: "intro.section",
    values: { code: "0001" },
  });
  assert.deepEqual(introOf({ scope: "professional", professionalId: "x", name: "Ana" }), {
    key: "intro.professional",
    values: { name: "Ana" },
  });
  assert.equal(introOf({ scope: "prebill" }).key, "intro.prebill");
  assert.equal(introOf({ scope: "line", matterId: "m", lineIds: ["a"] }).key, "intro.line");
});
