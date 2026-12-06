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
import { parseSort, formatSort } from "@/components/list/list-query";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { DateInput } from "@/components/ui/date-input";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Notice } from "@/components/ui/notice";
import { Td, Th } from "@/components/ui/table";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { answerFor, useGet } from "./use-get";

import {
  cursorStack,
  isCancellablePrebill,
  isOpenPrebill,
  type CursorStack,
  type PrebillPage,
  type PrebillRow,
} from "./api";
import { BulkIssue } from "./bulk-issue";
import { CancelPrebillDialog } from "./cancel-dialog";
import { GenerateDialog } from "./generate-dialog";
import { prebillMessages } from "./messages";
import { issueWaitMessages } from "./issue-wait-messages";
import { numberCondition } from "./number-filter";
import { pickers } from "./pickers";
import { reviewMessages } from "./review-messages";
import { prebillTone, reviewedLabel } from "./review";
import { SearchPicker } from "./search-picker";
import { workspaceMessages } from "./workspace-messages";

/** Filters kept in the URL (docs/ux/reference-patterns.md): state tab, Client, arrangement, batch, period end. */
/** Filters kept in the URL: …, the number ("98" or "90-120") and the order (`sort=number` or `-number`; none: newest first). */
const FILTER_KEYS = ["state", "clientId", "arrangementId", "batchId", "feesTo", "number", "sort"] as const;

const PAGE_SIZE = 25;

/**
 * Faturamento › Pré-faturas (docs/specs/prebill-emission.md §3.13): status tabs with counts, filters as chips, keyset pages newest
 * first (one page held, spec §4 Browser), row "Ações" (Abrir, Cancelar with a reason, Ver lote) and the primary "Gerar
 * pré-faturas". Amounts only with `billing.view-amounts` (the API sends null otherwise).
 */
