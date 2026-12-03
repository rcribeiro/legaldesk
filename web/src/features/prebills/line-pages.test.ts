import assert from "node:assert/strict";
import { test } from "node:test";

import { GroupLayout } from "../../components/grid/grid-model.ts";

import { pagesInView, pagesToKeepNear } from "./line-pages.ts";

test("one section: the pages of 100 under the rows in view", () => {
  const layout = new GroupLayout([250], false);
  assert.deepEqual(
    pagesInView(layout, [7], 95, 105).map((p) => [p.key, p.start]),
    [
      ["7:0", 0],
      ["7:1", 100],
    ],
  );
});

test("Todos os casos: each section in view has its own pages; header rows need none", () => {
  const layout = new GroupLayout([2, 3], true);
  assert.deepEqual(
    pagesInView(layout, [4, 9], 0, 10).map((p) => [p.key, p.start]),
    [
      ["4:0", 1],
      ["9:0", 4],
    ],
  );
});

test("the pages kept are those in view, then the nearest, five at most unless more are in view", () => {
  const loaded = [0, 100, 200, 300, 400, 500, 600].map((start, i) => ({ key: `1:${i}`, start }));
  assert.deepEqual([...pagesToKeepNear(loaded, new Set(["1:6"]), 600)].sort(), ["1:2", "1:3", "1:4", "1:5", "1:6"]);
  const many = new Set(loaded.map((p) => p.key));
  assert.equal(pagesToKeepNear(loaded, many, 0).size, 7);
});
