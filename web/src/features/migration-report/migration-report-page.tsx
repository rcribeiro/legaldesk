import { useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { dataIssueMessages, describeIssue } from "@/features/data-issues/messages";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { lookup, migrationReportMessages } from "./messages";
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
  type Report,
  type Run,
} from "./report";

/**
 * Relatório de migração (ADR-0028), for Tenant Admins: the latest Readiness Scan or Pre-load (or an earlier run from the
 * history), with the reconciliation of every legacy row, the rows left behind, Data Issues by code, the Intentional
 * Divergences, and the sign-off. Print-friendly, so it can be signed as a PDF.
 */
export function MigrationReportPage() {
  const { m } = useI18n(migrationReportMessages);
  const [params, setParams] = useSearchParams();
  const [reload, setReload] = useState(0);
  const selected = params.get("run");
  const report = useApi<Report>(`/api/migration/report?r=${reload}`);
  const chosen = useApi<Run>(selected ? `/api/migration/runs/${selected}?r=${reload}` : null);
  const run = selected
    ? chosen.status === "ok"
      ? chosen.data
      : null
    : report.status === "ok"
      ? report.data.latest
      : null;
  const loading = report.status === "loading" || (selected !== null && chosen.status === "loading");

  return (
    <section className="flex flex-col gap-6" aria-labelledby="migration-report-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto" data-tour="report-intro">
          <h1 id="migration-report-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
        </div>
        {run && (
          <Button variant="outline" onClick={() => window.print()} className="print:hidden" data-tour="report-print">
            <Icon name="print" /> {m.print}
          </Button>
        )}
      </div>

      {(report.status === "error" || chosen.status === "error") && <p role="alert">{m.loadFailed}</p>}
      {loading && (
        <Table>
          <tbody>
            <SkeletonRows columns={6} />
          </tbody>
        </Table>
      )}
      {report.status === "ok" && report.data.runs.length === 0 && (
        <EmptyState icon="move_down" title={m.emptyTitle} body={m.emptyBody} />
      )}

      {run && (
        <>
          {selected && report.status === "ok" && report.data.latest?.id !== run.id && (
            <p className="flex flex-wrap items-center gap-2 text-sm print:hidden" role="status">
              <Icon name="history" /> {m.viewingOlder}
              <Button variant="ghost" size="sm" onClick={() => setParams({})}>
                {m.viewLatest}
              </Button>
            </p>
          )}
          <RunHeader run={run} />
          <Reconciliation run={run} />
          <LegacyTables run={run} />
          {run.problems.length > 0 && <Problems run={run} />}
          <DataIssues run={run} />
          <Divergences run={run} />
          <AcceptanceBlock run={run} onAccepted={() => setReload((r) => r + 1)} />
        </>
      )}

      {report.status === "ok" && report.data.runs.length > 0 && (
        <div className="print:hidden">
          <History
            report={report.data}
            current={run?.id ?? null}
            onView={(id) => setParams(id === report.data.latest?.id ? {} : { run: id })}
          />
        </div>
      )}
    </section>
  );
}

function Section({
  title,
  intro,
  children,
  tour,
}: {
  title: string;
  intro?: string;
  children: ReactNode;
  tour?: string;
}) {
  return (
    <section className="flex break-inside-avoid-page flex-col gap-2" data-tour={tour}>
      <h2 className="text-base font-semibold">{title}</h2>
      {intro && <p className="max-w-3xl text-sm text-muted-foreground">{intro}</p>}
      {children}
    </section>
  );
}

function RunHeader({ run }: { run: Run }) {
  const { m, format, dateTime } = useI18n(migrationReportMessages);
  const status = runStatus(run);
  const balanced = reconciled(run);
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-4" data-tour="report-status">
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-base font-semibold">{lookup(m, `kind:${run.kind}`, run.kind)}</span>
        <Badge tone={statusTone(status)}>
          <Icon
            name={status === "ready" ? "check_circle" : status === "archive-only" ? "info" : "error"}
            size="sm"
            className="mr-1"
          />
          {lookup(m, `status:${status}`)}
        </Badge>
      </div>
      <p className="text-sm text-muted-foreground">{lookup(m, `kindHelp:${run.kind}`, "")}</p>
      <dl className="grid gap-x-6 gap-y-1 text-sm sm:grid-cols-[auto_1fr]">
        <dt className="text-muted-foreground">{m.startedAt}</dt>
        <dd className="tabular-nums">{dateTime(run.startedAt)}</dd>
        <dt className="text-muted-foreground">{m.finishedAt}</dt>
        <dd className="tabular-nums">{run.finishedAt ? dateTime(run.finishedAt) : m.notFinished}</dd>
        <dt className="text-muted-foreground">{m.run}</dt>
        <dd className="font-mono text-xs">{run.id}</dd>
      </dl>
      {run.finishedAt && (
        <p className={`flex items-center gap-1 text-sm ${balanced ? "text-success" : "text-destructive"}`}>
          <Icon name={balanced ? "verified" : "report"} /> {balanced ? m.reconciledYes : m.reconciledNo}
        </p>
      )}
      {run.acceptance && (
        <p className="text-sm">
          <Icon name="approval" />{" "}
          {format(run.acceptance.signerRole ? m.acceptedByRole : m.acceptedBy, {
            name: run.acceptance.signerName,
            role: run.acceptance.signerRole ?? "",
            date: dateTime(run.acceptance.acceptedAt),
          })}
        </p>
      )}
    </div>
  );
}

