import assert from "node:assert/strict";
import { test } from "node:test";

import { PAGES, type PagePath } from "../routes.ts";
import { NAV_GROUPS } from "./nav.ts";
import { missingPermissions, PAGE_ALL_PERMISSIONS, PAGE_PERMISSIONS } from "./page-access.ts";

test("every gated page is a page of the route table", () => {
  for (const path of [...Object.keys(PAGE_PERMISSIONS), ...Object.keys(PAGE_ALL_PERMISSIONS)])
    assert.ok(path in PAGES, path);
});

test("a menu item never leads to a page its Users can't open", () => {
  for (const item of NAV_GROUPS.flatMap((g) => g.items)) {
    const needed = PAGE_PERMISSIONS[item.to as PagePath];
    if (!needed || !item.permission) continue;
    const shown = Array.isArray(item.permission) ? item.permission : [item.permission];
    for (const p of shown) assert.ok(needed.includes(p), `${item.to}: the menu shows it with ${p}`);
  }
});

test("any one of the page's Permissions opens it", () => {
  assert.equal(
    missingPermissions("/rates/tables", (p) => p === "rates.view"),
    null,
  );
  assert.deepEqual(
    missingPermissions("/settings", () => false),
    ["configuration.manage"],
  );
  assert.equal(
    missingPermissions("/clients", () => false),
    null,
  );
});

test("a page that needs every one of its Permissions names the ones missing", () => {
  assert.deepEqual(
    missingPermissions("/admin/workflow-template", (p) => p === "configuration.manage"),
    ["profiles.manage"],
  );
  assert.equal(
    missingPermissions("/admin/workflow-template", () => true),
    null,
  );
});