export function PrebillsPage() {
  const navigate = useNavigate();
  const { can, access } = useAccess();
  const { m, format, date, dateTime, money, locale, count } = useI18n(prebillMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: qm, time: qtime } = useI18n(issueWaitMessages);
  const [params, setParams] = useSearchParams();
  const values = Object.fromEntries(FILTER_KEYS.map((k) => [k, params.get(k) ?? ""])) as Record<
    (typeof FILTER_KEYS)[number],
    string
  >;
  const { m: r } = useI18n(reviewMessages);
  const { m: wm, format: wmf, count: wcount } = useI18n(workspaceMessages);
  // A Section Reviewer without prebills.view (or a review Permission) sees only *Minhas revisões* (prebill-review §3.2).
  const canView =
    can("prebills.view") || can("prebills.review-edit") || can("prebills.delegate") || can("prebills.recall");
  const tab = canView ? values.state || "InReview" : "Mine";
  const canCancel = can("prebills.cancel");
  const canRun = can("prebill-batches.run");
  const amounts = can("billing.view-amounts");
  // A batch is seen by whoever started it (who generated its Pre-bills) or with prebill-batches.view-all (ADR-0047 §14).
  const seesBatch = (generatedBy: string) => generatedBy === access?.login || can("prebill-batches.view-all");

  function go(changes: Record<string, string>) {
    const next = new URLSearchParams(params);
    for (const [k, v] of Object.entries(changes)) {
      if (v) next.set(k, v);
      else next.delete(k);
    }
    setParams(next, { replace: true });
  }

  const filterKey = FILTER_KEYS.map((k) => values[k]).join("|");
  const [cursors, setCursors] = useState<CursorStack>([]);
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setCursors([]);
  }
  const [reload, setReload] = useState(0);
  const after = cursorStack.current(cursors);
  // Tabs the API names (prebill-review §3.14, invoices.md §3.4.5); the others are one state, or every one.
  const TAB_PARAMS: Record<string, string> = {
    Mine: "mine-to-review",
    Reviewed: "reviewed",
    Forwarded: "forwarded",
    DraftIssued: "draft-issued",
    Invoiced: "invoiced",
  };
  const tabQuery = (t: string) => (TAB_PARAMS[t] ? { tab: TAB_PARAMS[t] } : { state: t === "All" ? "" : t });
  // The number filter as the list's condition (`f=number:eq:98`), and the order by number when chosen.
  const numberF = numberCondition(values.number) ?? "";
  const sortKeys = parseSort(values.sort).filter((k) => k.field === "number");
  const listExtras = { f: numberF, sort: formatSort(sortKeys) };
  const query = new URLSearchParams(
    Object.entries({
      ...tabQuery(tab),
      clientId: values.clientId,
      arrangementId: values.arrangementId,
      batchId: values.batchId,
      feesTo: values.feesTo,
      ...listExtras,
      pageSize: String(PAGE_SIZE),
      after: after ?? "",
    }).filter(([, v]) => v),
  ).toString();
  const path = `/api/prebills?${query}`;
  const result = useGet<PrebillPage>(path, reload);
  // The Export takes the list's filters (ADR-0048): the same rows, every page, in the worker when large.
  const exportQuery = new URLSearchParams(
    Object.entries({
      state: tab === "InReview" || tab === "Canceled" ? tab : "",
      tab: tab !== "Mine" ? (TAB_PARAMS[tab] ?? "") : "",
      clientId: values.clientId,
      arrangementId: values.arrangementId,
      batchId: values.batchId,
      feesTo: values.feesTo,
      ...listExtras,
    }).filter(([, v]) => v),
  ).toString();
  const clientName = useApi<{ code: string; person: { name: string } }>(
    values.clientId ? `/api/clients/${values.clientId}` : null,
  );
  const arrangementName = useApi<{ code: string; name: string }>(
    values.arrangementId && (can("billing-arrangements.view") || can("billing-arrangements.edit"))
      ? `/api/billing-arrangements/${values.arrangementId}`
      : null,
  );

  // Counts come with the first page only; later pages keep the first page's (spec §3.11).
  const [counts, setCounts] = useState<{ key: string; value: NonNullable<PrebillPage["counts"]> } | null>(null);
  // The counts don't depend on the tab: they stay while the User switches tabs or pages.
  const countsFor = `${values.clientId}|${values.arrangementId}|${values.batchId}|${values.feesTo}|${numberF}`;
  const countsKey = `${countsFor}|${reload}`;
  // Only the answer to this request: the previous one stays on screen while this one loads, and its counts are another filter's.
  const fresh = answerFor(result, path, reload);
  if (fresh?.counts && counts?.key !== countsKey) {
    setCounts({ key: countsKey, value: fresh.counts });
  }
  const shownCounts = counts?.key.startsWith(`${countsFor}|`) ? counts.value : null;
  // The open tab's count: the pager's total, and the Export's size (never on Minhas revisões, which has no Export: its query
  // would not carry the tab).
  const tabTotal = shownCounts
    ? tab === "Mine"
      ? shownCounts.mineToReview
      : tab === "InReview"
        ? shownCounts.inReview
        : tab === "Canceled"
          ? shownCounts.canceled
          : tab === "Reviewed"
            ? shownCounts.reviewed
            : tab === "Forwarded"
              ? shownCounts.forwarded
              : tab === "DraftIssued"
                ? shownCounts.draftIssued
                : tab === "Invoiced"
                  ? shownCounts.invoiced
                  : shownCounts.all
    : null;

  const [generating, setGenerating] = useState(false);
  const [canceling, setCanceling] = useState<PrebillRow | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);

  const stateLabel = (s: PrebillRow["state"]) =>
    reviewedLabel(r, s) ?? (s === "InReview" ? m.stateInReview : m.stateCanceled);
  const period = (row: { feesFrom: string | null; feesTo: string }) =>
    row.feesFrom
      ? format(m.periodFromTo, { from: date(row.feesFrom), to: date(row.feesTo) })
      : format(m.periodUpTo, { to: date(row.feesTo) });
  const amount = (value: number | null, currency: string) => (value === null ? m.hidden : money(value, currency));
  const filtered = !!(values.clientId || values.arrangementId || values.batchId || values.feesTo || numberF);
  const [numberText, setNumberText] = useState(values.number);
  const [numberShownFor, setNumberShownFor] = useState(values.number);
  if (numberShownFor !== values.number) {
    setNumberShownFor(values.number);
    setNumberText(values.number);
  }
  const numberInvalid = numberCondition(numberText) === null;

  const chip = (key: string, label: string, text: string) => (
    <span
      key={key}
      className="inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs"
      data-testid={`prebills-chip-${key}`}
    >
      {label}: {text}
      <button
        type="button"
        aria-label={format(m.removeFilter, { name: label })}
        className="ml-1 rounded-full hover:bg-muted"
        onClick={() => go({ [key]: "" })}
      >
        <Icon name="close" size="sm" />
      </button>
    </span>
  );

  return (
    <DataPage aria-labelledby="prebills-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="prebills-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
        </div>
        {/* Minhas revisões is the User's own working list, not a firm-wide report: no Export there. */}
        {tab !== "Mine" && canView && (
          <span data-tour="prebills-export">
            <ExportButton list="prebills" query={exportQuery} count={tabTotal} />
          </span>
        )}
        <DisabledReason reason={canRun ? undefined : m.noRunPermission} data-tour="prebills-generate">
          <Button
            onClick={() => {
              setBanner(null);
              setGenerating(true);
            }}
          >
            <Icon name="post_add" size="sm" /> {m.generate}
          </Button>
        </DisabledReason>
      </div>
      {!amounts && (
        <Notice icon="visibility_off" data-testid="prebills-amounts-hidden">
          {m.amountsHidden}
        </Notice>
      )}

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}

      {/* One line of filters: every control has its label above and its help behind the (i) next to the label, so they align. */}
      <div className="flex flex-wrap items-start gap-3" data-tour="prebills-filters">
        {!values.clientId && (
          <Field id="prebills-client" label={m.clientFilter} className="w-64">
            <SearchPicker
              id="prebills-client"
              label={m.clientFilter}
              placeholder={lm.nameOrCode}
              {...pickers.clients}
              onPick={(c) => go({ clientId: c.id })}
            />
          </Field>
        )}
        {!values.arrangementId && (can("billing-arrangements.view") || can("billing-arrangements.edit")) && (
          <Field id="prebills-arrangement" label={m.arrangementFilter} className="w-72">
            <SearchPicker
              id="prebills-arrangement"
              label={m.arrangementFilter}
              placeholder={lm.nameOrCode}
              {...pickers.arrangements}
              onPick={(a) => go({ arrangementId: a.id })}
            />
          </Field>
        )}
        <Field
          id="prebills-number-filter"
          label={m.numberFilter}
          help={m.numberFilterHelp}
          quietHelp
          error={numberInvalid ? m.numberFilterInvalid : undefined}
          className="w-36"
        >
          <Input
            inputMode="numeric"
            placeholder="98, 90-120"
            value={numberText}
            onChange={(e) => setNumberText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && numberCondition(numberText) !== null) go({ number: numberText.trim() });
            }}
            onBlur={() => numberCondition(numberText) !== null && go({ number: numberText.trim() })}
            data-testid="prebills-number-filter"
            data-tour="prebills-number-filter"
          />
        </Field>
        <Field id="prebills-fees-to-filter" label={m.feesToFilter} help={m.feesToFilterHelp} quietHelp className="w-44">
          <DateInput value={values.feesTo} onChange={(e) => go({ feesTo: e.target.value })} />
        </Field>
      </div>
      {filtered && (
        <div className="flex flex-wrap gap-2">
          {values.clientId &&
            chip(
              "clientId",
              m.clientFilter,
              clientName.status === "ok" ? `${clientName.data.code} · ${clientName.data.person.name}` : "…",
            )}
          {values.arrangementId &&
            chip(
              "arrangementId",
              m.arrangementFilter,
              arrangementName.status === "ok" ? `${arrangementName.data.code} · ${arrangementName.data.name}` : "…",
            )}
          {values.batchId && (
            <span className="inline-flex items-center gap-2">
              {chip("batchId", m.batchFilter, values.batchId.slice(0, 8))}
              {result.status === "ok" && result.data.items[0] && seesBatch(result.data.items[0].generatedBy) && (
                <Link
                  to={`/prebill-batches/${values.batchId}`}
                  className="text-xs text-[var(--ds-foreground-brand)] hover:underline"
                >
                  {m.actionBatch}
                </Link>
              )}
            </span>
          )}
          {values.feesTo && chip("feesTo", m.feesToFilter, date(values.feesTo))}
          {numberF && chip("number", m.numberFilter, values.number)}
        </div>
      )}

      <StatusTabs
        value={tab}
        onChange={(s) => go({ state: s === "InReview" ? "" : s })}
        tabs={
          canView
            ? [
                { value: "Mine", label: r.tabMine, count: shownCounts?.mineToReview },
                { value: "InReview", label: m.tabInReview, count: shownCounts?.inReview },
                { value: "Reviewed", label: r.tabReviewed, count: shownCounts?.reviewed },
                { value: "Forwarded", label: m.tabForwarded, count: shownCounts?.forwarded },
                { value: "DraftIssued", label: m.tabDraftIssued, count: shownCounts?.draftIssued, tone: "success" },
                { value: "Invoiced", label: m.tabInvoiced, count: shownCounts?.invoiced, tone: "success" },
                { value: "Canceled", label: m.tabCanceled, count: shownCounts?.canceled, tone: "neutral" },
                { value: "All", label: m.tabAll, count: shownCounts?.all },
              ]
            : [{ value: "Mine", label: r.tabMine, count: shownCounts?.mineToReview }]
        }
      />

      {tab === "Forwarded" && shownCounts && (
        <BulkIssue
          forwardedInvoice={shownCounts.forwardedInvoice}
          forwardedDraft={shownCounts.forwardedDraft}
          filter={{
            clientId: values.clientId || undefined,
            arrangementId: values.arrangementId || undefined,
            batchId: values.batchId || undefined,
            feesTo: values.feesTo || undefined,
            f: numberF ? [numberF] : undefined,
          }}
          onChanged={() => setReload((n) => n + 1)}
        />
      )}

      {result.status === "error" && (
        <ListError message={m.loadError} onClear={() => setParams(new URLSearchParams(), { replace: true })} />
      )}
      {result.status === "ok" && result.data.items.length === 0 ? (
        filtered ? (
          <EmptyState icon="search_off" title={m.emptyFiltered} />
        ) : tab === "Mine" ? (
          <EmptyState icon="task_alt" title={r.mineEmpty} body={r.mineEmptyBody} />
        ) : (
          <EmptyState icon="receipt_long" title={m.emptyTitle} body={m.emptyBody} />
        )
      ) : (
        result.status !== "error" && (
          <DataTable data-tour="prebills-list">
            <thead>
              <tr>
                <SortableTh
                  field="number"
                  label={m.number}
                  title={m.numberSortHelp}
                  sort={sortKeys}
                  onSort={(keys) => go({ sort: formatSort(keys.filter((k) => k.field === "number")) })}
                />
                <Th>
                  {m.client} / {m.arrangement}
                </Th>
                <Th>{m.period}</Th>
                <Th className="text-right">{m.matters}</Th>
                <Th className="text-right">{m.hours}</Th>
                {amounts && <Th className="text-right">{m.feesNet}</Th>}
                {amounts && <Th className="text-right">{m.total}</Th>}
                <Th>{m.state}</Th>
                <Th>{m.generated}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "loading" && <SkeletonRows columns={amounts ? 10 : 8} />}
              {result.status === "ok" &&
                result.data.items.map((row) => (
                  <tr key={row.id} className="hover:bg-muted" data-testid="prebill-row">
                    <Td>
                      <Link
                        to={`/prebills/${row.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                      >
                        {row.number}
                      </Link>
                      {tab === "Mine" && isOpenPrebill(row.state) && (row.mineOpen ?? 0) > 0 && (
                        <Link
                          to={`/prebills/${row.id}?seg=mine`}
                          title={wm.reviewMineHelp}
                          className="block text-xs whitespace-nowrap text-[var(--ds-foreground-brand)] hover:underline"
                          data-testid="prebill-review-mine"
                          data-tour="prebills-review-mine"
                        >
                          {row.mineOpen === 1 ? wm.reviewMineOne : wmf(wm.reviewMine, { n: wcount(row.mineOpen ?? 0) })}{" "}
                          ›
                        </Link>
                      )}
                    </Td>
                    <Td>
                      {row.client && (
                        <span className="block">
                          {row.client.code} · {row.client.name}
                        </span>
                      )}
                      {row.arrangement && (
                        <span className="block text-xs text-muted-foreground">
                          {row.arrangement.code} · {row.arrangement.name}
                        </span>
                      )}
                    </Td>
                    <Td className="text-sm">{period(row)}</Td>
                    <Td className="text-right tabular-nums">{count(row.matters)}</Td>
                    <Td className="text-right tabular-nums">{formatDecimalHours(row.minutes, locale)}</Td>
                    {amounts && <Td className="text-right tabular-nums">{amount(row.feesNet, row.currency)}</Td>}
                    {amounts && <Td className="text-right tabular-nums">{amount(row.total, row.currency)}</Td>}
                    <Td>
                      <Badge tone={prebillTone(row.state)}>{stateLabel(row.state)}</Badge>
                      {row.issue && (
                        <span className="block text-xs text-muted-foreground" data-testid="prebill-row-issue">
                          {row.issue.state === "Running"
                            ? qm.running
                            : format(qm.queuedSince, { time: qtime(row.issue.queuedAt) })}
                        </span>
                      )}
                    </Td>
                    <Td className="text-sm">
                      <span className="tabular-nums">{dateTime(row.generatedAt)}</span>
                      <span className="block text-xs text-muted-foreground">{row.generatedBy}</span>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent align="end">
                          <DropdownMenuItem onSelect={() => navigate(`/prebills/${row.id}`)}>
                            <Icon name="open_in_new" size="sm" /> {m.actionOpen}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={!canCancel || !isCancellablePrebill(row.state)}
                            reason={
                              !canCancel
                                ? m.noCancelPermission
                                : row.state === "Canceled"
                                  ? m.alreadyCanceled
                                  : m.cancelDraftsFirst
                            }
                            onSelect={() => {
                              setBanner(null);
                              setCanceling(row);
                            }}
                          >
                            <Icon name="cancel" size="sm" /> {m.actionCancel}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={!row.batchId || !seesBatch(row.generatedBy)}
                            reason={row.batchId ? m.batchHidden : m.noBatch}
                            onSelect={() => row.batchId && navigate(`/prebill-batches/${row.batchId}`)}
                          >
                            <Icon name="dynamic_feed" size="sm" /> {m.actionBatch}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))}
            </tbody>
          </DataTable>
        )
      )}

      {result.status === "ok" && (
        <KeysetPager
          label={m.pages}
          from={cursors.length * PAGE_SIZE + 1}
          shown={result.data.items.length}
          total={tabTotal}
          hasPrevious={cursorStack.hasPrevious(cursors)}
          hasNext={!!result.data.next}
          onPrevious={() => setCursors((c) => cursorStack.previous(c))}
          onNext={() => setCursors((c) => cursorStack.next(c, result.data.next))}
          previousLabel={m.newer}
          nextLabel={m.older}
        />
      )}

      {generating && <GenerateDialog open onOpenChange={setGenerating} />}
      {canceling && (
        <CancelPrebillDialog
          prebill={canceling}
          onClose={() => setCanceling(null)}
          onDone={(outcome) => {
            setCanceling(null);
            setBanner(
              outcome === "ok"
                ? { kind: "ok", text: format(m.canceled, { number: String(canceling.number) }) }
                : { kind: "error", text: outcome === "changed" ? m.changed : m.actionError },
            );
            setReload((n) => n + 1);
          }}
        />
      )}
    </DataPage>
  );
}