function Balanced({ value }: { value: boolean | null }) {
  const { m } = useI18n(migrationReportMessages);
  if (value === null) return <span className="text-muted-foreground">—</span>;
  return (
    <span className={`inline-flex items-center gap-1 ${value ? "text-success" : "text-destructive"}`}>
      <Icon name={value ? "check" : "close"} size="sm" /> {value ? m.addsYes : m.addsNo}
    </span>
  );
}

function Reconciliation({ run }: { run: Run }) {
  const { m, count } = useI18n(migrationReportMessages);
  const rows = byEntity(run.reconciliation);
  const total = reconciliationTotal(rows);
  const withTotals = rows.filter((r) => Object.keys(r.totals).length > 0);
  const n = (value: number) => <span className="tabular-nums">{count(value)}</span>;
  return (
    <Section title={m.reconciliation} intro={m.reconciliationIntro} tour="report-reconciliation">
      <Table>
        <thead>
          <tr>
            <Th>{m.entity}</Th>
            <Th className="text-right">{m.read}</Th>
            <Th className="text-right">{m.created}</Th>
            <Th className="text-right">{m.updated}</Th>
            <Th className="text-right">
              <abbr title={m.mergedHelp} className="no-underline">
                {m.merged}
              </abbr>
            </Th>
            <Th className="text-right">{m.notMigrated}</Th>
            <Th>{m.adds}</Th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.entity}>
              <Td className="font-semibold">{lookup(m, `entity:${r.entity}`, r.entity)}</Td>
              <Td className="text-right">{n(r.read)}</Td>
              <Td className="text-right">{n(r.created)}</Td>
              <Td className="text-right">{n(r.updated)}</Td>
              <Td className="text-right">{n(r.merged)}</Td>
              <Td className={`text-right ${r.notMigrated > 0 ? "font-semibold text-destructive" : ""}`}>
                {n(r.notMigrated)}
              </Td>
              <Td>
                {r.balanced === null ? (
                  <span className="text-xs text-muted-foreground">{m.rebuiltHelp}</span>
                ) : (
                  <Balanced value={r.balanced} />
                )}
              </Td>
            </tr>
          ))}
          {rows.length > 1 && (
            <tr className="font-semibold">
              <Td>{m.total}</Td>
              <Td className="text-right">{n(total.read)}</Td>
              <Td className="text-right">{n(total.created)}</Td>
              <Td className="text-right">{n(total.updated)}</Td>
              <Td className="text-right">{n(total.merged)}</Td>
              <Td className="text-right">{n(total.notMigrated)}</Td>
              <Td />
            </tr>
          )}
        </tbody>
      </Table>
      {withTotals.length > 0 && (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {withTotals.map((r) => (
            <div key={r.entity} className="rounded-lg border p-3 text-sm">
              <p className="mb-1 text-xs font-semibold text-muted-foreground uppercase">
                {m.controlTotals} · {lookup(m, `entity:${r.entity}`, r.entity)}
              </p>
              <dl className="grid grid-cols-[1fr_auto] gap-x-4 gap-y-0.5">
                {Object.entries(r.totals).map(([key, value]) => (
                  <div key={key} className="contents">
                    <dt>{lookup(m, `total:${key}`, key)}</dt>
                    <dd className="text-right tabular-nums">{count(value)}</dd>
                  </div>
                ))}
              </dl>
            </div>
          ))}
        </div>
      )}
    </Section>
  );
}

