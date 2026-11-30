import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import {
  EmptyState,
  FilterBar,
  ListError,
  Pagination,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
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
  page: number;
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
  const {
    params,
    sort,
    conditions,
    go,
    setSort,
    isDefaultSort,
    clearAll,
    api: listParams,
  } = useListUrl("-requestedAt");
  const tab = params.get("tab") ?? "";
  const page = Number(params.get("page") ?? "1");
  const pageSize = Number(params.get("pageSize") ?? "25");
  const [tick, setTick] = useState(0);
  const base = `scope=${scope}&tab=${tab}&page=${page}&pageSize=${pageSize}${listParams}`;
  const result = useApi<ExportPage>(`/api/exports?${base}&r=${tick}`);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [confirm, setConfirm] = useState<{ kind: "cancel" | "delete"; e: ExportView } | null>(null);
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
      background: e.mode === "Background",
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
    { key: "rows", label: m.rows, type: "number" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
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
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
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
                    </Td>
                    <Td className="max-w-64 truncate text-xs text-muted-foreground" title={e.query}>
                      {e.query ? decodeURIComponent(e.query.replace(/\+/g, " ")) : m.noFilters}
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
                            <DropdownMenuItem onSelect={() => setConfirm({ kind: "cancel", e })}>
                              <Icon name="cancel" size="sm" /> {m.cancel}
                            </DropdownMenuItem>
                          )}
                          {scope === "mine" && e.state === "Ready" && (
                            <DropdownMenuItem onSelect={() => setConfirm({ kind: "delete", e })}>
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
      {result.status === "ok" && result.data.total > pageSize && (
        <Pagination page={page} pageSize={pageSize} total={result.data.total} onChange={go} />
      )}
      <ConfirmDialog
        open={confirm !== null}
        onOpenChange={(open) => !open && setConfirm(null)}
        title={confirm?.kind === "delete" ? m.confirmDeleteTitle : m.confirmCancelTitle}
        confirmLabel={confirm?.kind === "delete" ? m.deleteFile : m.cancel}
        cancelLabel={m.keep}
        destructive
        onConfirm={() => confirm && void act(confirm.kind, confirm.e)}
      >
        {confirm?.kind === "delete" ? m.confirmDelete : m.confirmCancel}
      </ConfirmDialog>
    </section>
  );
}
