import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import {
  EmptyState,
  FilterBar,
  ListError,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { parseCondition, type Condition, type FilterField } from "@/components/list/list-query";
import { ExportButton } from "@/components/list/sort-filter";
import { Button } from "@/components/ui/button";
import { useConditionText, useListUrl } from "@/components/list/use-list-url";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { exportTracker } from "./export-tracker";
import {
  isFinal,
  LIST_NAMES,
  listName,
  openDownload,
  problemCode,
  shortDuration,
  type ExportState,
  type ExportView,
} from "./exports";
import { exportMessages } from "./messages";
import { ProgressBar } from "./progress-bar";

type ExportPage = {
  items: ExportView[];
  total: number;
  next: string | null;
  pageSize: number;
  counts: { running: number; ready: number; all: number };
};

/**
 * Minhas exportações (`scope` mine) and Administração › Exportações (`scope` all, `exports.view-all`): the list per
 * docs/ux/reference-patterns.md, with status tabs, a progress bar while an Export runs (read every 3 s while the page is visible)
 * and the row's next steps. The administrators' list is the audit (ADR-0048 §9): it never downloads other Users' files.
 */
export function ExportsList({ scope }: { scope: "mine" | "all" }) {
  const api = useApiClient();
  const { m, format, count, dateTime, date, locale } = useI18n(exportMessages);
  const { params, conditions, go, clearAll, api: listParams } = useListUrl("-requestedAt");
  const tab = params.get("tab") ?? "";
  const pageSize = 25;
  // Keyset pages, newest first (ADR-0048): the cursors of the pages before this one, to go back.
  const [cursors, setCursors] = useState<string[]>([]);
  const after = cursors.at(-1);
  const filterKey = `${scope}|${tab}|${listParams}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setCursors([]);
  }
  const [tick, setTick] = useState(0);
  const base = `scope=${scope}&tab=${tab}&pageSize=${pageSize}${after ? `&after=${after}` : ""}${listParams.replace(/&sort=[^&]*/, "")}`;
  const result = useApi<ExportPage>(`/api/exports?${base}&r=${tick}`);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const { confirm, dialog } = useConfirm();
  const highlighted = params.get("id");

  const anyRunning = result.status === "ok" && result.data.items.some((e) => !isFinal(e.state));
  useEffect(() => {
    if (!anyRunning) return;
    const timer = window.setInterval(() => {
      if (document.visibilityState === "visible") setTick((t) => t + 1);
    }, 3_000);
    return () => window.clearInterval(timer);
  }, [anyRunning]);

  const stateLabel: Record<ExportState, string> = {
    Queued: m.stateQueued,
    Running: m.stateRunning,
    Ready: m.stateReady,
    Failed: m.stateFailed,
    Canceled: m.stateCanceled,
    Expired: m.stateExpired,
  };
  const errorText = (code: string | null) =>
    code && `error.${code}` in m ? m[`error.${code}` as keyof typeof m] : m.actionError;

  async function act(kind: "cancel" | "delete", e: ExportView) {
    const yes = await confirm(
      kind === "delete"
        ? {
            title: m.confirmDeleteTitle,
            description: m.confirmDelete,
            confirmLabel: m.deleteFile,
            cancelLabel: m.keep,
            destructive: true,
          }
        : {
            title: m.confirmCancelTitle,
            description: m.confirmCancel,
            confirmLabel: m.cancel,
            cancelLabel: m.keep,
            destructive: true,
          },
    );
    if (!yes) return;
    const r =
      kind === "cancel" ? await api.post(`/api/exports/${e.id}/cancel`) : await api.del(`/api/exports/${e.id}/file`);
    setBanner(
      r.ok
        ? { kind: "ok", text: kind === "cancel" ? m.canceled : m.deleted }
        : { kind: "error", text: errorText(problemCode(r)) },
    );
    setTick((t) => t + 1);
  }

  async function download(e: ExportView) {
    const r = await api.post<{ url: string }>(`/api/exports/${e.id}/download`);
    if (!r.ok) return setBanner({ kind: "error", text: errorText(problemCode(r)) });
    openDownload(r.data.url);
    setBanner({ kind: "ok", text: m.downloading });
  }

  async function again(e: ExportView) {
    const r = await api.post<ExportView>("/api/exports", {
      list: e.list,
      query: e.query,
      format: e.format,
      filters: e.filters,
    });
    if (!r.ok) return setBanner({ kind: "error", text: errorText(problemCode(r)) });
    if (r.data.state === "Ready") {
      const link = await api.post<{ url: string }>(`/api/exports/${r.data.id}/download`);
      if (link.ok) openDownload(link.data.url);
    } else {
      exportTracker.track(r.data);
    }
    setBanner({ kind: "ok", text: m.started });
    setTick((t) => t + 1);
  }

  /** Why Baixar is disabled, when it is. */
  const cannotDownload = (e: ExportView): string | null =>
    scope === "all"
      ? m.notYours
      : e.state === "Expired"
        ? e.expiresAt
          ? format(m.expiredOn, { date: date(e.expiresAt.slice(0, 10)) })
          : m.notReady
        : e.state === "Ready"
          ? null
          : isFinal(e.state)
            ? m.failedNoFile
            : m.notReady;

  const advanced: FilterField[] = [
    ...(scope === "all" ? [{ key: "requestedBy", label: m.requestedBy, type: "text" as const }] : []),
    {
      key: "list",
      label: m.list,
      type: "enum",
      options: Object.entries(LIST_NAMES).map(([value, names]) => ({ value, label: names[locale] })),
    },
    { key: "fullTaxIds", label: m.fullTaxIds, type: "boolean" },
    { key: "contacts", label: m.contacts, type: "boolean" },
    { key: "rows", label: m.rows, type: "number" },
  ];
  const th = (_field: string, label: string) => <Th>{label}</Th>; // newest first only: the list reads in keyset pages
  const counts = result.status === "ok" ? result.data.counts : undefined;
  const columns = scope === "all" ? 8 : 7;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="exports-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="exports-heading" className="text-xl font-semibold">
            {scope === "all" ? m.allExports : m.myExports}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">
            {scope === "all" ? m.allExportsIntro : m.myExportsIntro}
          </p>
        </div>
        {scope === "all" && (
          <ExportButton
            list="exports"
            query={`tab=${tab}${listParams}`}
            count={result.status === "ok" ? result.data.total : null}
          />
        )}
      </div>
      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}
      <FilterBar
        filters={[]}
        values={{}}
        onChange={go}
        tour="exports-filters"
        advanced={{ fields: advanced, conditions }}
      />
      <StatusTabs
        value={tab}
        onChange={(value) => go({ tab: value, page: "" })}
        tabs={[
          { value: "running", label: m.tabRunning, count: counts?.running },
          { value: "ready", label: m.tabReady, count: counts?.ready, tone: "success" },
          { value: "", label: m.tabAll, count: counts?.all },
        ]}
      />
      {result.status === "error" ? (
        <ListError message={m.loadError} onClear={clearAll} />
      ) : result.status === "ok" && result.data.items.length === 0 ? (
        <EmptyState
          icon="file_download"
          title={scope === "all" || conditions.length || tab ? m.emptyAll : m.emptyTitle}
          body={scope === "mine" ? m.emptyBody : undefined}
        />
      ) : (
        <Table data-tour="exports-list">
          <thead>
            <tr>
              {scope === "all" && th("requestedBy", m.requestedBy)}
              {th("list", m.list)}
              <Th>{m.filters}</Th>
              {th("rows", m.rows)}
              {th("requestedAt", m.requestedAt)}
              {th("state", m.state)}
              <Th>{m.expiresAt}</Th>
              <Th>
                <span className="sr-only">{m.state}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {result.status === "loading" && <SkeletonRows columns={columns} />}
            {result.status === "ok" &&
              result.data.items.map((e) => {
                const why = cannotDownload(e);
                return (
                  <tr key={e.id} className={e.id === highlighted ? "bg-accent" : undefined}>
                    {scope === "all" && <Td>{e.requestedBy}</Td>}
                    <Td>
                      {listName(e, locale)}
                      {e.fullTaxIds && (
                        <Badge tone="warning" className="ml-2">
                          {m.fullTaxIds}
                        </Badge>
                      )}
                      {e.contacts && (
                        <Badge tone="warning" className="ml-2">
                          {m.contacts}
                        </Badge>
                      )}
                    </Td>
                    <Td className="max-w-80 text-xs">
                      <FilterChips e={e} />
                    </Td>
                    <Td className="tabular-nums">{count(e.rowsWritten || e.rowsExpected)}</Td>
                    <Td>{dateTime(e.requestedAt)}</Td>
                    <Td>
                      {isFinal(e.state) ? (
                        <span>
                          {stateLabel[e.state]}
                          {e.state === "Failed" && (
                            <span className="block text-xs text-destructive">{errorText(e.errorCode)}</span>
                          )}
                        </span>
                      ) : (
                        <ProgressBar
                          percent={e.percent ?? 0}
                          label={stateLabel[e.state]}
                          text={`${stateLabel[e.state]} · ${format(m.progress, {
                            percent: e.percent ?? 0,
                            written: count(e.rowsWritten),
                            expected: count(e.rowsExpected),
                          })}${e.secondsLeft != null ? ` · ${format(m.secondsLeft, { time: shortDuration(e.secondsLeft, locale) })}` : ""}`}
                        />
                      )}
                    </Td>
                    <Td>{e.expiresAt && e.state === "Ready" ? dateTime(e.expiresAt) : ""}</Td>
                    <Td>
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent align="end">
                          {scope === "mine" && (
                            <DropdownMenuItem
                              disabled={why !== null}
                              title={why ?? undefined}
                              onSelect={() => void download(e)}
                            >
                              <Icon name="download" size="sm" /> {m.download}
                              {why && <span className="sr-only"> ({why})</span>}
                            </DropdownMenuItem>
                          )}
                          {!isFinal(e.state) && (
                            <DropdownMenuItem onSelect={() => void act("cancel", e)}>
                              <Icon name="cancel" size="sm" /> {m.cancel}
                            </DropdownMenuItem>
                          )}
                          {scope === "mine" && e.state === "Ready" && (
                            <DropdownMenuItem onSelect={() => void act("delete", e)}>
                              <Icon name="delete" size="sm" /> {m.deleteFile}
                            </DropdownMenuItem>
                          )}
                          {scope === "mine" && (
                            <DropdownMenuItem onSelect={() => void again(e)}>
                              <Icon name="replay" size="sm" /> {m.exportAgain}
                            </DropdownMenuItem>
                          )}
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                );
              })}
          </tbody>
        </Table>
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
      {dialog}
    </section>
  );
}

/**
 * An older Export's filters (no `filters` recorded), from its query string: the search, the status tab, each condition and any
 * other parameter, leaving out sort and paging. Field keys stay as the list calls them; the page puts operators in words.
 */
function queryFilters(query: string): {
  search: string | null;
  tab: string | null;
  conditions: Condition[];
  other: [string, string][];
} {
  const params = new URLSearchParams(query);
  const conditions = params.getAll("f").flatMap((raw) => parseCondition(raw) ?? []);
  const other = [...params.entries()].filter(
    ([k, v]) => v !== "" && !["f", "sort", "search", "tab", "page", "pageSize", "after", "r"].includes(k),
  );
  return { search: params.get("search") || null, tab: params.get("tab") || null, conditions, other };
}

/**
 * Filtros: the filters the requester had, as chips in their words ("Situação: Ativo", "Nome contém “silva”"), as the list's
 * own filter bar showed them; "Sem filtros" when none. An Export from before the screen sent them shows its query string read
 * as chips, operators in words and fields as the list names them in its address.
 */
function FilterChips({ e }: { e: ExportView }) {
  const { m } = useI18n(exportMessages);
  const { m: lm } = useI18n(listMessages);
  const { opLabel } = useConditionText([]);
  let chips = e.filters ?? [];
  if (chips.length === 0 && e.query) {
    const q = queryFilters(e.query);
    chips = [
      ...(q.tab ? [q.tab] : []),
      ...(q.search ? [`${lm.search}: “${q.search}”`] : []),
      ...q.conditions.map((c) =>
        `${c.field} ${opLabel({ key: c.field, label: c.field, type: "text" }, c.op)} ${c.value}`.trim(),
      ),
      ...q.other.map(([k, v]) => `${k}: ${v}`),
    ];
  }
  if (chips.length === 0) return <span className="text-muted-foreground">{m.noFilters}</span>;
  return (
    // No aria-label: the column header names the cell, and a label would replace the chips in the row's accessible name.
    <ul className="flex flex-wrap gap-1">
      {chips.map((chip, i) => (
        <li key={i} className="rounded-[var(--ds-radius-pill)] border px-2 py-0.5 break-words">
          {chip}
        </li>
      ))}
    </ul>
  );
}