function LegacyTables({ run }: { run: Run }) {
  const { m, format, count } = useI18n(migrationReportMessages);
  const [open, setOpen] = useState(false);
  if (run.legacyTables.length === 0) return null;
  const cover = coverage(run.legacyTables);
  const scan = run.kind === "readiness-scan";
  return (
    <Section title={m.legacyTables} intro={m.legacyTablesIntro}>
      <p className="text-sm">{format(m.coverage, { mapped: count(cover.mapped), columns: count(cover.columns) })}</p>
      <div>
        <Button
          variant="outline"
          size="sm"
          aria-expanded={open}
          onClick={() => setOpen((o) => !o)}
          className="print:hidden"
        >
          <Icon name={open ? "expand_less" : "expand_more"} size="sm" />{" "}
          {open ? m.hideTables : format(m.showTables, { count: run.legacyTables.length })}
        </Button>
      </div>
      {/* Always printed: the signed report carries the per-table reconciliation. */}
      <div className={open ? "" : "hidden print:block"}>
        <Table>
          <thead>
            <tr>
              <Th>{m.table}</Th>
              <Th className="text-right">{m.rows}</Th>
              <Th className="text-right">{m.archived}</Th>
              <Th className="text-right">{m.updated}</Th>
              <Th className="text-right">{m.unchanged}</Th>
              <Th className="text-right">{m.deletedInSource}</Th>
              <Th>{m.columns}</Th>
              <Th>{m.adds}</Th>
            </tr>
          </thead>
          <tbody>
            {run.legacyTables.map((t) => (
              <tr key={t.table} className="align-top">
                <Td className="font-mono text-xs">{t.table}</Td>
                <Td className="text-right tabular-nums">{count(t.rows)}</Td>
                {scan ? (
                  <Td colSpan={4} className="text-muted-foreground">
                    {m.notArchivedYet}
                  </Td>
                ) : (
                  <>
                    <Td className="text-right tabular-nums">{count(t.archived)}</Td>
                    <Td className="text-right tabular-nums">{count(t.updated)}</Td>
                    <Td className="text-right tabular-nums">{count(t.unchanged)}</Td>
                    <Td className="text-right tabular-nums">{count(t.deletedInSource)}</Td>
                  </>
                )}
                <Td>
                  <details>
                    <summary className="cursor-pointer">
                      {format(m.columnsMapped, {
                        mapped: t.mappedColumns.length,
                        archivedOnly: t.archivedOnlyColumns.length,
                      })}
                    </summary>
                    <p className="mt-1 text-xs">
                      <span className="font-semibold">{m.mappedColumns}:</span>{" "}
                      <span className="font-mono break-all">{t.mappedColumns.join(", ") || m.none}</span>
                    </p>
                    <p className="text-xs">
                      <span className="font-semibold">{m.archivedOnlyColumns}:</span>{" "}
                      <span className="font-mono break-all">{t.archivedOnlyColumns.join(", ") || m.none}</span>
                    </p>
                  </details>
                </Td>
                <Td>
                  <Balanced value={t.balanced} />
                </Td>
              </tr>
            ))}
          </tbody>
        </Table>
      </div>
    </Section>
  );
}

function Problems({ run }: { run: Run }) {
  const { m, format, count } = useI18n(migrationReportMessages);
  const api = useApiClient();
  const [failed, setFailed] = useState(false);
  return (
    <Section title={m.problems} intro={m.problemsIntro}>
      <div className="print:hidden">
        <Button
          variant="outline"
          size="sm"
          onClick={() =>
            void api
              .download(`/api/migration/runs/${run.id}/problems.csv`, "registros-para-tras.csv")
              .then((ok) => setFailed(!ok))
          }
        >
          <Icon name="download" size="sm" /> {m.downloadProblems}
        </Button>
        {failed && (
          <p role="alert" className="text-sm text-destructive">
            {m.downloadFailed}
          </p>
        )}
      </div>
      <Table>
        <thead>
          <tr>
            <Th>{m.entity}</Th>
            <Th>{m.code}</Th>
            <Th className="text-right">{m.count}</Th>
            <Th>{m.legacyIds}</Th>
          </tr>
        </thead>
        <tbody>
          {byEntity(run.problems).map((p) => {
            const { shown, more } = legacyIdsPreview(p);
            return (
              <tr key={`${p.entity}:${p.code}`} className="align-top">
                <Td>{lookup(m, `entity:${p.entity}`, p.entity)}</Td>
                <Td>
                  <span className="font-semibold">{lookup(m, `problem:${p.code}`, p.code)}</span>
                  <span className="block font-mono text-xs text-muted-foreground">{p.code}</span>
                </Td>
                <Td className="text-right font-semibold text-destructive tabular-nums">{count(p.count)}</Td>
                <Td className="font-mono text-xs break-all">
                  {shown.join(", ")}
                  {more > 0 && (
                    <span className="text-muted-foreground"> {format(m.andMore, { count: count(more) })}</span>
                  )}
                </Td>
              </tr>
            );
          })}
        </tbody>
      </Table>
    </Section>
  );
}

