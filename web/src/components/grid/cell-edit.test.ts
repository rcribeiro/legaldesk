import assert from "node:assert/strict";
import { test } from "node:test";

import { commitKey, foldText, matchChoices, nextCell, parseCellDay, stepMinutes, typesToEdit } from "./cell-edit.ts";

test("only digits start an editor, and only on times and days", () => {
  assert.equal(typesToEdit("1", "time"), true);
  assert.equal(typesToEdit("0", "day"), true);
  assert.equal(typesToEdit("1", "text"), false);
  assert.equal(typesToEdit("1", "choice"), false);
  assert.equal(typesToEdit("r", "time"), false);
  assert.equal(typesToEdit("1", "time", true), false);
});

test("Tab and Enter save and say where to go", () => {
  assert.equal(commitKey("Tab", false), "next");
  assert.equal(commitKey("Tab", true), "prev");
  assert.equal(commitKey("Enter", false), "down");
  assert.equal(commitKey("Enter", true), "up");
  assert.equal(commitKey("a", false), null);
});

test("Tab walks the editable cells, then the next row; Enter goes down the same column", () => {
  const options = { rows: 3, editable: [7, 2, 4] };
  assert.deepEqual(nextCell({ row: 0, col: 2 }, "next", options), { row: 0, col: 4 });
  assert.deepEqual(nextCell({ row: 0, col: 0 }, "next", options), { row: 0, col: 2 });
  assert.deepEqual(nextCell({ row: 0, col: 7 }, "next", options), { row: 1, col: 2 });
  assert.deepEqual(nextCell({ row: 1, col: 2 }, "prev", options), { row: 0, col: 7 });
  assert.deepEqual(nextCell({ row: 2, col: 7 }, "next", options), { row: 2, col: 7 });
  assert.deepEqual(nextCell({ row: 0, col: 4 }, "down", options), { row: 1, col: 4 });
  assert.deepEqual(nextCell({ row: 0, col: 4 }, "up", options), { row: 0, col: 4 });
  assert.deepEqual(nextCell({ row: 1, col: 4 }, "stay", options), { row: 1, col: 4 });
});

test("a group's header row is stepped over", () => {
  const options = { rows: 4, editable: [1], focusable: (row: number) => row !== 2 };
  assert.deepEqual(nextCell({ row: 1, col: 1 }, "down", options), { row: 3, col: 1 });
  assert.deepEqual(nextCell({ row: 1, col: 1 }, "next", options), { row: 3, col: 1 });
  assert.deepEqual(nextCell({ row: 3, col: 1 }, "up", options), { row: 1, col: 1 });
});

test("↑/↓ step by the Billing Increment, on its grid, between 0 and 24 hours", () => {
  assert.equal(stepMinutes(60, 6, 1), 66);
  assert.equal(stepMinutes(60, 6, -1), 54);
  assert.equal(stepMinutes(65, 10, 1), 70);
  assert.equal(stepMinutes(65, 10, -1), 60);
  assert.equal(stepMinutes(0, 10, -1), 0);
  assert.equal(stepMinutes(1440, 10, 1), 1440);
  assert.equal(stepMinutes(30, 0, 1), 31);
});

test("a day typed short takes the line's month and year", () => {
  assert.equal(parseCellDay("15", "2025-03-04", "dmy"), "2025-03-15");
  assert.equal(parseCellDay("31", "2025-02-04", "dmy"), null);
  assert.equal(parseCellDay("15/11", "2025-03-04", "dmy"), "2025-11-15");
  assert.equal(parseCellDay("11/15", "2025-03-04", "mdy"), "2025-11-15");
  assert.equal(parseCellDay("15/13", "2025-03-04", "dmy"), null);
  assert.equal(parseCellDay("01/04/2025", "2025-03-04", "dmy"), "2025-04-01");
  assert.equal(parseCellDay("ontem", "2025-03-04", "dmy"), null);
});

test("choices match without accents or case, by code prefix first, and stop at the limit", () => {
  const choices = [
    { id: "1", label: "Reunião com cliente" },
    { id: "2", label: "Pesquisa", code: "RE" },
    { id: "3", label: "Audiência" },
  ];
  assert.equal(foldText("Reunião"), "reuniao");
  assert.deepEqual(
    matchChoices(choices, "re").map((c) => c.id),
    ["2", "1"],
  );
  assert.deepEqual(
    matchChoices(choices, "AUDIEN").map((c) => c.id),
    ["3"],
  );
  assert.deepEqual(
    matchChoices(choices, "cliente reuniao").map((c) => c.id),
    ["1"],
  );
  assert.equal(matchChoices(choices, "", 2).length, 2);
});
