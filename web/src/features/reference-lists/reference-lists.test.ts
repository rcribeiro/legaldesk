import assert from "node:assert/strict";
import { test } from "node:test";

import { entryLabel, entryName, isReferenceList } from "./reference-lists.ts";

test("an entry shows its translation, or the pt-BR name", () => {
  const office = { code: "SP", name: "São Paulo", nameEn: "Sao Paulo HQ", nameEs: null };
  assert.equal(entryName(office, "en"), "Sao Paulo HQ");
  assert.equal(entryName(office, "es"), "São Paulo");
  assert.equal(entryLabel(office, "pt-BR"), "SP · São Paulo");
  assert.equal(entryLabel({ ...office, code: null }, "pt-BR"), "São Paulo");
  const subarea = { code: null, name: "Consultivo", nameEn: "Advisory", nameEs: null };
  assert.equal(
    entryLabel({ ...subarea, practiceArea: { name: "Trabalhista", nameEn: "Labor", nameEs: null } }, "en"),
    "Labor › Advisory",
  );
});

test("only the five lists are lists", () => {
  assert.ok(isReferenceList("client-groups"));
  assert.ok(!isReferenceList("categories"));
  assert.ok(!isReferenceList(null));
});