function DataIssues({ run }: { run: Run }) {
  const { m, count } = useI18n(migrationReportMessages);
  const { m: dm } = useI18n(dataIssueMessages);
  // The Data Issues list's counts of open issues, by entity and code (Tenant Admins can read it; ADR-0028).
  const open = useApi<{ counts: { entity: string; code: string; count: number }[] }>("/api/data-issues?pageSize=1");
  const openByCode = open.status === "ok" ? openNow(open.data.counts) : null;
  return (
    <Section title={m.dataIssues} intro={m.dataIssuesIntro} tour="report-data-issues">
      {run.dataIssues.length === 0 ? (
        <p className="text-sm text-muted-foreground">{m.noDataIssues}</p>
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.entity}</Th>
              <Th>{m.code}</Th>
              <Th className="text-right">{m.atRun}</Th>
              <Th className="text-right">{m.openNow}</Th>
              <Th className="print:hidden">
                <span className="sr-only">{m.viewIssues}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {byEntity(run.dataIssues).map((i) => {
              const { label, help } = describeIssue(dm, i.code);
              return (
                <tr key={`${i.entity}:${i.code}`} className="align-top">
                  <Td>{lookup(m, `entity:${i.entity}`, i.entity)}</Td>
                  <Td>
                    <span className="font-semibold">{label}</span>
                    <span className="block text-xs text-muted-foreground">{help}</span>
                  </Td>
                  <Td className="text-right tabular-nums">{count(i.count)}</Td>
                  <Td className="text-right tabular-nums">
                    {openByCode ? count(openByCode.get(`${i.entity}:${i.code}`) ?? 0) : "…"}
                  </Td>
                  <Td className="text-right print:hidden">
                    <Link
                      to={dataIssuesLink(i.entity, i.code)}
                      className="inline-flex items-center gap-1 font-semibold whitespace-nowrap text-primary hover:underline"
                    >
                      {m.viewIssues} <Icon name="arrow_forward" size="sm" />
                    </Link>
                  </Td>
                </tr>
              );
            })}
          </tbody>
        </Table>
      )}
    </Section>
  );
}

function Divergences({ run }: { run: Run }) {
  const { m, format, count } = useI18n(migrationReportMessages);
  return (
    <Section title={m.divergences} intro={m.divergencesIntro} tour="report-divergences">
      {run.divergences.length === 0 ? (
        <p className="text-sm text-muted-foreground">{m.noDivergences}</p>
      ) : (
        <ul className="flex flex-col gap-2">
          {run.divergences.map((d) => (
            <li key={`${d.code}:${d.entity}`} className="break-inside-avoid rounded-lg border p-3 text-sm">
              <div className="flex flex-wrap items-baseline gap-2">
                <span className="font-semibold">{lookup(m, `divergence:${d.code}`, d.code)}</span>
                <span className="text-muted-foreground">
                  {lookup(m, `entity:${d.entity}`, d.entity)} · <span className="tabular-nums">{count(d.count)}</span>
                </span>
              </div>
              <p className="mt-1">{lookup(m, `divergence:${d.code}.help`, m.notCatalogued)}</p>
              <p className="mt-1 text-xs text-muted-foreground">
                {d.decidedIn
                  ? format(m.decidedIn, { reference: lookup(m, `decision:${d.decidedIn}`, d.decidedIn) })
                  : m.notCatalogued}
              </p>
            </li>
          ))}
        </ul>
      )}
    </Section>
  );
}

