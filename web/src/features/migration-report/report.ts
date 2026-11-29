/**
 * The Migration Report as the API returns it (GET /api/migration/report, /api/migration/runs/{id}; ADR-0028), and the pure
 * rules the screen applies to it. No React here, so `node --test` runs it.
 */

export type RunKind = "readiness-scan" | "pre-load" | "delta" | "archive";

export type Acceptance = {
  acceptedBy: string;
  signerName: string;
  signerRole: string | null;
  note: string | null;
  acceptedAt: string;
};

export type EntityReconciliation = {
  entity: string;
  read: number;
  created: number;
  updated: number;
  merged: number;
  notMigrated: number;
  /** Null for records rebuilt from the legacy rows rather than one per row (a Professional's periods). */
  balanced: boolean | null;
  totals: Record<string, number>;
};

export type TableReconciliation = {
  table: string;
  rows: number;
  archived: number;
  updated: number;
  unchanged: number;
  deletedInSource: number;
  /** Null for a Readiness Scan, which counts the tables without copying them. */
  balanced: boolean | null;
  mappedColumns: string[];
  archivedOnlyColumns: string[];
};

export type FindingCount = { entity: string; code: string; count: number; legacyIds: string[] };

export type Divergence = { code: string; entity: string; count: number; decidedIn: string | null };

export type AcceptBlockedBy =
  "already-accepted" | "readiness-scan" | "not-a-migration" | "unfinished" | "not-ready" | "newer-run";

export type Run = {
  id: string;
  kind: RunKind;
  startedAt: string;
  finishedAt: string | null;
  ready: boolean | null;
  reconciliation: EntityReconciliation[];
  legacyTables: TableReconciliation[];
  problems: FindingCount[];
  dataIssues: FindingCount[];
  divergences: Divergence[];
  acceptance: Acceptance | null;
  acceptBlockedBy: AcceptBlockedBy | null;
};

export type RunListItem = Pick<Run, "id" | "kind" | "startedAt" | "finishedAt" | "ready" | "acceptance">;

export type Report = { latest: Run | null; runs: RunListItem[] };

/** Persons, Clients and Matters in the order a firm reads them, then any other entity by name. */
const ENTITY_ORDER = ["person", "client", "matter"];

export function byEntity<T extends { entity: string }>(rows: readonly T[]): T[] {
  const rank = (e: string) => (ENTITY_ORDER.includes(e) ? ENTITY_ORDER.indexOf(e) : ENTITY_ORDER.length);
  return [...rows].sort((a, b) => rank(a.entity) - rank(b.entity) || a.entity.localeCompare(b.entity));
}

/**
 * What the header says: still running (or stopped), ready, with rows left behind that block the Cutover, or, for runs
 * recorded before this report (kind `archive`, ready unknown), archive counts only.
 */
export function runStatus(
  run: Pick<Run, "kind" | "finishedAt" | "ready">,
): "unfinished" | "ready" | "blocked" | "archive-only" {
  if (!run.finishedAt) return "unfinished";
  if (run.kind === "archive" || run.ready === null) return "archive-only";
  return run.ready ? "ready" : "blocked";
}

/** The badge colour of a status: blocking problems are danger, archive-only runs neutral. */
export function statusTone(status: ReturnType<typeof runStatus>): "success" | "danger" | "warning" | "neutral" {
  return { ready: "success", blocked: "danger", unfinished: "warning", "archive-only": "neutral" }[status] as
    "success" | "danger" | "warning" | "neutral";
}

/** Every entity's rows add up, and every legacy table's archive matches the rows read (when the run archives). */
export function reconciled(run: Pick<Run, "reconciliation" | "legacyTables">): boolean {
  return run.reconciliation.every((r) => r.balanced !== false) && run.legacyTables.every((t) => t.balanced !== false);
}

/** The sum of each column, for the reconciliation's total line. */
export function reconciliationTotal(rows: readonly EntityReconciliation[]) {
  return rows.reduce(
    (sum, r) => ({
      read: sum.read + r.read,
      created: sum.created + r.created,
      updated: sum.updated + r.updated,
      merged: sum.merged + r.merged,
      notMigrated: sum.notMigrated + r.notMigrated,
    }),
    { read: 0, created: 0, updated: 0, merged: 0, notMigrated: 0 },
  );
}

/** Open Data Issues now, by `entity:code`, from the Data Issues list's counts (GET /api/data-issues). */
export function openNow(counts: readonly { entity: string; code: string; count: number }[]): Map<string, number> {
  return new Map(counts.map((c) => [`${c.entity}:${c.code}`, c.count]));
}

/** The Data Issues list filtered to one code (and entity), e.g. /data-issues?entity=person&code=invalid-tax-id. */
export function dataIssuesLink(entity: string, code: string): string {
  return `/data-issues?${new URLSearchParams({ entity, code })}`;
}

/** The legacy IDs to show, and how many more there are (the report keeps up to 1,000 per code). */
export function legacyIdsPreview(finding: FindingCount, limit = 20): { shown: string[]; more: number } {
  const shown = finding.legacyIds.slice(0, limit);
  return { shown, more: finding.count - shown.length };
}

/** Columns mapped into the new model, out of all of a table's columns. */
export function coverage(tables: readonly TableReconciliation[]): { mapped: number; columns: number } {
  return tables.reduce(
    (sum, t) => ({
      mapped: sum.mapped + t.mappedColumns.length,
      columns: sum.columns + t.mappedColumns.length + t.archivedOnlyColumns.length,
    }),
    { mapped: 0, columns: 0 },
  );
}
