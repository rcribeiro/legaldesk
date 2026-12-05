import assert from "node:assert/strict";
import { test } from "node:test";

import { initialSelection, selectedIds, toggle, type SelectableItem } from "./selection.ts";
import { templateSource } from "./source.ts";

const item = (
  id: string,
  requires: string[] = [],
  selected = true,
  disabled: string | null = null,
): SelectableItem => ({
  id,
  selected,
  disabled,
  requires,
});

test("a disabled item never starts selected", () => {
  const items = [item("a"), item("b", [], true, "administrator-only"), item("c", [], false)];
  assert.deepEqual([...initialSelection(items)], ["a"]);
});

test("ticking an edit ticks the view it requires; unticking the view unticks the edit", () => {
  const items = [
    item("grant:lawyer:rates.edit", ["grant:lawyer:rates.view"], false),
    item("grant:lawyer:rates.view", [], false),
  ];
  let selected = toggle(items, new Set(), "grant:lawyer:rates.edit", true);
  assert.deepEqual(selectedIds(items, selected), ["grant:lawyer:rates.edit", "grant:lawyer:rates.view"]);
  selected = toggle(items, selected, "grant:lawyer:rates.view", false);
  assert.deepEqual(selectedIds(items, selected), []);
});

test("unticking follows chains, and an item requiring a disabled one can't be ticked", () => {
  const items = [
    item("a", ["b"]),
    item("b", ["c"]),
    item("c"),
    item("d", ["e"], false),
    item("e", [], false, "administrator-only"),
  ];
  assert.deepEqual(selectedIds(items, toggle(items, initialSelection(items), "c", false)), []);
  assert.deepEqual(selectedIds(items, toggle(items, new Set(), "d", true)), []);
});

test("a template source names the template and version", () => {
  assert.deepEqual(templateSource("workflow-template:small-firm@2"), { key: "small-firm", version: 2 });
  assert.equal(templateSource(null), null);
  assert.equal(templateSource("profiles-screen"), null);
});
