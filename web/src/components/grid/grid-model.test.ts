import assert from "node:assert/strict";
import { test } from "node:test";

import { GroupLayout, isDensity, moveCell, pagerOf, parseLineNumber, totalsCells } from "./grid-model.ts";

const grid = { rows: 10, cols: 5, pageRows: 4 };

test("arrows move a row or a cell and stop at the edges", () => {
  assert.deepEqual(moveCell({ row: 0, col: 0 }, "ArrowDown", grid), { row: 1, col: 0 });
  assert.deepEqual(moveCell({ row: 0, col: 0 }, "ArrowUp", grid), { row: 0, col: 0 });
  assert.deepEqual(moveCell({ row: 3, col: 4 }, "ArrowRight", grid), { row: 3, col: 4 });
  assert.deepEqual(moveCell({ row: 3, col: 2 }, "ArrowLeft", grid), { row: 3, col: 1 });
  assert.equal(moveCell({ row: 3, col: 2 }, "a", grid), null);
});

test("Home/End go to the row's first and last cell; with Ctrl to the first and last row", () => {
  assert.deepEqual(moveCell({ row: 3, col: 2 }, "Home", grid), { row: 3, col: 0 });
  assert.deepEqual(moveCell({ row: 3, col: 2 }, "End", grid), { row: 3, col: 4 });
  assert.deepEqual(moveCell({ row: 3, col: 2 }, "Home", { ...grid, ctrl: true }), { row: 0, col: 2 });
  assert.deepEqual(moveCell({ row: 3, col: 2 }, "End", { ...grid, ctrl: true }), { row: 9, col: 2 });
});

test("PgUp/PgDn move a screen of rows", () => {
  assert.deepEqual(moveCell({ row: 3, col: 1 }, "PageDown", grid), { row: 7, col: 1 });
  assert.deepEqual(moveCell({ row: 8, col: 1 }, "PageDown", grid), { row: 9, col: 1 });
  assert.deepEqual(moveCell({ row: 2, col: 1 }, "PageUp", grid), { row: 0, col: 1 });
});

test("rows that can't hold the focus (group headers) are stepped over", () => {
  const focusable = (row: number) => row !== 0 && row !== 3;
  const options = { ...grid, focusable };
  assert.deepEqual(moveCell({ row: 2, col: 0 }, "ArrowDown", options), { row: 4, col: 0 });
  assert.deepEqual(moveCell({ row: 4, col: 0 }, "ArrowUp", options), { row: 2, col: 0 });
  assert.deepEqual(moveCell({ row: 1, col: 0 }, "ArrowUp", options), { row: 1, col: 0 });
  assert.deepEqual(moveCell({ row: 5, col: 0 }, "Home", { ...options, ctrl: true }), { row: 1, col: 0 });
});

test("the pager counts pages of 100 lines", () => {
  assert.deepEqual(pagerOf(0, 0), { page: 1, pages: 1 });
  assert.deepEqual(pagerOf(0, 214), { page: 1, pages: 3 });
  assert.deepEqual(pagerOf(199, 214), { page: 2, pages: 3 });
  assert.deepEqual(pagerOf(1206, 31_512), { page: 13, pages: 316 });
});

test("a typed line number is read with or without separators, within the lines", () => {
  assert.equal(parseLineNumber("1.207", 31_512), 1207);
  assert.equal(parseLineNumber(" #12 ", 31_512), 12);
  assert.equal(parseLineNumber("0", 10), null);
  assert.equal(parseLineNumber("11", 10), null);
  assert.equal(parseLineNumber("1a", 10), null);
});

test("densities are recognised by name", () => {
  assert.equal(isDensity("comfortable"), true);
  assert.equal(isDensity("roomy"), false);
  assert.equal(isDensity(undefined), false);
});

test("a grouped layout puts a header row before each group's rows", () => {
  const layout = new GroupLayout([2, 0, 3], true);
  assert.equal(layout.count, 8);
  assert.equal(layout.totalLines, 5);
  assert.deepEqual(layout.at(0), { kind: "group", group: 0 });
  assert.deepEqual(layout.at(2), { kind: "row", group: 0, offset: 1, line: 1 });
  assert.deepEqual(layout.at(3), { kind: "group", group: 1 });
  assert.deepEqual(layout.at(4), { kind: "group", group: 2 });
  assert.deepEqual(layout.at(7), { kind: "row", group: 2, offset: 2, line: 4 });
  assert.equal(layout.at(8), undefined);
  assert.equal(layout.indexOfLine(0), 1);
  assert.equal(layout.indexOfLine(2), 5);
  assert.equal(layout.indexOfLine(4), 7);
  assert.equal(layout.lineAt(4), 2);
  assert.equal(layout.lineAt(5), 2);
  assert.equal(layout.startOf(2), 4);
});

test("without headers a layout is one list of rows", () => {
  const layout = new GroupLayout([3], false);
  assert.equal(layout.count, 3);
  assert.deepEqual(layout.at(2), { kind: "row", group: 0, offset: 2, line: 2 });
  assert.equal(layout.indexOfLine(2), 2);
  assert.equal(layout.indexOfLine(99), 2);
});

test("a total covers the empty columns beside it: a number to its left, a text to its right, numbers first", () => {
  // # · Data · Cobrar como (text) · Cat. · Descrição (text) · Trab. · Revis. (number) · Prod. · Taxa · Valor (number) · Situação
  const cols = [
    { align: "end" as const },
    {},
    {},
    {},
    {},
    { align: "end" as const },
    { align: "end" as const },
    { align: "end" as const },
    { align: "end" as const },
    { align: "end" as const },
    {},
  ];
  const filled = new Set([2, 4, 6, 9]);
  assert.deepEqual(
    totalsCells(cols, (i) => filled.has(i)),
    [
      { owner: null, col: 0, span: 1 },
      { owner: null, col: 1, span: 1 },
      { owner: 2, col: 2, span: 2 },
      // Descrição can't grow: Trab. was claimed by Revis., a number, first.
      { owner: 4, col: 4, span: 1 },
      { owner: 6, col: 5, span: 2 },
      { owner: 9, col: 7, span: 3 },
      { owner: null, col: 10, span: 1 },
    ],
  );
});

test("with no totals every column is its own empty cell; a centred total never grows", () => {
  assert.deepEqual(
    totalsCells([{}, { align: "center" }, {}], (i) => i === 1),
    [
      { owner: null, col: 0, span: 1 },
      { owner: 1, col: 1, span: 1 },
      { owner: null, col: 2, span: 1 },
    ],
  );
  assert.deepEqual(totalsCells([{}, {}], () => false).length, 2);
});
