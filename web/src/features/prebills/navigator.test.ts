import assert from "node:assert/strict";
import { test } from "node:test";

import {
  navList,
  navProgress,
  nextOwn,
  patchNav,
  stepInList,
  type NavRow,
  type SectionNav,
  type SectionReview,
} from "./api.ts";

/** Synthetic sections: A (mine, open), B (someone else's), C (mine, open, bigger), D (concluded, done by me). */
function row(code: string, position: number, extra: Partial<NavRow> = {}): NavRow {
  return {
    matterId: code,
    code: `0412/000${position}`,
    title: `Caso ${code} Ação Fictícia`,
    clientCode: "C001",
    position,
    state: "Pending",
    reviewerId: "other",
    lines: position * 10,
    minutes: 60,
    net: position * 100,
    mine: null,
    ...extra,
  };
}

const items = [
  row("A", 1, { reviewerId: "me", mine: "current" }),
  row("B", 2),
  row("C", 3, { reviewerId: "me", mine: "current", lines: 500 }),
  row("D", 4, { state: "Concluded", reviewerId: "me", mine: "done" }),
];
const nav: SectionNav = { items, reviewers: [], me: "me" };

test("the navigator's segments, search (accents ignored) and sorts", () => {
  assert.deepEqual(
    navList(items, "mine", "", "code").map((r) => r.matterId),
    ["A", "C"],
  );
  assert.deepEqual(
    navList(items, "open", "", "code").map((r) => r.matterId),
    ["A", "B", "C"],
  );
  assert.deepEqual(
    navList(items, "done", "", "code").map((r) => r.matterId),
    ["D"],
  );
  assert.deepEqual(
    navList(items, "all", "CASO B acao", "code").map((r) => r.matterId),
    ["B"],
  );
  assert.deepEqual(
    navList(items, "all", "", "net").map((r) => r.matterId),
    ["D", "C", "B", "A"],
  );
  assert.deepEqual(
    navList(items, "all", "", "lines").map((r) => r.matterId),
    ["C", "D", "B", "A"],
  );
});

test("my progress counts the sections I have a part in", () => {
  assert.deepEqual(navProgress(items), { done: 1, total: 3, open: 2 });
});

test("after concluding, the next own section in the list's order opens; none left gives null", () => {
  const list = navList(items, "all", "", "code");
  assert.equal(nextOwn(list, items, "A")?.matterId, "C");
  assert.equal(nextOwn(list, items, "C")?.matterId, "A"); // wraps round
  const concluded: SectionReview = {
    state: "Concluded",
    reviewerId: "me",
    reviewerInitials: null,
    reviewerName: null,
    restriction: null,
    returnInstruction: null,
    contentVersion: 2,
    step: 0,
    steps: 1,
    hasPrevious: false,
    hasNext: false,
  };
  let patched = patchNav(nav, "A", concluded, "conclude");
  assert.equal(patched.items[0]!.mine, "done");
  patched = patchNav(patched, "C", concluded, "conclude");
  assert.equal(nextOwn(navList(patched.items, "all", "", "code"), patched.items, "C"), null);
  // Sent back to an earlier step: it comes back to me later.
  const back = patchNav(nav, "A", { ...concluded, state: "InReview", reviewerId: "other" }, "previous-reviewer");
  assert.equal(back.items[0]!.mine, "later");
});

test("Alt+↓ and Alt+↑ step through the list and stop at its ends", () => {
  const list = navList(items, "open", "", "code");
  assert.equal(stepInList(list, "A", 1)?.matterId, "B");
  assert.equal(stepInList(list, "A", -1), null);
  assert.equal(stepInList(list, null, 1)?.matterId, "A");
  assert.equal(stepInList(list, "D", 1)?.matterId, "A"); // not in the list: its first
});