function AcceptanceBlock({ run, onAccepted }: { run: Run; onAccepted: () => void }) {
  const { m, format, dateTime } = useI18n(migrationReportMessages);
  const api = useApiClient();
  const [name, setName] = useState("");
  const [role, setRole] = useState("");
  const [note, setNote] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);

  async function accept() {
    setBusy(true);
    const response = await api
      .post(`/api/migration/runs/${run.id}/acceptance`, { name, role: role || null, note: note || null })
      .finally(() => setBusy(false));
    if (!response.ok) {
      setBanner({
        kind: "error",
        text: format(m.acceptFailed, { message: response.problems[0]?.message ?? response.message }),
      });
      return;
    }
    setBanner({ kind: "ok", text: m.acceptedMessage });
    onAccepted();
  }

  const a = run.acceptance;
  return (
    <Section title={m.acceptance} intro={a ? undefined : m.acceptanceIntro} tour="report-acceptance">
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {a ? (
        <div className="flex flex-col gap-1 rounded-lg border p-4 text-sm" data-testid="report-accepted">
          <p className="flex items-center gap-1 font-semibold text-success">
            <Icon name="approval" />
            {format(a.signerRole ? m.acceptedByRole : m.acceptedBy, {
              name: a.signerName,
              role: a.signerRole ?? "",
              date: dateTime(a.acceptedAt),
            })}
          </p>
          <p className="text-muted-foreground">{format(m.acceptedUser, { user: a.acceptedBy })}</p>
          {a.note && (
            <p>
              <span className="font-semibold">{m.note}:</span> {a.note}
            </p>
          )}
        </div>
      ) : run.acceptBlockedBy ? (
        <div className="flex flex-col items-start gap-2 print:hidden">
          <Button disabled aria-describedby="acceptance-blocked">
            <Icon name="approval" /> {m.accept}
          </Button>
          <p id="acceptance-blocked" className="text-sm text-muted-foreground">
            {lookup(m, `blocked:${run.acceptBlockedBy}`)}
          </p>
        </div>
      ) : (
        <form
          className="flex max-w-xl flex-col gap-3 rounded-lg border p-4 print:hidden"
          onSubmit={(e) => {
            e.preventDefault();
            void accept();
          }}
        >
          <Field id="acceptance-name" label={m.signerName} required>
            <Input value={name} onChange={(e) => setName(e.target.value)} maxLength={200} autoComplete="name" />
          </Field>
          <Field id="acceptance-role" label={m.signerRole}>
            <Input
              value={role}
              onChange={(e) => setRole(e.target.value)}
              maxLength={200}
              autoComplete="organization-title"
            />
          </Field>
          <Field id="acceptance-note" label={m.note}>
            <Textarea value={note} onChange={(e) => setNote(e.target.value)} maxLength={2000} />
          </Field>
          <label className="flex items-start gap-2 text-sm">
            <Checkbox checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)} className="mt-0.5" />
            {m.confirmAcceptance}
          </label>
          <div>
            <Button type="submit" disabled={busy || !confirmed || name.trim() === ""}>
              <Icon name="approval" /> {busy ? m.accepting : m.accept}
            </Button>
          </div>
        </form>
      )}
      {/* On paper, a report not yet accepted in LegalDesk carries lines to sign by hand. */}
      {!a && (
        <div className="hidden grid-cols-2 gap-8 pt-10 text-sm print:grid">
          <p className="border-t pt-1">{m.signature}</p>
          <p className="border-t pt-1">{m.signatureDate}</p>
        </div>
      )}
    </Section>
  );
}

function History({
  report,
  current,
  onView,
}: {
  report: Report;
  current: string | null;
  onView: (id: string) => void;
}) {
  const { m, dateTime } = useI18n(migrationReportMessages);
  return (
    <Section title={m.history} intro={m.historyIntro} tour="report-history">
      <div>
        <Table>
          <thead>
            <tr>
              <Th>{m.startedAt}</Th>
              <Th>{m.run}</Th>
              <Th>{m.status}</Th>
              <Th>{m.accepted}</Th>
              <Th>
                <span className="sr-only">{m.view}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {report.runs.map((r) => {
              const status = runStatus(r);
              return (
                <tr key={r.id} className={r.id === current ? "bg-muted" : "hover:bg-muted"}>
                  <Td className="tabular-nums">{dateTime(r.startedAt)}</Td>
                  <Td>{lookup(m, `kind:${r.kind}`, r.kind)}</Td>
                  <Td>
                    <Badge tone={statusTone(status)}>{lookup(m, `status:${status}`)}</Badge>
                  </Td>
                  <Td>
                    {r.acceptance ? `${r.acceptance.signerName} · ${dateTime(r.acceptance.acceptedAt)}` : m.notAccepted}
                  </Td>
                  <Td className="text-right">
                    {r.id === current ? (
                      <span className="text-xs text-muted-foreground">{m.viewing}</span>
                    ) : (
                      <Button variant="outline" size="sm" onClick={() => onView(r.id)}>
                        {m.view}
                      </Button>
                    )}
                  </Td>
                </tr>
              );
            })}
          </tbody>
        </Table>
      </div>
    </Section>
  );
}
