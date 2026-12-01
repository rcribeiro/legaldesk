import assert from "node:assert/strict";
import { test } from "node:test";

import {
  batchProgress,
  batchSummary,
  canRerun,
  cursorStack,
  instalmentOf,
  isBatchActive,
  monthText,
  payorAmountsOf,
  previousMonth,
  professionalIds,
  reviewStates,
  type PrebillLine,
  type PrebillPayorAmount,
} from "./api.ts";

test("a batch is polled only while it is preparing or running", () => {
  assert.equal(isBatchActive("Expanding"), true);
  assert.equal(isBatchActive("Running"), true);
  assert.equal(isBatchActive("Finished"), false);
  assert.equal(isBatchActive("Canceled"), false);
});

test("a finished batch says whether it ended with failures, with Billing Issues, or clean", () => {
  assert.equal(batchSummary({ state: "Running", outcomes: { Failed: 1 } }), "running");
  assert.equal(batchSummary({ state: "Finished", outcomes: { Generated: 4, BillingIssues: 2 } }), "done-with-issues");
  assert.equal(batchSummary({ state: "Finished", outcomes: { BillingIssues: 2, Failed: 1 } }), "done-with-failures");
  assert.equal(batchSummary({ state: "Finished", outcomes: { Generated: 3 } }), "done");
  assert.equal(batchSummary({ state: "Canceled", outcomes: { Failed: 1 } }), "canceled");
});

test("progress is by weight, whole percent, and a weightless batch is done when it ended", () => {
  assert.equal(batchProgress({ state: "Running", weight: 3, weightDone: 1 }), 33);
  assert.equal(batchProgress({ state: "Running", weight: 0, weightDone: 0 }), 0);
  assert.equal(batchProgress({ state: "Finished", weight: 0, weightDone: 0 }), 100);
  assert.equal(batchProgress({ state: "Finished", weight: 10, weightDone: 12 }), 100);
});

test("re-run is offered only after the batch ends and only with failed or Billing Issue units", () => {
  assert.equal(canRerun({ state: "Running", outcomes: { Failed: 1 } }), false);
  assert.equal(canRerun({ state: "Finished", outcomes: { Generated: 5 } }), false);
  assert.equal(canRerun({ state: "Finished", outcomes: { BillingIssues: 1 } }), true);
  assert.equal(canRerun({ state: "Canceled", outcomes: { Failed: 2 } }), true);
});

test("keyset pages keep a stack of cursors, so only one page is held and the User can go back", () => {
  let stack = cursorStack.next([], "c1");
  assert.equal(cursorStack.current(stack), "c1");
  stack = cursorStack.next(stack, "c2");
  assert.deepEqual(stack, ["c1", "c2"]);
  assert.deepEqual(cursorStack.next(stack, null), ["c1", "c2"]);
  stack = cursorStack.previous(stack);
  assert.equal(cursorStack.current(stack), "c1");
  stack = cursorStack.previous(stack);
  assert.equal(cursorStack.current(stack), undefined);
  assert.equal(cursorStack.hasPrevious(stack), false);
});

test("a time line's review state splits into approval and Billing Review", () => {
  assert.deepEqual(reviewStates("Approved/Reviewed"), { approval: "Approved", billingReview: "Reviewed" });
  assert.deepEqual(reviewStates("Pending/"), { approval: "Pending", billingReview: null });
  assert.deepEqual(reviewStates(null), { approval: null, billingReview: null });
});

test("an instalment line reads its number, reference and description, and ignores what it cannot read", () => {
  assert.deepEqual(
    instalmentOf('{"number":3,"reference":"2026-11-01/2026-11-30","baseValue":5000,"Description":"Parcela 3"}'),
    { number: 3, reference: "2026-11-01/2026-11-30", description: "Parcela 3" },
  );
  assert.equal(instalmentOf("not json"), null);
  assert.equal(instalmentOf(null), null);
});

test("a section's Payor amounts come in the Payors' order, never summed", () => {
  const amounts: PrebillPayorAmount[] = [
    { payorId: "b", payorPosition: 2, matterId: "m1", itemKind: "Fees", gross: 50.01, discounts: 0, net: 50.01 },
    { payorId: "a", payorPosition: 1, matterId: "m1", itemKind: "Fees", gross: 50, discounts: 0, net: 50 },
    { payorId: "a", payorPosition: 1, matterId: "m2", itemKind: "Fees", gross: 10, discounts: 0, net: 10 },
  ];
  assert.deepEqual(
    payorAmountsOf(amounts, "m1").map((a) => a.payorId),
    ["a", "b"],
  );
});

test("one name lookup per page: the distinct billed-as Professionals", () => {
  const line = (billedAsId: string | null) => ({ billedAsId }) as PrebillLine;
  assert.deepEqual(professionalIds([line("p2"), line("p1"), line("p2"), line(null)]), ["p1", "p2"]);
});

test("a new batch defaults to last month", () => {
  assert.deepEqual(previousMonth("2026-12-01"), { from: "2026-11-01", to: "2026-11-30" });
  assert.deepEqual(previousMonth("2027-01-15"), { from: "2026-12-01", to: "2026-12-31" });
  assert.deepEqual(previousMonth("2028-03-10"), { from: "2028-02-01", to: "2028-02-29" });
});

test("a per-month discount line names its month as MM/yyyy", () => {
  assert.equal(monthText("2026-09-01"), "09/2026");
});
