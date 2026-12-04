import { useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";

import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  ListError,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
  KeysetPager,
} from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Checkbox } from "@/components/ui/form";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Icon } from "@/components/ui/icon";
import { Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";

import { batchProgress, batchSummary, cursorStack, type CursorStack, type PrebillBatchPage } from "./api";
import { GenerateDialog } from "./generate-dialog";
import { prebillMessages } from "./messages";
import { answerFor, useGet } from "./use-get";

const PAGE_SIZE = 25;

/**
 * Faturamento › Lotes de pré-faturas (docs/specs/prebill-emission.md §3.13; ADR-0047 §14): the User's batches newest first, or
 * everyone's with `prebill-batches.view-all`; tabs Em andamento / Concluídos / Cancelados / Todos with counts; progress or
 * outcome counts per row; keyset pages of 25 (one held); row "Ações" Acompanhar, Ver pré-faturas, Ver pendências.
 */
export function BatchesPage() {
  const navigate = useNavigate();
  const { can } = useAccess();
  const { m, format, date, dateTime, count } = useI18n(prebillMessages);
  const { m: lm } = useI18n(listMessages);
  const [params, setParams] = useSearchParams();
  const tab = params.get("tab") ?? "running";
  const everyone = params.get("everyone") === "true";
  const canRun = can("prebill-batches.run");
  const canViewAll = can("prebill-batches.view-all");
  const allowed = canRun || canViewAll;

  const filterKey = `${tab}|${everyone}`;
  const [cursors, setCursors] = useState<CursorStack>([]);
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setCursors([]);
  }
  const after = cursorStack.current(cursors);
  const path = allowed
    ? `/api/prebill-batches?pageSize=${PAGE_SIZE}&tab=${tab}${everyone ? "&everyone=true" : ""}${after ? `&after=${after}` : ""}`
    : null;
  // Read again when the generate dialog closes: a batch it started changes the tabs' counts.
  const [reload, setReload] = useState(0);
  const result = useGet<PrebillBatchPage>(path, reload);
  const [counts, setCounts] = useState<{ key: string; value: NonNullable<PrebillBatchPage["counts"]> } | null>(null);
  // Only the answer to this request (the previous one stays on screen while it loads, with the other scope's counts).
  const fresh = answerFor(result, path, reload);
  const countsKey = `${everyone}|${reload}`;
  if (fresh?.counts && counts?.key !== countsKey) {
    setCounts({ key: countsKey, value: fresh.counts });
  }
  const shownCounts = counts?.key.startsWith(`${everyone}|`) ? counts.value : null;
  const [generating, setGenerating] = useState(false);

  function go(changes: Record<string, string>) {
    const next = new URLSearchParams(params);
    for (const [k, v] of Object.entries(changes)) {
      if (v) next.set(k, v);
      else next.delete(k);
    }
    setParams(next, { replace: true });
  }

  if (!allowed) {
    return (
      <section className="flex flex-col gap-4">
        <h1 className="text-xl font-semibold">{m.batchesTitle}</h1>
        <EmptyState icon="lock" title={m.batchesNoAccess} />
      </section>
    );
  }

  const tone = (s: ReturnType<typeof batchSummary>) =>
    s === "done" ? "success" : s === "done-with-failures" ? "danger" : s === "canceled" ? "neutral" : "warning";

  return (
    <DataPage aria-labelledby="batches-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="batches-heading" className="text-xl font-semibold">
            {m.batchesTitle}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.batchesIntro}</p>
        </div>
        <DisabledReason reason={canRun ? undefined : m.noRunPermission} data-tour="batches-generate">
          <Button onClick={() => setGenerating(true)}>
            <Icon name="post_add" size="sm" /> {m.generate}
          </Button>
        </DisabledReason>
      </div>

      {canViewAll && (
        <label className="flex items-center gap-2 text-sm" data-tour="batches-everyone">
          <Checkbox checked={everyone} onChange={(e) => go({ everyone: e.target.checked ? "true" : "" })} />
          {m.batchesEveryone}
        </label>
      )}

      <StatusTabs
        value={tab}
        onChange={(t) => go({ tab: t === "running" ? "" : t })}
        tabs={[
          { value: "running", label: m.batchesTabRunning, count: shownCounts?.running },
          { value: "finished", label: m.batchesTabFinished, count: shownCounts?.finished, tone: "success" },
          { value: "canceled", label: m.batchesTabCanceled, count: shownCounts?.canceled, tone: "neutral" },
          { value: "all", label: m.tabAll, count: shownCounts?.all },
        ]}
      />

      {result.status === "error" && (
        <ListError message={m.batchesLoadError} onClear={() => setParams(new URLSearchParams(), { replace: true })} />
      )}
      {result.status === "ok" && result.data.items.length === 0 ? (
        shownCounts && shownCounts.all > 0 ? (
          <EmptyState icon="search_off" title={m.batchesEmptyFiltered} />
        ) : (
          <EmptyState icon="dynamic_feed" title={m.batchesEmptyTitle} body={m.batchesEmptyBody} />
        )
      ) : (
        result.status !== "error" && (
          <DataTable data-tour="batches-list">
            <thead>
              <tr>
                <Th>{m.batchNumber}</Th>
                <Th>{m.period}</Th>
                <Th>{m.batchStarted}</Th>
                <Th>{m.batchResult}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "loading" && <SkeletonRows columns={5} />}
              {result.status === "ok" &&
                result.data.items.map((b) => {
                  const summary = batchSummary(b);
                  const progress = batchProgress(b);
                  return (
                    <tr key={b.id} className="hover:bg-muted" data-testid="batch-row">
                      <Td>
                        <Link
                          to={`/prebill-batches/${b.id}`}
                          className="font-semibold text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                        >
                          {b.number}
                        </Link>
                      </Td>
                      <Td className="text-sm">
                        {b.feesFrom
                          ? format(m.periodFromTo, { from: date(b.feesFrom), to: date(b.feesTo) })
                          : format(m.periodUpTo, { to: date(b.feesTo) })}
                      </Td>
                      <Td className="text-sm">
                        <span className="tabular-nums">{dateTime(b.requestedAt)}</span>
                        <span className="block text-xs text-muted-foreground">{b.requestedBy}</span>
                      </Td>
                      <Td className="text-sm">
                        <Badge tone={tone(summary)}>{m[`summary.${summary}`]}</Badge>
                        {summary === "running" || summary === "preparing" ? (
                          <span className="block text-xs text-muted-foreground">
                            {format(m.progress, { percent: String(progress) })}
                          </span>
                        ) : (
                          <span className="block text-xs text-muted-foreground">
                            {(["Generated", "NothingToBill", "BillingIssues", "Failed"] as const)
                              .filter((o) => (b.outcomes[o] ?? 0) > 0)
                              .map((o) => `${m[`outcome.${o}`]} ${count(b.outcomes[o] ?? 0)}`)
                              .join(" · ")}
                          </span>
                        )}
                      </Td>
                      <Td className="text-right">
                        <DropdownMenu>
                          <RowActionsTrigger />
                          <DropdownMenuContent align="end">
                            <DropdownMenuItem onSelect={() => navigate(`/prebill-batches/${b.id}`)}>
                              <Icon name="visibility" size="sm" /> {m.actionFollow}
                            </DropdownMenuItem>
                            <DropdownMenuItem
                              disabled={!can("prebills.view")}
                              reason={m.noAccess}
                              onSelect={() => navigate(`/prebills?state=All&batchId=${b.id}`)}
                            >
                              <Icon name="receipt_long" size="sm" /> {m.actionBatchPrebills}
                            </DropdownMenuItem>
                            <DropdownMenuItem
                              disabled={!can("billing-issues.view")}
                              reason={m.noIssuesPermission}
                              onSelect={() => navigate(`/billing-issues?state=All&batchId=${b.id}`)}
                            >
                              <Icon name="assignment_late" size="sm" /> {m.actionBatchIssues}
                            </DropdownMenuItem>
                          </DropdownMenuContent>
                        </DropdownMenu>
                      </Td>
                    </tr>
                  );
                })}
            </tbody>
          </DataTable>
        )
      )}

      {result.status === "ok" && (
        <KeysetPager
          label={m.pages}
          from={cursors.length * PAGE_SIZE + 1}
          shown={result.data.items.length}
          total={shownCounts ? shownCounts[tab as keyof typeof shownCounts] : null}
          hasPrevious={cursorStack.hasPrevious(cursors)}
          hasNext={!!result.data.next}
          onPrevious={() => setCursors((c) => cursorStack.previous(c))}
          onNext={() => setCursors((c) => cursorStack.next(c, result.data.next))}
          previousLabel={m.newer}
          nextLabel={m.older}
        />
      )}
      {generating && (
        <GenerateDialog
          open
          onOpenChange={(open) => {
            setGenerating(open);
            if (!open) setReload((n) => n + 1);
          }}
        />
      )}
    </DataPage>
  );
}
