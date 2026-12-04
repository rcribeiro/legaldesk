import assert from "node:assert/strict";
import { test } from "node:test";

import { layoutSections, spansFull } from "./layout-sections.ts";
import type { Layout } from "./types.ts";

const label = (pt: string) => ({ "pt-BR": pt, en: pt, es: pt });

test("the section jump lists the Layout's sections that show, in the Layout's order", () => {
  const layout: Layout = {
    entity: "matter",
    key: "default",
    name: label("Padrão"),
    sections: [
      { key: "identification", label: label("Identificação"), fields: [{ field: "title" }] },
      { key: "ebilling", label: label("E-billing"), fields: [{ field: "custom.ledesCode" }] },
      { key: "custom", label: label("Campos personalizados"), fields: [{ field: "custom.region" }] },
    ],
  };
  const sections = layoutSections(layout, {
    title: { visible: true, required: true, readOnly: false },
    "custom.ledesCode": { visible: false, required: false, readOnly: false },
  });
  assert.deepEqual(
    sections.map((s) => s.key),
    ["identification", "custom"],
  );
  // A section whose only field the page doesn't render (no standard or Custom Field of that name) would be empty.
  assert.deepEqual(
    layoutSections(layout, {}, (f) => f !== "custom.region").map((s) => s.key),
    ["identification", "ebilling"],
  );
});

test("long text, multiple choices and fields marked full take both columns", () => {
  assert.equal(spansFull("longText"), true);
  assert.equal(spansFull("choice", undefined, true), true);
  assert.equal(spansFull("text", { span: "full" }), true);
  assert.equal(spansFull("text", {}), false);
});
