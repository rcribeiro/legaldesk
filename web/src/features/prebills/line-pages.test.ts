import assert from "node:assert/strict";
import { test } from "node:test";

import { GroupLayout } from "../../components/grid/grid-model.ts";

import { nextRead, pageKey, pagesInView, pagesToKeepNear, splitRead, viewRead } from "./line-pages.ts";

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

test("Todos os casos over 40 one-line Matters in view: one request reads them all", () => {
  const positions = Array.from({ length: 40 }, (_, i) => i + 1);
  const layout = new GroupLayout(
    positions.map(() => 1),
    true,
  );
  const wanted = pagesInView(layout, positions, 0, layout.count - 1);
  const loaded = new Set<string>();
  const rowsOf = () => 1;
  let requests = 0;
  for (
    let read = nextRead(wanted, (k) => loaded.has(k), rowsOf);
    read;
    read = nextRead(wanted, (k) => loaded.has(k), rowsOf)
  ) {
    requests++;
    assert.equal(read.kind, "from");
    if (read.kind !== "from") break;
    assert.deepEqual([read.position, read.pageSize], [1, 40]);
    const items = positions.map((p) => ({ matterPosition: p }));
    for (const key of splitRead(items, read.pages, rowsOf).keys()) loaded.add(key);
  }
  assert.equal(requests, 1);
});

test("a read across sections stops at a gap in positions, a large section or 200 lines", () => {
  const page = (position: number, p = 0) => ({ key: `${position}:${p}`, position, page: p, start: 0 });
  const rows = new Map([
    [1, 60],
    [2, 60],
    [3, 60],
    [4, 60],
    [7, 1],
    [8, 500],
  ]);
  const rowsOf = (p: number) => rows.get(p) ?? 0;
  const none = () => false;
  // 60 + 60 + 60 = 180; a fourth would pass 200.
  const read = nextRead([page(1), page(2), page(3), page(4)], none, rowsOf);
  assert.deepEqual(read?.kind === "from" && read.pages.map((p) => p.position), [1, 2, 3]);
  // Not the next position (a filtered list): each alone.
  assert.equal(nextRead([page(4), page(7)], none, rowsOf)?.kind, "section");
  // A section larger than a page is read by its own pages.
  assert.equal(nextRead([page(7), page(8)], none, rowsOf)?.kind, "section");
  assert.equal(nextRead([page(8, 1)], none, rowsOf)?.kind, "section");
  // A section that came back short is left for its own read.
  const split = splitRead([{ matterPosition: 1 }, { matterPosition: 2 }], [page(1), page(2)], (p) => (p === 1 ? 1 : 2));
  assert.deepEqual([...split.keys()], ["1:0"]);
});

test("under a filter: the first page not loaded is read by its cursor, or the nearest known one before it", () => {
  const wanted = [3, 4].map((page) => ({ key: pageKey(2, page), position: 2, page, start: 1000 + page * 100 }));
  const cursors = new Map([["2", new Map([[1, "c1"]])]]);
  // Page 0 is loaded and page 1 has its cursor; page 3 has none yet, so page 1 is read first, then 2 by 1's next.
  const loaded = new Set([pageKey(2, 0)]);
  const read = viewRead(wanted, (k) => loaded.has(k), cursors);
  assert.deepEqual(read, {
    kind: "section",
    page: { key: pageKey(2, 1), position: 2, page: 1, start: 1100 },
    from: "after",
  });
  // Once a page with no next is loaded, nothing past it is asked for.
  loaded.add(pageKey(2, 1));
  assert.equal(
    viewRead(wanted, (k) => loaded.has(k), cursors),
    null,
  );
  // With its own cursor, the page itself is read.
  cursors.get("2")!.set(3, "c3");
  const third = viewRead(wanted, (k) => loaded.has(k), cursors);
  assert.equal(third?.kind === "section" ? third.page.key : null, pageKey(2, 3));
});

test("under a filter: the last page is read from the end, and the pages before it backwards (step 8b2b)", () => {
  const wanted = (pages: number[]) =>
    pages.map((page) => ({ key: pageKey(2, page), position: 2, page, start: 1000 + page * 100 }));
  const cursors = new Map([["2", new Map<number, string>()]]);
  const back = new Map([["2", new Map<number, string>()]]);
  const loaded = new Set([pageKey(2, 0)]);
  const ends = { back, lastPage: () => 40 };
  // "Última página": page 40 of 41, far from page 0, comes from the end.
  const last = viewRead(wanted([40]), (k) => loaded.has(k), cursors, ends);
  assert.deepEqual(last, {
    kind: "section",
    page: { key: pageKey(2, 40), position: 2, page: 40, start: 5000 },
    from: "last",
  });
  // Its previous cursor reads page 39 backwards; page 38 then waits for 39's.
  loaded.add(pageKey(2, 40));
  back.get("2")!.set(39, "b39");
  const before = viewRead(wanted([38, 39]), (k) => loaded.has(k), cursors, ends);
  assert.equal(before?.kind === "section" ? `${before.page.page}:${before.from}` : null, "39:before");
  // Near the start, the forward read wins; without ends (Descrição), never from the end.
  assert.equal(viewRead(wanted([1]), (k) => loaded.has(k), cursors, ends)?.kind === "section", true);
  assert.equal(viewRead(wanted([40]), () => false, new Map(), undefined)?.kind === "section", true);
  const forwardOnly = viewRead(wanted([40]), (k) => loaded.has(k) && k !== pageKey(2, 40), cursors);
  assert.equal(forwardOnly, null); // page 0 had no next: nothing past it
});
