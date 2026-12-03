import assert from "node:assert/strict";
import { test } from "node:test";

import {
  currentSection,
  fieldChanges,
  neighbourSection,
  sameValue,
  sectionMarks,
  setChanges,
  visibleProblems,
  type RecordProblem,
} from "./record-state.ts";

test("empty text, null and undefined are the same; typing the saved value back clears the change", () => {
  assert.equal(sameValue("", null), true);
  assert.equal(sameValue(undefined, ""), true);
  assert.equal(sameValue("a", "a"), true);
  assert.equal(sameValue("a", "b"), false);
  assert.equal(sameValue(["x", "y"], ["x", "y"]), true);
  assert.equal(sameValue(["x"], ["x", "y"]), false);
  assert.equal(sameValue(false, null), false);
});

test("field changes name the section of each changed field", () => {
  const changes = fieldChanges(
    { name: "Advogado", description: null, isDefault: false },
    { name: "Advogado sênior", description: "", isDefault: true },
    { name: "general", description: "general", isDefault: "general" },
  );
  assert.deepEqual(changes, [
    { key: "name", section: "general" },
    { key: "isDefault", section: "general" },
  ]);
});

test("each key added to or removed from a set counts once", () => {
  const changes = setChanges(["a", "b"], ["b", "c"], (k) => `s-${k}`);
  assert.deepEqual(changes, [
    { key: "c", section: "s-c" },
    { key: "a", section: "s-a" },
  ]);
  assert.deepEqual(
    setChanges(["a"], ["a"], () => "x"),
    [],
  );
});

const problems: RecordProblem[] = [
  { field: "name", section: "general", label: "Nome", message: "Obrigatório" },
  { field: "permissions", section: "time", label: "Permissões", message: "Recusado", server: true },
];

test("the form's own problems show after the field is left or on Salvar; the server's at once", () => {
  assert.deepEqual(
    visibleProblems(problems, new Set(), false).map((p) => p.field),
    ["permissions"],
  );
  assert.deepEqual(
    visibleProblems(problems, new Set(["name"]), false).map((p) => p.field),
    ["name", "permissions"],
  );
  assert.equal(visibleProblems(problems, new Set(), true).length, 2);
});

test("a section shows its error count and whether it changed", () => {
  const marks = sectionMarks(
    [
      { key: "general", label: "Geral" },
      { key: "time", label: "Horas" },
      { key: "billing", label: "Faturamento" },
    ],
    [{ key: "x", section: "billing" }],
    problems,
  );
  assert.deepEqual(marks.get("general"), { errors: 1, changed: false });
  assert.deepEqual(marks.get("time"), { errors: 1, changed: false });
  assert.deepEqual(marks.get("billing"), { errors: 0, changed: true });
});

test("scroll-spy: the last section whose top passed, or the last one at the end", () => {
  const tops = [
    { key: "a", top: 0 },
    { key: "b", top: 300 },
    { key: "c", top: 900 },
  ];
  assert.equal(currentSection(tops, { top: 0, height: 500, scrollHeight: 1200 }), "a");
  assert.equal(currentSection(tops, { top: 270, height: 500, scrollHeight: 1200 }), "b");
  assert.equal(currentSection(tops, { top: 700, height: 500, scrollHeight: 1200 }), "c");
  assert.equal(currentSection([], { top: 0, height: 1, scrollHeight: 1 }), undefined);
  // A page that doesn't scroll stays on its first section.
  assert.equal(currentSection(tops, { top: 0, height: 1200, scrollHeight: 1200 }), "a");
});

test("Alt+↓/↑ move to the next or previous section, and stop at the ends", () => {
  assert.equal(neighbourSection(["a", "b", "c"], "b", 1), "c");
  assert.equal(neighbourSection(["a", "b", "c"], "b", -1), "a");
  assert.equal(neighbourSection(["a", "b", "c"], "c", 1), undefined);
  assert.equal(neighbourSection(["a", "b", "c"], undefined, 1), "a");
});
