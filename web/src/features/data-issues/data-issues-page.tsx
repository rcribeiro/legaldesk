import { useState } from "react";
import { Link, useNavigate } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  FilterBar,
  ListError,
  ResultCount,
  KeysetPager,
  KeysetRestartNotice,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useCursorRecovery, useKeysetUrl, useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import {
  dataIssueMessages,
  describeIssue,
  entityLabel as entityOf,
  issueKey,
  legacyValueText,
  type DataIssue,
} from "./messages";

type Page = {
  items: { issue: DataIssue; record: { label: string; link: string | null } | null }[];
  /** With the counts, on the first page only (null on later keyset pages). */
  total: number | null;
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  pageSize: number;
  counts: { entity: string; code: string; count: number }[] | null;
  statusCounts: Record<"Open" | "Resolved" | "Accepted", number> | null;
};

const FILTER_KEYS = ["entity", "code", "status"] as const;

/**
 * Pendências de cadastro (ADR-0028), for Tenant Admins: every Data Issue, with counts per type that act as filters, status
 * tabs, "Abrir registro" and "Aceitar como está" (with a reason), and an export for Excel. docs/ux/reference-patterns.md.
 */
export function DataIssuesPage() {
  const { m, format, date } = useI18n(dataIssueMessages);
  // A legacy CPF is masked without persons.view-tax-ids, and the server refuses filtering or sorting by legacy value (ADR-0036 §11).
  const seesCpfs = useAccess().can("persons.view-tax-ids");
  const { m: lm } = useI18n(listMessages);
  const api = useApiClient();
  const navigate = useNavigate();
  const {
    params,
    sort,
    conditions,
    go,
    setSort,
    isDefaultSort,
    clearAll,
    api: listParams,
  } = useListUrl("entity,code,raisedAt");
  const [reload, setReload] = useState(0);
  const [pending, setPending] = useState<DataIssue | null>(null);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "25");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const status = values.status || "Open";
  const query = new URLSearchParams({
    pageSize: String(pageSize),
    ...Object.fromEntries(Object.entries(values).filter(([, v]) => v)),
    status,
  });
  const result = useApi<Page>(`/api/data-issues?${query}&r=${reload}${listParams}${keyset.api}`);
  // The total and counts come with the first page only (ADR-0048): later pages take the first page's.
  const first = result.status === "ok" ? keyset.withSummary(result.data) : null;
  const recovery = useCursorRecovery(result, keyset);
  const advanced: FilterField[] = [
    ...(seesCpfs ? [{ key: "legacyValue", label: m.legacyValue, type: "text" as const }] : []),
    { key: "legacyId", label: m.legacyId, type: "text" },
    { key: "code", label: m.code, type: "text" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const entityLabel = (e: string) => entityOf(m, e);
  const statusLabel = (s: string) => ({ Open: m.open, Resolved: m.resolved, Accepted: m.accepted })[s] ?? s;
  // One chip per wording (the "truncated-*" codes share one), so the counts read as types of problem.
  const types = first?.counts
    ? Object.values(
        first.counts.reduce<Record<string, { key: string; code: string; label: string; count: number }>>((all, c) => {
          const key = `${c.entity}:${issueKey(c.code)}`;
          all[key] ??= {
            key,
            code: c.code,
            label: `${entityLabel(c.entity)} · ${describeIssue(m, c.code).label}`,
            count: 0,
          };
          all[key].count += c.count;
          return all;
        }, {}),
      )
    : [];

  // The export holds every status unless one is chosen (a Cutover's clean-up needs them all).
  const exportQuery = `${new URLSearchParams(Object.fromEntries(Object.entries(values).filter(([, v]) => v)))}${listParams}`;

  async function accept() {
    if (!pending) return;
    setBusy(true);
    const response = await api.post(`/api/data-issues/${pending.id}/accept`, { reason }).finally(() => setBusy(false));
    if (!response.ok) {
      setBanner({
        kind: "error",
        text: format(m.acceptFailed, { message: response.problems[0]?.message ?? response.message }),
      });
      return;
    }
    setPending(null);
    setReason("");
    setBanner({ kind: "ok", text: m.acceptedMessage });
    setReload((r) => r + 1);
  }

  return (
    <DataPage aria-labelledby="data-issues-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="data-issues-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
        </div>
        <span data-tour="data-issues-export">
          <ExportButton list="data-issues" query={exportQuery} count={first?.total ?? null} />
        </span>
      </div>

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {types.length > 0 && (
        <div className="flex flex-col gap-1" data-tour="data-issues-types">
          <span className="text-xs font-semibold text-muted-foreground uppercase">{m.byType}</span>
          <div className="flex flex-wrap gap-2">
            {types.map((t) => (
              <button
                key={t.key}
                type="button"
                aria-pressed={values.code === t.code}
                onClick={() => go({ code: values.code === t.code ? "" : t.code, page: "" })}
                className={`rounded-[var(--ds-radius-pill)] border px-3 py-1 text-sm ${values.code === t.code ? "bg-secondary font-semibold text-secondary-foreground" : "hover:bg-accent"}`}
              >
                {t.label} <span className="text-muted-foreground tabular-nums">{t.count.toLocaleString()}</span>
              </button>
            ))}
          </div>
        </div>
      )}

      <FilterBar
        values={values}
        onChange={go}
        advanced={{ fields: advanced, conditions }}
        filters={[
          {
            key: "entity",
            label: m.entity,
            options: ["person", "client", "matter", "professional", "time-entry"].map((e) => ({
              value: e,
              label: entityLabel(e),
            })),
          },
        ]}
      />

      <StatusTabs
        value={status}
        onChange={(s) => go({ status: s, page: "" })}
        tabs={[
          { value: "Open", label: m.open, count: first?.statusCounts?.Open },
          {
            value: "Resolved",
            label: m.resolved,
            count: first?.statusCounts?.Resolved,
            tone: "success",
          },
          {
            value: "Accepted",
            label: m.accepted,
            count: first?.statusCounts?.Accepted,
          },
          {
            value: "All",
            label: lm.all,
            count: first?.statusCounts ? Object.values(first.statusCounts).reduce((a, b) => a + b, 0) : undefined,
          },
        ]}
      />

      {pending && (
        <form
          className="flex flex-wrap items-end gap-2 rounded-lg border p-4"
          onSubmit={(e) => {
            e.preventDefault();
            void accept();
          }}
        >
          <Field id="data-issue-reason" label={`${m.accept}: ${m.reason}`} className="min-w-64 flex-1" required>
            <Input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
          <Button type="submit" disabled={busy || reason.trim() === ""}>
            {m.confirm}
          </Button>
          <Button type="button" variant="ghost" onClick={() => setPending(null)}>
            {m.cancel}
          </Button>
        </form>
      )}

      <KeysetRestartNotice show={recovery.restarted} />
      {result.status === "error" && !recovery.invalid && (
        <ListError message={result.message} problems={result.problems} onClear={clearAll} />
      )}
      <ResultCount count={first?.total ?? null} />
      {result.status === "ok" && result.data.items.length === 0 && conditions.length > 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState icon="task_alt" title={m.emptyTitle} body={m.emptyBody} />
      ) : (
        <>
          <DataTable>
            <thead>
              <tr>
                <Th>{m.record}</Th>
                {th("code", m.code)}
                {seesCpfs ? th("legacyValue", m.legacyValue) : <Th>{m.legacyValue}</Th>}
                {th("raisedAt", m.since)}
                {th("status", m.status)}
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "error" ? null : result.status !== "ok" ? (
                <SkeletonRows columns={6} />
              ) : (
                result.data.items.map(({ issue, record }) => {
                  const { label, help } = describeIssue(m, issue.code);
                  return (
                    <tr key={issue.id} className="hover:bg-muted">
                      <Td>
                        <span className="block text-xs text-muted-foreground">{entityLabel(issue.entity)}</span>
                        {record?.link ? (
                          <Link
                            to={record.link}
                            className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                          >
                            {record.label}
                          </Link>
                        ) : (
                          <span>{record?.label ?? issue.recordId}</span>
                        )}
                      </Td>
                      <Td>
                        <span className="font-semibold">{label}</span>
                        <span className="block text-xs text-muted-foreground">{help}</span>
                      </Td>
                      <Td className="font-mono text-xs break-all">{legacyValueText(m, issue.legacyValue) ?? "—"}</Td>
                      <Td className="tabular-nums">{date(issue.raisedAt.slice(0, 10))}</Td>
                      <Td>
                        <Badge
                          tone={
                            issue.status === "Open" ? "warning" : issue.status === "Resolved" ? "success" : "neutral"
                          }
                        >
                          {statusLabel(issue.status)}
                        </Badge>
                        {issue.note && issue.status === "Accepted" && (
                          <span className="block text-xs text-muted-foreground">{issue.note}</span>
                        )}
                      </Td>
                      <Td className="text-right">
                        <DropdownMenu>
                          <RowActionsTrigger />
                          <DropdownMenuContent>
                            <DropdownMenuItem
                              disabled={!record?.link}
                              reason={m.noLink}
                              onSelect={() => record?.link && navigate(record.link)}
                            >
                              <Icon name="open_in_new" size="sm" /> {m.openRecord}
                            </DropdownMenuItem>
                            {issue.code === "possible-duplicate" && issue.entity === "person" && (
                              <DropdownMenuItem
                                disabled={issue.status !== "Open"}
                                reason={m.acceptOnlyOpen}
                                onSelect={() => navigate(`/persons/merge?personId=${issue.recordId}`)}
                              >
                                <Icon name="merge" size="sm" /> {m.mergeRecords}
                              </DropdownMenuItem>
                            )}
                            <DropdownMenuItem
                              disabled={issue.status !== "Open"}
                              reason={m.acceptOnlyOpen}
                              onSelect={() => {
                                setBanner(null);
                                setReason("");
                                setPending(issue);
                              }}
                            >
                              <Icon name="done" size="sm" /> {m.accept}
                            </DropdownMenuItem>
                          </DropdownMenuContent>
                        </DropdownMenu>
                      </Td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </DataTable>
          {result.status === "ok" && (
            <KeysetPager
              from={keyset.from}
              shown={result.data.items.length}
              total={first?.total}
              hasPrevious={keyset.hasPrevious}
              hasNext={result.data.next !== null}
              onPrevious={() => keyset.previous(pageSize)}
              onNext={() => {
                if (result.data.next)
                  keyset.next(result.data.next, result.data.items.length, {
                    total: first?.total,
                    counts: first?.counts,
                    statusCounts: first?.statusCounts,
                  });
              }}
              label={lm.pages}
              pageSize={pageSize}
              onPageSize={(size) => go({ pageSize: String(size), page: "" })}
            />
          )}
        </>
      )}
    </DataPage>
  );
}
