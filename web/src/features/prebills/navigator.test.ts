import assert from "node:assert/strict";
import { test } from "node:test";

import {
  navCounts,
  navList,
  navProgress,
  patchNavTotals,
  nextOwn,
  patchNav,
  stepInList,
  type NavRow,
  type SectionNav,
  type SectionReview,
} from "./api.ts";
import { navArrange, navFields, navNames, navServerSort } from "./nav-query.ts";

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
    editedLines: 0,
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
/** The largest first by one column (a header clicked twice), ties in section order. */
const by = (field: string) => navArrange([{ field, descending: true }], [], navFields(navNames([], [])));

test("the navigator's segments, search (accents ignored) and sorts", () => {
  assert.deepEqual(
    navList(items, "mine", "").map((r) => r.matterId),
    ["A", "C"],
  );
  assert.deepEqual(
    navList(items, "open", "").map((r) => r.matterId),
    ["A", "B", "C"],
  );
  assert.deepEqual(
    navList(items, "done", "").map((r) => r.matterId),
    ["D"],
  );
  assert.deepEqual(
    navList(items, "all", "CASO B acao").map((r) => r.matterId),
    ["B"],
  );
  assert.deepEqual(
    navList(items, "all", "", by("net")).map((r) => r.matterId),
    ["D", "C", "B", "A"],
  );
  assert.deepEqual(
    navList(items, "all", "", by("lines")).map((r) => r.matterId),
    ["C", "D", "B", "A"],
  );
});

test("my progress counts the sections I have a part in", () => {
  assert.deepEqual(navProgress(items), { done: 1, total: 3, open: 2 });
});

test("after concluding, the next own section in the list's order opens; none left gives null", () => {
  const list = navList(items, "all", "");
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
  assert.equal(nextOwn(navList(patched.items, "all", ""), patched.items, "C"), null);
  // Sent back to an earlier step: it comes back to me later.
  const back = patchNav(nav, "A", { ...concluded, state: "InReview", reviewerId: "other" }, "previous-reviewer");
  assert.equal(back.items[0]!.mine, "later");
});

test("Alt+↓ and Alt+↑ step through the list and stop at its ends", () => {
  const list = navList(items, "open", "");
  assert.equal(stepInList(list, "A", 1)?.matterId, "B");
  assert.equal(stepInList(list, "A", -1), null);
  assert.equal(stepInList(list, null, 1)?.matterId, "A");
  assert.equal(stepInList(list, "D", 1)?.matterId, "A"); // not in the list: its first
});

test("the segment counts and my progress over a complete list", () => {
  assert.deepEqual(navCounts(items), { all: 4, mine: 2, open: 3, done: 1, myDone: 1, myTotal: 3 });
});

test("a line edit's answer patches only the touched section's state and totals; no amount where none was shown", () => {
  const patched = patchNavTotals(nav, [{ matterId: "B", state: "InReview", lines: 19, minutes: 75, feesNet: 1234.5 }]);
  assert.deepEqual(
    {
      state: patched.items[1]!.state,
      lines: patched.items[1]!.lines,
      minutes: patched.items[1]!.minutes,
      net: patched.items[1]!.net,
    },
    { state: "InReview", lines: 19, minutes: 75, net: 1234.5 },
  );
  assert.equal(patched.items[0], nav.items[0]); // untouched rows are the same objects
  const hidden: SectionNav = { ...nav, items: nav.items.map((r) => ({ ...r, net: null })) };
  assert.equal(
    patchNavTotals(hidden, [{ matterId: "B", state: "InReview", lines: 1, minutes: 1, feesNet: 5 }]).items[1]!.net,
    null,
  );
});

test("the edited sort puts the most edited sections first, ties in code order; an edit's answer patches the count", () => {
  const edited = [row("A", 1, { editedLines: 2 }), row("B", 2, { editedLines: 7 }), row("C", 3, { editedLines: 2 })];
  assert.deepEqual(
    navList(edited, "all", "", by("editedLines")).map((r) => r.matterId),
    ["B", "A", "C"],
  );
  const nav: SectionNav = { items: edited, reviewers: [], me: "me", next: null, counts: null };
  const patched = patchNavTotals(nav, [
    { matterId: "A", state: "InReview", lines: 10, minutes: 60, feesNet: 100, editedLines: 0 },
  ]);
  assert.equal(patched.items[0]!.editedLines, 0);
  const untouched = patchNavTotals(nav, [{ matterId: "B", state: "InReview", lines: 20, minutes: 60, feesNet: 200 }]);
  assert.equal(untouched.items[1]!.editedLines, 7);
});

test("the navigator's columns filter and sort over the whole list: Client, partner by name, state in its lifecycle", () => {
  const list = [
    row("A", 1, { state: "Concluded", clientId: "c1", responsiblePartnerId: "p2", editedLines: 0 }),
    row("B", 2, { state: "Pending", clientId: "c2", responsiblePartnerId: "p1", editedLines: 3 }),
    row("C", 3, { state: "InReview", clientId: "c1", editedLines: 1 }),
  ];
  const fields = navFields(
    navNames(
      [
        { id: "p1", initials: "ZZ", name: "Zélia" },
        { id: "p2", initials: "AA", name: "Ana" },
      ],
      [],
    ),
  );
  const ids = (rows: NavRow[]) => rows.map((r) => r.matterId);
  const arrange = (
    sort: { field: string; descending: boolean }[],
    f: { field: string; op: "in" | "eq" | "empty"; value: string }[],
  ) => navArrange(sort, f, fields);
  assert.deepEqual(ids(navList(list, "all", "", arrange([], [{ field: "client", op: "in", value: "c1" }]))), [
    "A",
    "C",
  ]);
  assert.deepEqual(ids(navList(list, "all", "", arrange([], [{ field: "edited", op: "eq", value: "true" }]))), [
    "B",
    "C",
  ]);
  assert.deepEqual(ids(navList(list, "all", "", arrange([], [{ field: "partner", op: "empty", value: "" }]))), ["C"]);
  assert.deepEqual(ids(navList(list, "all", "", arrange([{ field: "partner", descending: false }], []))), [
    "A",
    "B",
    "C",
  ]);
  assert.deepEqual(ids(navList(list, "all", "", arrange([{ field: "state", descending: false }], []))), [
    "B",
    "C",
    "A",
  ]);
});

test("a large Pre-bill sorts by name on the server only when its sections carry the names (step 8b2c)", () => {
  for (const field of ["position", "state", "lines", "editedLines", "net"]) {
    assert.equal(navServerSort(field, false), true);
  }
  for (const field of ["client", "reviewer", "partner"]) {
    assert.equal(navServerSort(field, false), false);
    assert.equal(navServerSort(field, true), true);
  }
  assert.equal(navServerSort("unknown", true), false);
});
