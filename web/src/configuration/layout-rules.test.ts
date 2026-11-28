// Runs tests/conformance/layouts.json, the cases the .NET Layout rules also run. `npm test`
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

import { evaluateLayout, missingRequired, type LayoutContext } from "./layout-rules.ts";
import type { CustomField, EntityField, FieldState, Layout, LayoutUser } from "./types.ts";

type Case = {
  id: string;
  customFields: CustomField[];
  layout: Layout;
  record: Record<string, unknown>;
  user: LayoutUser;
  today: string;
  expected: Record<string, string>;
  missingRequired: string[];
};
const file = JSON.parse(readFileSync(new URL("../../../tests/conformance/layouts.json", import.meta.url), "utf8")) as {
  entity: { name: string; standardFields: EntityField[] };
  cases: Case[];
};

const describe = (s: FieldState) =>
  [s.visible ? "visible" : "hidden", s.required ? "required" : null, s.readOnly ? "readOnly" : null]
    .filter(Boolean)
    .join(",");

for (const c of file.cases) {
  test(c.id, () => {
    const context: LayoutContext = {
      configuration: { customFields: c.customFields, layouts: [] },
      layout: c.layout,
      entity: file.entity,
      record: c.record,
      user: c.user,
      today: c.today,
    };
    const states = Object.fromEntries(Object.entries(evaluateLayout(context)).map(([k, s]) => [k, describe(s)]));
    assert.deepEqual(states, c.expected);
    assert.deepEqual(missingRequired(context), c.missingRequired);
  });
}
