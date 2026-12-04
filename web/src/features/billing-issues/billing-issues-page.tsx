import { useState } from "react";
import { Link, useNavigate } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import {
  EmptyState,
  FilterBar,
  ListError,
  NoAccess,
  ResultCount,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { isForbidden, type FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Dialog } from "@/components/ui/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { ITEM_KINDS } from "@/features/billing-arrangements/api";
import { billingMessages } from "@/features/billing-arrangements/messages";
import { ClientPicker } from "@/features/matters/client-picker";
import { useMatterFilter } from "@/features/time-entries/matter-filter";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";
import { answerFor } from "@/api/answer";

import {
  billingIssueMessages,
  describeCode,
  fixLink,
  type BillingIssue,
  type BillingIssueEvent,
  type BillingIssuePage,
  type BillingIssueState,
} from "./messages";

/** Quick filters kept in the URL besides the advanced conditions. */
const FILTER_KEYS = ["state", "code", "clientId", "arrangementId", "batchId"] as const;

const TONES: Record<BillingIssueState, "warning" | "success" | "neutral"> = {
  Open: "warning",
  Resolved: "success",
  Dismissed: "neutral",
};

/**
 * Faturamento › Pendências de faturamento (docs/specs/billing-arrangements.md §13, §13a): status tabs and type chips with counts,
 * filters (Client, Matter, arrangement, batch and the advanced filter), keyset pages newest first, each row's cause in the
 * User's language with "Onde corrigir", and the row actions Corrigir, Verificar de novo, Descartar (with a reason), Reabrir and
 * Histórico. docs/ux/reference-patterns.md.
 */
export function BillingIssuesPage() {
  const api = useApiClient();
  const navigate = useNavigate();
  const { can } = useAccess();
  const { m, format, date, dateTime, count } = useI18n(billingIssueMessages);
  const { m: bm } = useI18n(billingMessages);
  const { m: lm } = useI18n(listMessages);
  const { params, conditions, go, clearAll, api: listParams } = useListUrl("-openedAt");
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""]));
  const state = values.state === "All" ? "" : values.state || "Open";
  const tab = values.state || "Open";
  const pageSize = 25;

  // Keyset pages, newest first: the cursors of the pages before this one, to go back. A filter change starts again.
  const [cursors, setCursors] = useState<string[]>([]);
  const after = cursors.at(-1);
  const filterKey = `${new URLSearchParams(values)}${listParams}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setCursors([]);
  }
  const [reload, setReload] = useState(0);
  const filters = new URLSearchParams(
    Object.entries({ ...values, state }).filter(([k, v]) => v && k !== "page") as [string, string][],
  ).toString();
  const query = `${filters}${listParams.replace(/&sort=[^&]*/, "")}`;
  const path = `/api/billing-issues?pageSize=${pageSize}${after ? `&after=${after}` : ""}&${query}&r=${reload}`;
  const result = useApi<BillingIssuePage>(path);
  const clientName = useApi<{ code: string; person: { name: string } }>(
    values.clientId ? `/api/clients/${values.clientId}` : null,
  );
  const arrangementName = useApi<{ code: string; name: string }>(
    values.arrangementId ? `/api/billing-arrangements/${values.arrangementId}` : null,
  );
  // The batch filter names the batch by its number, never its id (a batch the User can't open reads "not available").
  const batch = useApi<{ number: number }>(values.batchId ? `/api/prebill-batches/${values.batchId}` : null);

  const canDismiss = can("billing-issues.dismiss");
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [dismissing, setDismissing] = useState<BillingIssue | null>(null);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [history, setHistory] = useState<{ issue: BillingIssue; events: BillingIssueEvent[] | null } | null>(null);
  const { confirm, dialog } = useConfirm();

  const matterField = useMatterFilter("matterId", m.matter, conditions);
  const advanced: FilterField[] = [
    matterField,
    {
      key: "itemKind",
      label: m.itemKind,
      type: "enum",
      options: ITEM_KINDS.map((k) => ({ value: k, label: bm[`kind.${k}`] })),
    },
    { key: "month", label: m.month, type: "date" },
    { key: "openedOn", label: m.openedOn, type: "date" },
    { key: "openedBy", label: m.openedBy, type: "text" },
    { key: "items", label: m.items, type: "number" },
  ];

  const stateLabel: Record<BillingIssueState, string> = {
    Open: m.stateOpen,
    Resolved: m.stateResolved,
    Dismissed: m.stateDismissed,
  };
  const monthText = (iso: string) => `${iso.slice(5, 7)}/${iso.slice(0, 4)}`;
  const describe = (i: BillingIssue) =>
    describeCode(m, i.code, { count: count(i.items), kind: bm[`kind.${i.itemKind}`], month: monthText(i.month) });
  const who = (login: string | null) => (login === "coverage-check" ? m.system : (login ?? ""));

  function failed(r: { ok: false; status: number }) {
    if (r.status === 409) {
      setBanner({ kind: "error", text: m.changed });
      setReload((n) => n + 1);
    } else {
      setBanner({ kind: "error", text: m.actionError });
    }
  }

  async function dismiss() {
    if (!dismissing) return;
    setBusy(true);
    const r = await api
      .post(`/api/billing-issues/${dismissing.id}/dismiss`, { reason: reason.trim() })
      .finally(() => setBusy(false));
    setDismissing(null);
    setReason("");
    if (!r.ok) return failed(r);
    setBanner({ kind: "ok", text: m.dismissed });
    setReload((n) => n + 1);
  }

  async function reopen(issue: BillingIssue) {
    const yes = await confirm({
      title: m.reopenTitle,
      description: m.reopenBody,
      confirmLabel: m.confirmReopen,
      cancelLabel: m.cancel,
    });
    if (!yes) return;
    const r = await api.post(`/api/billing-issues/${issue.id}/reopen`, {});
    if (!r.ok) return failed(r);
    setBanner({ kind: "ok", text: m.reopened });
    setReload((n) => n + 1);
  }

  async function recheck(issue: BillingIssue) {
    const r = await api.post<BillingIssue[]>("/api/billing-issues/recheck", { ids: [issue.id] });
    if (!r.ok) return failed(r);
    const open = r.data.filter((i) => i.state === "Open").length;
    setBanner({ kind: "ok", text: open === 0 ? m.recheckedResolved : format(m.rechecked, { open: count(open) }) });
    setReload((n) => n + 1);
  }

  async function showHistory(issue: BillingIssue) {
    setHistory({ issue, events: null });
    const r = await api.get<BillingIssueEvent[]>(`/api/billing-issues/${issue.id}/history`);
    setHistory({ issue, events: r.ok ? r.data : [] });
  }

  // The API counts only with the first page; later pages keep the first page's tabs, chips and total.
  const [summary, setSummary] = useState<{
    key: string;
    counts: NonNullable<BillingIssuePage["counts"]>;
    codes: NonNullable<BillingIssuePage["codes"]>;
    total: number;
  } | null>(null);
  const summaryKey = `${filterKey}|${reload}`;
  // Only the answer to this request: the previous one stays on screen while this one loads, and its counts are another filter's.
  const fresh = answerFor(result, path);
  if (fresh?.counts && fresh.codes && summary?.key !== summaryKey) {
    setSummary({
      key: summaryKey,
      counts: fresh.counts,
      codes: fresh.codes,
      total: fresh.total ?? 0,
    });
  }
  const shown = summary && summary.key.startsWith(`${filterKey}|`) ? summary : null;
  const counts = shown?.counts;
  const codes = shown?.codes ?? [];
  const total = shown?.total ?? null;
  const chips = [
    ...(values.arrangementId
      ? [
          {
            key: "arrangementId",
            label: m.arrangement,
            chipOnly: true,
            options: [
              {
                value: values.arrangementId,
                label:
                  arrangementName.status === "ok" ? `${arrangementName.data.code} · ${arrangementName.data.name}` : "…",
              },
            ],
          },
        ]
      : []),
    ...(values.batchId
      ? [
          {
            key: "batchId",
            label: m.batch,
            chipOnly: true,
            options: [
              {
                value: values.batchId,
                label:
                  batch.status === "ok"
                    ? String(batch.data.number)
                    : batch.status === "error"
                      ? m.batchUnavailable
                      : "…",
              },
            ],
          },
        ]
      : []),
  ];

  // Without billing-issues.view (a direct link): say so, with nothing to filter, export or switch to (as the arrangements list).
  if (isForbidden(result))
    return (
      <section className="flex flex-col gap-4" aria-labelledby="billing-issues-heading">
        <h1 id="billing-issues-heading" className="text-xl font-semibold">
          {m.title}
        </h1>
        <NoAccess />
      </section>
    );

  return (
    <section className="flex flex-col gap-4" aria-labelledby="billing-issues-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="billing-issues-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
        </div>
        <span data-tour="billing-issues-export">
          <ExportButton list="billing-issues" query={query} count={total} />
        </span>
      </div>

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {codes.length > 0 && (
        <div className="flex flex-col gap-1" data-tour="billing-issues-types">
          <span className="text-xs font-semibold text-muted-foreground uppercase">{m.byType}</span>
          <div className="flex flex-wrap gap-2">
            {codes.map((c) => (
              <button
                key={c.code}
                type="button"
                aria-pressed={values.code === c.code}
                onClick={() => go({ code: values.code === c.code ? "" : c.code })}
                className={`rounded-[var(--ds-radius-pill)] border px-3 py-1 text-sm ${values.code === c.code ? "bg-secondary font-semibold text-secondary-foreground" : "hover:bg-accent"}`}
              >
                {describeCode(m, c.code).label}{" "}
                <span className="text-muted-foreground tabular-nums">{count(c.count)}</span>
              </button>
            ))}
          </div>
        </div>
      )}

      <FilterBar
        values={values}
        onChange={go}
        tour="billing-issues-filters"
        advanced={{ fields: advanced, conditions }}
        filters={chips}
      />

      <div className="flex flex-wrap items-center gap-2">
        {values.clientId ? (
          <span
            className="inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs"
            data-testid="client-chip"
          >
            {m.clientFilter}:{" "}
            {clientName.status === "ok" ? `${clientName.data.code} · ${clientName.data.person.name}` : "…"}
            <button
              type="button"
              aria-label={format(m.removeFilter, { name: m.clientFilter })}
              className="ml-1 rounded-full hover:bg-muted"
              onClick={() => go({ clientId: "" })}
            >
              <Icon name="close" size="sm" />
            </button>
          </span>
        ) : (
          <div className="w-64" data-tour="billing-issues-client">
            <ClientPicker id="billing-issues-client" label={m.clientFilter} onPick={(c) => go({ clientId: c.id })} />
          </div>
        )}
      </div>

      <StatusTabs
        value={tab}
        onChange={(s) => go({ state: s })}
        tabs={[
          { value: "Open", label: m.tabOpen, count: counts?.open },
          { value: "Resolved", label: m.tabResolved, count: counts?.resolved, tone: "success" },
          { value: "Dismissed", label: m.tabDismissed, count: counts?.dismissed, tone: "neutral" },
          { value: "All", label: m.tabAll, count: counts?.all },
        ]}
      />

      {result.status === "error" && <ListError message={m.loadError} onClear={clearAll} />}
      <ResultCount count={total} />
      {result.status === "ok" && result.data.items.length === 0 ? (
        conditions.length > 0 || values.clientId || values.code || values.arrangementId || values.batchId ? (
          <EmptyState icon="search_off" title={m.emptyFiltered} />
        ) : (
          <EmptyState icon="task_alt" title={m.emptyTitle} body={m.emptyBody} />
        )
      ) : (
        result.status !== "error" && (
          <Table data-tour="billing-issues-list">
            <thead>
              <tr>
                <Th>{m.issue}</Th>
                <Th>
                  {m.client} / {m.matter}
                </Th>
                <Th>{m.arrangement}</Th>
                <Th>{m.whereToFix}</Th>
                <Th>{m.openedOn}</Th>
                <Th>{m.state}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "loading" && <SkeletonRows columns={7} />}
              {result.status === "ok" &&
                result.data.items.map((issue) => {
                  const text = describe(issue);
                  const link = fixLink(issue);
                  return (
                    <tr key={issue.id} className="hover:bg-muted" data-testid="billing-issue-row">
                      <Td>
                        <span className="font-semibold">{text.label}</span>
                        <span className="block text-xs text-muted-foreground">{text.help}</span>
                      </Td>
                      <Td>
                        {issue.client && (
                          <span className="block text-xs text-muted-foreground">
                            {issue.client.code} · {issue.client.name}
                          </span>
                        )}
                        {issue.matter && (
                          <Link
                            to={`/matters/${issue.matter.id}`}
                            className="text-[var(--ds-foreground-brand)] hover:underline"
                          >
                            {issue.matter.code} · {issue.matter.title}
                          </Link>
                        )}
                      </Td>
                      <Td>
                        {issue.arrangement ? (
                          <Link
                            to={`/billing-arrangements/${issue.arrangement.id}`}
                            className="text-[var(--ds-foreground-brand)] hover:underline"
                          >
                            {issue.arrangement.code} · {issue.arrangement.name}
                          </Link>
                        ) : (
                          "—"
                        )}
                      </Td>
                      <Td className="text-sm">
                        {link ? (
                          <Link to={link} className="text-[var(--ds-foreground-brand)] hover:underline">
                            {text.fix}
                          </Link>
                        ) : (
                          text.fix
                        )}
                      </Td>
                      <Td className="text-sm">
                        <span className="tabular-nums">{dateTime(issue.openedAt)}</span>
                        <span className="block text-xs text-muted-foreground">{who(issue.openedBy)}</span>
                      </Td>
                      <Td>
                        <Badge tone={TONES[issue.state]}>{stateLabel[issue.state]}</Badge>
                        {issue.closedAt && issue.state !== "Open" && (
                          <span className="block text-xs text-muted-foreground">
                            {format(m.closedInfo, {
                              state: stateLabel[issue.state],
                              by: who(issue.closedBy),
                              date: date(issue.closedAt.slice(0, 10)),
                            })}
                          </span>
                        )}
                        {issue.dismissReason && (
                          <span className="block text-xs text-muted-foreground">
                            {format(m.dismissedReason, { reason: issue.dismissReason })}
                          </span>
                        )}
                      </Td>
                      <Td className="text-right">
                        <DropdownMenu>
                          <RowActionsTrigger />
                          <DropdownMenuContent align="end">
                            <DropdownMenuItem
                              disabled={!link}
                              reason={m.noFixScreen}
                              onSelect={() => link && navigate(link)}
                            >
                              <Icon name="build" size="sm" /> {m.actionFix}
                            </DropdownMenuItem>
                            <DropdownMenuItem
                              disabled={!canDismiss || issue.code !== "not-covered"}
                              reason={canDismiss ? m.onlyNotCovered : m.notPermittedDismiss}
                              onSelect={() => void recheck(issue)}
                            >
                              <Icon name="refresh" size="sm" /> {m.actionRecheck}
                            </DropdownMenuItem>
                            <DropdownMenuItem
                              disabled={!canDismiss || issue.state !== "Open"}
                              reason={canDismiss ? m.onlyOpen : m.notPermittedDismiss}
                              onSelect={() => {
                                setBanner(null);
                                setReason("");
                                setDismissing(issue);
                              }}
                            >
                              <Icon name="do_not_disturb_on" size="sm" /> {m.actionDismiss}
                            </DropdownMenuItem>
                            <DropdownMenuItem
                              disabled={!canDismiss || issue.state !== "Dismissed"}
                              reason={canDismiss ? m.onlyDismissed : m.notPermittedDismiss}
                              onSelect={() => void reopen(issue)}
                            >
                              <Icon name="undo" size="sm" /> {m.actionReopen}
                            </DropdownMenuItem>
                            <DropdownMenuItem onSelect={() => void showHistory(issue)}>
                              <Icon name="history" size="sm" /> {m.actionHistory}
                            </DropdownMenuItem>
                          </DropdownMenuContent>
                        </DropdownMenu>
                      </Td>
                    </tr>
                  );
                })}
            </tbody>
          </Table>
        )
      )}

      {result.status === "ok" && (cursors.length > 0 || result.data.next) && (
        <nav className="flex items-center justify-end gap-2 text-sm" aria-label={m.pages}>
          <Button
            variant="outline"
            size="sm"
            disabled={cursors.length === 0}
            onClick={() => setCursors((c) => c.slice(0, -1))}
          >
            {m.newer}
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={!result.data.next}
            onClick={() => result.data.next && setCursors((c) => [...c, result.data.next!])}
          >
            {m.older}
          </Button>
        </nav>
      )}

      <Dialog
        open={dismissing !== null}
        onOpenChange={(open) => !open && setDismissing(null)}
        title={m.dismissTitle}
        description={m.dismissBody}
        closeLabel={m.close}
        footer={
          <>
            <Button type="button" variant="outline" onClick={() => setDismissing(null)}>
              {m.cancel}
            </Button>
            <Button
              type="submit"
              form="billing-issue-dismiss"
              variant="destructive"
              disabled={busy || reason.trim() === ""}
            >
              {m.confirmDismiss}
            </Button>
          </>
        }
      >
        {dismissing && <p className="text-sm font-semibold">{describe(dismissing).label}</p>}
        <form
          id="billing-issue-dismiss"
          onSubmit={(e) => {
            e.preventDefault();
            void dismiss();
          }}
        >
          <Field id="billing-issue-reason" label={m.reason} help={m.reasonHelp} required>
            <Textarea value={reason} maxLength={500} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
        </form>
      </Dialog>

      <Dialog
        open={history !== null}
        onOpenChange={(open) => !open && setHistory(null)}
        title={m.historyTitle}
        description={history ? describe(history.issue).label : undefined}
        closeLabel={m.close}
      >
        {history?.events === null && <p className="text-sm text-muted-foreground">…</p>}
        {history?.events?.length === 0 && <p className="text-sm text-muted-foreground">{m.historyEmpty}</p>}
        {history?.events && history.events.length > 0 && (
          <ol className="flex flex-col gap-2 text-sm" data-testid="billing-issue-history">
            {history.events.map((e, n) => (
              <li key={n} className="border-l-2 pl-3">
                <span className="font-semibold">{m[`event.${e.kind}`]}</span>{" "}
                <span className="text-muted-foreground">
                  {dateTime(e.at)} · {who(e.by)}
                  {e.items != null && ` · ${format(m.eventItems, { count: count(e.items) })}`}
                </span>
                {e.reason && <span className="block">{e.reason}</span>}
              </li>
            ))}
          </ol>
        )}
      </Dialog>
      {dialog}
    </section>
  );
}
