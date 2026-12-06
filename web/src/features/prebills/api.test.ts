import assert from "node:assert/strict";
import { test } from "node:test";

import {
  convertedValue,
  correctionOf,
  previousDay,
  batchProgress,
  batchSummary,
  canRerun,
  cursorStack,
  instalmentOf,
  isOpenPrebill,
  isBatchActive,
  monthText,
  pageQuery,
  pagesToKeep,
  previousMonth,
  reviewStates,
  sectionActions,
  sectionWhyNot,
  withoutReviewerPath,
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

test("the lines grid keeps the five pages nearest the one in view", () => {
  assert.deepEqual(pagesToKeep([0, 1, 2, 3, 4, 5, 6], 6), [2, 3, 4, 5, 6]);
  assert.deepEqual(pagesToKeep([0, 1, 2, 3, 4, 5, 6], 3), [1, 2, 3, 4, 5]);
  assert.deepEqual(pagesToKeep([9, 0], 0), [0, 9]);
});

test("a line page is asked by its cursor when known, else by its place in the section", () => {
  const cursors = new Map([[1, "c/1"]]);
  assert.equal(pageQuery(0, cursors), "");
  assert.equal(pageQuery(1, cursors), "&after=c%2F1");
  assert.equal(pageQuery(7, cursors), "&at=700");
});

test("a new batch defaults to last month", () => {
  assert.deepEqual(previousMonth("2026-12-01"), { from: "2026-11-01", to: "2026-11-30" });
  assert.deepEqual(previousMonth("2027-01-15"), { from: "2026-12-01", to: "2026-12-31" });
  assert.deepEqual(previousMonth("2028-03-10"), { from: "2028-02-01", to: "2028-02-29" });
});

test("a per-month discount line names its month as MM/yyyy", () => {
  assert.equal(monthText("2026-09-01"), "09/2026");
});

test("section acts follow the reviewer, the Permissions and the states (prebill-review §3.2)", () => {
  const review = {
    state: "Pending" as const,
    reviewerId: "p1",
    reviewerInitials: "CA",
    reviewerName: "Carla",
    restriction: null,
    returnInstruction: null,
    contentVersion: 1,
    step: 0,
    steps: 2,
    hasPrevious: false,
    hasNext: true,
  };
  const none = { reviewOwn: false, reviewEdit: false, delegate: false, recall: false };
  const reviewer = { ...none, reviewOwn: true };
  const own = sectionActions(review, true, reviewer, "p1");
  assert.deepEqual(
    [own.conclude, own.reopen, own.return, own.delegate, own["next-reviewer"], own["previous-reviewer"], own.assume],
    [true, false, false, true, true, false, false],
  );
  const other = sectionActions(review, true, none, "p2");
  assert.equal(other.conclude, false);
  assert.equal(sectionActions(review, true, { ...none, reviewEdit: true }, null).conclude, true);
  assert.equal(sectionWhyNot("next-reviewer", { ...review, hasNext: false }, true, reviewer, "p1"), "noNext");
  assert.equal(sectionWhyNot("conclude", review, true, reviewer, "p2"), "notReviewer");
  // The reviewer on record whose Profile lost "Revisar pré-faturas dos meus casos" acts on nothing, and is told why (owner, 2026-12-04).
  const revoked = sectionActions(review, true, none, "p1");
  assert.deepEqual(
    [revoked.conclude, revoked.delegate, revoked["next-reviewer"], revoked["second-review"]],
    [false, false, false, false],
  );
  assert.equal(sectionWhyNot("conclude", review, true, none, "p1"), "noReviewPermission");
  assert.equal(sectionWhyNot("delegate", review, true, none, "p1"), "noReviewPermission");
  const done = sectionActions({ ...review, state: "Concluded" }, true, { ...reviewer, recall: true }, "p1");
  assert.deepEqual([done.conclude, done.reopen, done.return, done.delegate], [false, true, true, false]);
  // A second review is asked for on an open section or one just concluded.
  assert.deepEqual([own["second-review"], done["second-review"]], [true, true]);
  assert.equal(sectionActions(review, true, { ...none, delegate: true }, "p2")["second-review"], true);
  assert.equal(sectionActions(review, false, reviewer, "p1").conclude, false);
  assert.equal(isOpenPrebill("ReviewedWithRestrictions"), true);
  assert.equal(isOpenPrebill("Canceled"), false);
});

test("a converted line's amount and the day a rate is asked for (billing-methods-m3b.md §3.4)", () => {
  assert.equal(convertedValue(4000, 5.1234), 20493.6);
  assert.equal(convertedValue(1020, 5.1234), 5225.87);
  assert.equal(previousDay("2027-03-01"), "2027-02-28");
  assert.equal(previousDay("2027-01-01"), "2026-12-31");
});

test("a corrected line's trace is read from its text (billing-methods-m3b.md §3.3)", () => {
  const trace = correctionOf(
    JSON.stringify({
      number: 2,
      correction: {
        kind: "index",
        index: "IPCA",
        base: 10000,
        factor: 1.01204706,
        corrected: 10120.47,
        months: [{ month: "2026-10-01", rate: 0.5 }],
      },
    }),
  );
  assert.equal(trace?.corrected, 10120.47);
  assert.equal(trace?.months.length, 1);
  assert.equal(correctionOf(JSON.stringify({ number: 1 })), null);
  assert.equal(correctionOf("not json"), null);
});

test("the batch's Sem revisor link opens the filtered Casos list, never the User's own section", () => {
  const params = new URLSearchParams(withoutReviewerPath("p1").split("?")[1]);
  assert.equal(withoutReviewerPath("p1").split("?")[0], "/prebills/p1");
  assert.equal(params.get("view"), "all");
  assert.equal(params.get("show"), "matters");
  assert.equal(params.get("reviewer"), "none");
});
