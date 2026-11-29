import assert from "node:assert/strict";
import { test } from "node:test";

import {
  byEntity,
  coverage,
  dataIssuesLink,
  legacyIdsPreview,
  openNow,
  reconciled,
  reconciliationTotal,
  runStatus,
  statusTone,
  type EntityReconciliation,
  type TableReconciliation,
} from "./report.ts";

const row = (entity: string, read: number, created: number, notMigrated = 0): EntityReconciliation => ({
  entity,
  read,
  created,
  updated: 0,
  merged: 0,
  notMigrated,
  balanced: read === created + notMigrated,
  totals: {},
});

const table = (balanced: boolean | null): TableReconciliation => ({
  table: "LDESK.CAD_CLIENTE",
  rows: 2,
  archived: 2,
  updated: 0,
  unchanged: 0,
  deletedInSource: 0,
  balanced,
  mappedColumns: ["CODIGO"],
  archivedOnlyColumns: ["ID_MOEDA", "ID_IDIOMA"],
});

test("entities read as a firm does: Persons, Clients, Matters, then the rest by name", () => {
  assert.deepEqual(
    byEntity([
      row("matter", 1, 1),
      row("zeta", 1, 1),
      row("person", 1, 1),
      row("alpha", 1, 1),
      row("client", 1, 1),
    ]).map((r) => r.entity),
    ["person", "client", "matter", "alpha", "zeta"],
  );
});

test("a run is unfinished, ready, blocked or archive-only", () => {
  const at = "2026-11-29T03:00:00Z";
  assert.equal(runStatus({ kind: "pre-load", finishedAt: null, ready: null }), "unfinished");
  assert.equal(runStatus({ kind: "pre-load", finishedAt: at, ready: true }), "ready");
  assert.equal(runStatus({ kind: "pre-load", finishedAt: at, ready: false }), "blocked");
  // Recorded before the report existed: nothing says rows were left behind, so not a red "blocked".
  assert.equal(runStatus({ kind: "archive", finishedAt: at, ready: null }), "archive-only");
  assert.equal(statusTone("archive-only"), "neutral");
  assert.equal(statusTone("blocked"), "danger");
});

test("the reconciliation holds when every entity and every archived table adds up", () => {
  assert.equal(
    reconciled({ reconciliation: [row("client", 3, 2, 1)], legacyTables: [table(true), table(null)] }),
    true,
  );
  assert.equal(reconciled({ reconciliation: [row("client", 3, 1, 1)], legacyTables: [] }), false);
  assert.equal(
    reconciled({ reconciliation: [{ ...row("professional-period", 8, 5), balanced: null }], legacyTables: [] }),
    true,
  );
  assert.equal(reconciled({ reconciliation: [], legacyTables: [table(false)] }), false);
});

test("the total line sums each column", () => {
  assert.deepEqual(reconciliationTotal([row("client", 3, 2, 1), row("matter", 5, 5)]), {
    read: 8,
    created: 7,
    updated: 0,
    merged: 0,
    notMigrated: 1,
  });
});

test("open Data Issues are looked up by entity and code, and link to the filtered list", () => {
  const open = openNow([{ entity: "person", code: "invalid-tax-id", count: 3 }]);
  assert.equal(open.get("person:invalid-tax-id"), 3);
  assert.equal(open.get("client:invalid-tax-id"), undefined);
  assert.equal(dataIssuesLink("person", "invalid-tax-id"), "/data-issues?entity=person&code=invalid-tax-id");
});

test("legacy IDs are previewed, with how many more there are", () => {
  assert.deepEqual(
    legacyIdsPreview({ entity: "client", code: "temporary-code", count: 25, legacyIds: ["a", "b", "c"] }, 2),
    {
      shown: ["a", "b"],
      more: 23,
    },
  );
});

test("coverage counts mapped columns out of all columns", () => {
  assert.deepEqual(coverage([table(true), table(true)]), { mapped: 2, columns: 6 });
});
