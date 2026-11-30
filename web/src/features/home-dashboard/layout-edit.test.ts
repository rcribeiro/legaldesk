import assert from "node:assert/strict";
import { test } from "node:test";

import type { CatalogueItem, LayoutWidget } from "./api.ts";
import { add, changed, move, remove, resize, search, setSetting, settingOf } from "./layout-edit.ts";

const w = (key: string): LayoutWidget => ({ key, size: "S" });
const item = (key: string): CatalogueItem => ({
  key,
  area: "Time",
  visual: "kpi",
  sizes: ["S", "M"],
  defaultSize: "M",
  settings: [{ name: "period", values: ["week", "month"], default: "week" }],
});

test("moving a Widget reorders the list and stays within it", () => {
  const list = [w("a"), w("b"), w("c")];
  assert.deepEqual(
    move(list, 2, 0).map((x) => x.key),
    ["c", "a", "b"],
  );
  assert.deepEqual(
    move(list, 0, 9).map((x) => x.key),
    ["b", "c", "a"],
  );
  assert.deepEqual(
    move(list, 0, -1).map((x) => x.key),
    ["a", "b", "c"],
  );
});

test("adding uses the default size and never adds twice or past 24", () => {
  const added = add([w("a")], item("b"));
  assert.deepEqual(added[1], { key: "b", size: "M", settings: null });
  assert.equal(add(added, item("b")).length, 2);
  const full = Array.from({ length: 24 }, (_, i) => w(`k${i}`));
  assert.equal(add(full, item("x")).length, 24);
  assert.deepEqual(
    remove(added, "a").map((x) => x.key),
    ["b"],
  );
});

test("size and settings change one Widget; unset settings read the default", () => {
  const list = setSetting(resize([w("a"), w("b")], "a", "M"), "a", "period", "month");
  assert.equal(list[0]?.size, "M");
  assert.equal(settingOf(list[0]!, item("a"), "period"), "month");
  assert.equal(settingOf(list[1]!, item("b"), "period"), "week");
  assert.ok(changed([w("a"), w("b")], list));
  assert.ok(!changed([w("a")], [{ key: "a", size: "S", settings: null }]));
});

test("the catalogue search ignores case and accents", () => {
  const items = [
    { key: "1", text: "Minhas horas por caso" },
    { key: "2", text: "Pendências de cadastro" },
  ];
  assert.deepEqual(
    search(items, "PENDENCIAS", (i) => i.text).map((i) => i.key),
    ["2"],
  );
  assert.deepEqual(
    search(items, "horas caso", (i) => i.text).map((i) => i.key),
    ["1"],
  );
  assert.equal(search(items, " ", (i) => i.text).length, 2);
});
