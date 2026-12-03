import { useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { DataPage, DataRegion } from "@/components/list/data-page";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { ExportButton } from "@/components/list/sort-filter";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table } from "@/components/ui/table";
import { useMyProfessional } from "@/features/time-entries/api";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { ExchangeRatesPanel } from "./exchange-rates";
import { useGet } from "./use-get";

import { isOpenPrebill, payorLabel, type Prebill, type PrebillBatch } from "./api";
import { CancelPrebillDialog } from "./cancel-dialog";
import { GenerateDialog } from "./generate-dialog";
import { instructionMessages } from "./instruction-messages";
import { InstructionsPanel } from "./instructions";
import { prebillMessages } from "./messages";
import { HistoryTab, PayorsTab, ProfessionalsTab, SectionsTab } from "./prebill-tabs";
import { reviewMessages } from "./review-messages";
import { reviewedLabel } from "./review";

const TABS = ["matters", "professionals", "payors", "instructions", "history"] as const;
type Tab = (typeof TABS)[number];

/**
 * A Pre-bill, summary first (docs/specs/prebill-review.md §3.15): header with its actions and banners, totals, counts and the top
 * Payors, then the tabs *Casos* (sections, paged and sorted by the server; each opens its own page with its lines),
 * *Profissionais*, *Pagadores* (each Payor's terms and part of each Matter only when opened) and *Histórico*. The page never holds
 * Payors × Matters nor more than one page of anything; every amount is the server's. Amounts only with `billing.view-amounts`.
 */
export function PrebillPage() {
  const { id = "" } = useParams();
  const api = useApiClient();
  const navigate = useNavigate();
  const { can, access } = useAccess();
  const { m, format, date, dateTime, money, locale, count } = useI18n(prebillMessages);
  const { m: r } = useI18n(reviewMessages);
  const { m: im } = useI18n(instructionMessages);
  const [reload, setReload] = useState(0);
  // A Section Reviewer without prebills.view sees the Pre-bills they review (prebill-review §3.2): the server answers 403 otherwise.
  // "Meus casos" counts the User's own sections: their Professional, read once, goes with the summary.
  const myProfessional = useMyProfessional();
  const result = useGet<Prebill>(
    myProfessional === undefined
      ? null
      : `/api/prebills/${id}${myProfessional ? `?reviewer=${myProfessional.id}` : ""}`,
    reload,
    true,
  );
  const prebill = result.status === "ok" ? result.data : null;
  const seesArrangements = can("billing-arrangements.view") || can("billing-arrangements.edit");
  const [search, setSearch] = useSearchParams();
  const tab: Tab = TABS.find((t) => t === search.get("tab")) ?? "matters";
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [dialog, setDialog] = useState<"cancel" | "regenerate" | "retry" | null>(null);
  // One key per page visit: retrying "Cancelar e gerar de novo" never starts two batches.
  const [regenerateKey] = useState(() => crypto.randomUUID());
  const [retry, setRetry] = useState<string | null>(null);

  if (result.status === "error" && result.httpStatus === 403) return <EmptyState icon="lock" title={m.noAccess} />;
  if (result.status === "error") return <EmptyState icon="search_off" title={m.notFound} />;
  if (!prebill) {
    return (
      <Table>
        <tbody>
          <SkeletonRows columns={4} />
        </tbody>
      </Table>
    );
  }

  const canCancel = can("prebills.cancel");
  const canRun = can("prebill-batches.run");
  const inReview = isOpenPrebill(prebill.state);
  const stateLabel =
    reviewedLabel(r, prebill.state) ?? (prebill.state === "Canceled" ? m.stateCanceled : m.stateInReview);
  const counts = prebill.sectionStates;
  const filterSections = (params: Record<string, string>) =>
    setSearch({ tab: "matters", ...params }, { replace: true });
  const amounts = prebill.totals !== null;
  const amount = (value: number | null, currency = prebill.currency) =>
    value === null ? m.hidden : money(value, currency);
  const hours = (minutes: number) => formatDecimalHours(minutes, locale);
  const shared = { prebill, amount, hours, me: myProfessional?.id ?? null };
  const tabLabel: Record<Tab, string> = {
    matters: m.tabMatters,
    professionals: m.tabProfessionals,
    payors: m.tabPayors,
    instructions: im.tab,
    history: m.tabHistory,
  };
  const cancelDisabledReason = !canCancel ? m.noCancelPermission : !inReview ? m.alreadyCanceled : undefined;
  const regenerateReason =
    !canCancel || !canRun
      ? m.regenerateNeeds
      : !inReview
        ? m.alreadyCanceled
        : !prebill.arrangement?.active
          ? m.regenerateNoArrangement
          : undefined;
  // A batch is seen by whoever started it (the Pre-bill's generator) or with prebill-batches.view-all (ADR-0047 §14).
  const seesBatch = prebill.generatedBy === access?.login || can("prebill-batches.view-all");

  async function regenerate(outcome: "ok" | "changed" | "error") {
    setDialog(null);
    if (outcome !== "ok" || !prebill) {
      setBanner({ kind: "error", text: outcome === "changed" ? m.changed : m.actionError });
      setReload((n) => n + 1);
      return;
    }
    setReload((n) => n + 1);
    if (!prebill.arrangement) return; // never reached: the action is disabled without an active arrangement
    const r = await api.post<PrebillBatch>(
      "/api/prebill-batches",
      {
        arrangementIds: [prebill.arrangement.id],
        feesFrom: prebill.feesFrom,
        feesTo: prebill.feesTo,
        itemKinds: ["Fees"],
      },
      { "Idempotency-Key": regenerateKey },
    );
    if (!r.ok) {
      // The Pre-bill is canceled already: say so, and offer to generate again with the same arrangement and period.
      const text = format(m.regenerateFailed, {
        number: String(prebill.number),
        reason: r.status === 409 ? m.inBatch : m.actionError,
      });
      setBanner({ kind: "error", text });
      setRetry(text);
      return;
    }
    navigate(`/prebill-batches/${r.data.id}`, {
      state: {
        started: r.data.number,
        banner: format(m.regenerated, { number: String(prebill.number), batch: String(r.data.number) }),
      },
    });
  }

  return (
    <DataPage aria-labelledby="prebill-heading">
      {/* The summary and the open tab scroll as one region; the tab's pager stays in the footer (one scroll level). */}
      <DataRegion className="flex flex-col gap-5">
        <div className="flex flex-wrap items-start gap-3">
          <div className="mr-auto flex flex-col gap-1">
            <Link to="/prebills" className="text-sm text-[var(--ds-foreground-brand)] hover:underline">
              <Icon name="arrow_back" size="sm" /> {m.title}
            </Link>
            <h1 id="prebill-heading" className="flex items-center gap-3 text-xl font-semibold">
              {format(m.prebillTitle, { number: String(prebill.number) })}
              <Badge
                tone={prebill.state === "InReview" ? "warning" : prebill.state === "Canceled" ? "neutral" : "success"}
                data-testid="prebill-state"
              >
                {stateLabel}
              </Badge>
            </h1>
            <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-sm" data-tour="prebill-header">
              <dt className="text-muted-foreground">{m.client}</dt>
              <dd>{prebill.client ? `${prebill.client.code} · ${prebill.client.name}` : "—"}</dd>
              <dt className="text-muted-foreground">{m.arrangement}</dt>
              <dd>
                {prebill.arrangement ? (
                  seesArrangements ? (
                    <Link
                      to={`/billing-arrangements/${prebill.arrangement.id}`}
                      className="text-[var(--ds-foreground-brand)] hover:underline"
                    >
                      {prebill.arrangement.code} · {prebill.arrangement.name}
                    </Link>
                  ) : (
                    `${prebill.arrangement.code} · ${prebill.arrangement.name}`
                  )
                ) : (
                  "—"
                )}
              </dd>
              <dt className="text-muted-foreground">{m.period}</dt>
              <dd>
                {prebill.feesFrom
                  ? format(m.periodFromTo, { from: date(prebill.feesFrom), to: date(prebill.feesTo) })
                  : format(m.periodUpTo, { to: date(prebill.feesTo) })}
              </dd>
              <dt className="text-muted-foreground">{m.currency}</dt>
              <dd>{prebill.currency}</dd>
            </dl>
            <p className="text-xs text-muted-foreground">
              {format(m.generatedInfo, { date: dateTime(prebill.generatedAt), by: prebill.generatedBy })}
              {prebill.batchId && (
                <>
                  {" · "}
                  {seesBatch ? (
                    <Link
                      to={`/prebill-batches/${prebill.batchId}`}
                      className="text-[var(--ds-foreground-brand)] hover:underline"
                    >
                      {m.actionBatch}
                    </Link>
                  ) : (
                    <span title={m.batchHidden}>
                      {m.actionBatch} ({m.batchHidden})
                    </span>
                  )}
                </>
              )}
            </p>
            {prebill.canceledAt && (
              <p className="text-sm text-muted-foreground">
                {format(m.canceledInfo, {
                  date: dateTime(prebill.canceledAt),
                  by: prebill.canceledBy ?? "",
                  reason: prebill.cancelReason ?? "",
                })}
              </p>
            )}
          </div>
          <span title={cancelDisabledReason}>
            <Button
              variant="outline"
              disabled={!!cancelDisabledReason}
              data-tour="prebill-cancel"
              onClick={() => {
                setBanner(null);
                setDialog("cancel");
              }}
            >
              <Icon name="cancel" size="sm" /> {m.actionCancel}
            </Button>
          </span>
        </div>
        {cancelDisabledReason && (
          <p className="-mt-3 text-right text-xs text-muted-foreground">{cancelDisabledReason}</p>
        )}

        {banner && (
          <p
            role={banner.kind === "error" ? "alert" : "status"}
            className={banner.kind === "error" ? "text-destructive" : "text-success"}
          >
            {banner.text}
            {retry === banner.text && prebill.arrangement && canRun && (
              <Button variant="outline" size="sm" className="ml-3" onClick={() => setDialog("retry")}>
                <Icon name="replay" size="sm" /> {m.retryGenerate}
              </Button>
            )}
          </p>
        )}

        {prebill.valuesChanged && (
          <div
            role="status"
            data-testid="values-changed"
            className="flex flex-wrap items-center gap-3 rounded-sm border border-[var(--ds-border-warning-base)] bg-[var(--ds-background-warning-emphasis)] p-3 text-sm text-[var(--ds-foreground-warning)]"
          >
            <Icon name="warning" />
            <div className="mr-auto">
              <p className="font-semibold">
                {prebill.valuesChangedBy === null
                  ? m.valuesChangedNoAmount
                  : format(m.valuesChanged, { amount: money(prebill.valuesChangedBy, prebill.currency) })}
              </p>
              <p>{m.valuesChangedHelp}</p>
            </div>
            <span title={regenerateReason}>
              <Button variant="outline" disabled={!!regenerateReason} onClick={() => setDialog("regenerate")}>
                <Icon name="refresh" size="sm" /> {m.regenerate}
              </Button>
            </span>
          </div>
        )}

        {!amounts && <p className="text-xs text-muted-foreground">{m.amountsHidden}</p>}
        {prebill.totals && (
          <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4" data-tour="prebill-totals">
            {(
              [
                [m.feesGross, prebill.totals.feesGross],
                [m.discounts, prebill.totals.discounts],
                [m.feesNet, prebill.totals.feesNet],
                [m.total, prebill.totals.total],
              ] as const
            ).map(([label, value]) => (
              <div key={label} className="rounded-sm border p-3">
                <dt className="text-xs text-muted-foreground">{label}</dt>
                <dd className="text-lg font-semibold tabular-nums">{money(value, prebill.currency)}</dd>
              </div>
            ))}
          </dl>
        )}

        {/* Each card is as tall as its own content (items-start): a short card never stretches to the payors list's height. */}
        <div className="flex flex-wrap items-start gap-3">
          {counts && (
            <section
              aria-labelledby="prebill-section-states"
              className="rounded-sm border p-3 text-sm"
              data-tour="prebill-section-states"
              data-testid="prebill-section-states"
            >
              <h2 id="prebill-section-states" className="text-xs font-semibold text-muted-foreground uppercase">
                {r.cardsTitle}
              </h2>
              <ul className="mt-1 flex flex-wrap gap-x-3 gap-y-1">
                {(
                  [
                    ["Pending", counts.pending],
                    ["InReview", counts.inReview],
                    ["Returned", counts.returned],
                    ["Concluded", counts.concluded],
                    ["ConcludedWithRestrictions", counts.concludedWithRestrictions],
                  ] as const
                )
                  .filter(([, n]) => n > 0)
                  .map(([state, n]) => (
                    <li key={state}>
                      <button
                        type="button"
                        className="text-[var(--ds-foreground-brand)] hover:underline"
                        onClick={() => filterSections({ sectionState: state })}
                      >
                        {r[`sectionState.${state}`]} {count(n)}
                      </button>
                    </li>
                  ))}
              </ul>
              {counts.mine > 0 && (
                <button
                  type="button"
                  className="mt-1 block text-[var(--ds-foreground-brand)] hover:underline"
                  data-testid="prebill-mine"
                  data-tour="prebill-mine"
                  onClick={() => filterSections({ reviewer: "me", sectionState: "open" })}
                >
                  {format(r.cardMine, { n: count(counts.mineOpen) })}
                </button>
              )}
              {counts.withoutReviewer > 0 && (
                <button
                  type="button"
                  className="mt-1 block text-[var(--ds-foreground-brand)] hover:underline"
                  onClick={() => filterSections({ reviewer: "none" })}
                >
                  {format(r.cardNone, { n: count(counts.withoutReviewer) })}
                </button>
              )}
            </section>
          )}
          <p className="rounded-sm border p-3 text-sm" data-testid="prebill-counts">
            {format(m.summaryCounts, {
              matters: count(prebill.matters),
              lines: count(prebill.lines),
              hours: hours(prebill.minutes),
            })}
          </p>
          {prebill.topPayors.length > 0 && (
            <section
              aria-labelledby="prebill-top-payors"
              className="min-w-64 flex-1 rounded-sm border p-3 text-sm"
              data-tour="prebill-top-payors"
            >
              <h2 id="prebill-top-payors" className="text-xs font-semibold text-muted-foreground uppercase">
                {amounts ? m.topPayorsTitle : m.firstPayorsTitle}
              </h2>
              <ol className="mt-1 flex flex-col gap-0.5" data-testid="prebill-top-payors">
                {prebill.topPayors.map((p) => (
                  <li key={p.payorId} className="flex gap-3">
                    <span className="mr-auto truncate">{payorLabel(p, (n) => format(m.payorN, { n: String(n) }))}</span>
                    {amounts && <span className="tabular-nums">{amount(p.net)}</span>}
                  </li>
                ))}
              </ol>
              {prebill.payors > prebill.topPayors.length && (
                <button
                  type="button"
                  className="mt-1 text-xs text-[var(--ds-foreground-brand)] hover:underline"
                  onClick={() => setSearch({ tab: "payors" }, { replace: true })}
                >
                  {format(m.morePayors, { n: count(prebill.payors - prebill.topPayors.length) })}
                </button>
              )}
            </section>
          )}
          <ExchangeRatesPanel prebillId={prebill.id} />
        </div>

        {prebill.billingIssueIds.length > 0 && prebill.batchId && (
          <p className="text-sm">
            <Icon name="assignment_late" size="sm" />{" "}
            <Link
              to={`/billing-issues?state=All&batchId=${prebill.batchId}${prebill.arrangement ? `&arrangementId=${prebill.arrangement.id}` : ""}`}
              className="text-[var(--ds-foreground-brand)] hover:underline"
            >
              {m.issuesLink}
            </Link>
          </p>
        )}

        <section className="flex flex-col gap-3" data-tour="prebill-tabs">
          <div className="flex flex-wrap items-end gap-3 border-b">
            <div role="tablist" aria-label={m.tabsLabel} className="mr-auto flex flex-wrap gap-1">
              {TABS.map((t) => (
                <button
                  key={t}
                  type="button"
                  role="tab"
                  id={`prebill-tab-${t}`}
                  aria-selected={tab === t}
                  aria-controls="prebill-tab-panel"
                  tabIndex={tab === t ? 0 : -1}
                  onClick={() => setSearch(t === "matters" ? {} : { tab: t }, { replace: true })}
                  onKeyDown={(e) => {
                    // WAI-ARIA tabs: arrows, Home and End move to a tab and select it; only the selected tab is in the Tab order.
                    const at = TABS.indexOf(t);
                    const to =
                      e.key === "ArrowRight"
                        ? TABS[(at + 1) % TABS.length]
                        : e.key === "ArrowLeft"
                          ? TABS[(at + TABS.length - 1) % TABS.length]
                          : e.key === "Home"
                            ? TABS[0]
                            : e.key === "End"
                              ? TABS[TABS.length - 1]
                              : undefined;
                    if (!to) return;
                    e.preventDefault();
                    setSearch(to === "matters" ? {} : { tab: to }, { replace: true });
                    document.getElementById(`prebill-tab-${to}`)?.focus();
                  }}
                  className={cn(
                    "-mb-px border-b-[3px] px-3 py-2 text-sm hover:bg-muted",
                    tab === t
                      ? "border-primary font-semibold text-foreground"
                      : "border-transparent text-muted-foreground",
                  )}
                >
                  {tabLabel[t]}
                </button>
              ))}
            </div>
            <span data-tour="prebill-export" className="pb-1">
              <ExportButton
                list="prebill-lines"
                query={`prebillId=${prebill.id}`}
                count={prebill.lines}
                label={m.exportLines}
              />
            </span>
          </div>
          <div
            id="prebill-tab-panel"
            role="tabpanel"
            aria-labelledby={`prebill-tab-${tab}`}
            data-tour="prebill-sections"
          >
            {tab === "matters" && <SectionsTab {...shared} />}
            {tab === "professionals" && <ProfessionalsTab {...shared} />}
            {tab === "payors" && <PayorsTab {...shared} />}
            {tab === "instructions" && <InstructionsPanel prebillId={prebill.id} inReview={inReview} />}
            {tab === "history" && <HistoryTab prebill={prebill} version={reload} />}
          </div>
        </section>

        {dialog === "cancel" && (
          <CancelPrebillDialog
            prebill={prebill}
            onClose={() => setDialog(null)}
            onDone={(outcome) => {
              setDialog(null);
              setBanner(
                outcome === "ok"
                  ? { kind: "ok", text: format(m.canceled, { number: String(prebill.number) }) }
                  : { kind: "error", text: outcome === "changed" ? m.changed : m.actionError },
              );
              setReload((n) => n + 1);
            }}
          />
        )}
        {dialog === "retry" && prebill.arrangement && (
          <GenerateDialog
            open
            onOpenChange={(open) => !open && setDialog(null)}
            arrangement={{
              id: prebill.arrangement.id,
              label: `${prebill.arrangement.code} · ${prebill.arrangement.name}`,
            }}
            period={{ from: prebill.feesFrom, to: prebill.feesTo }}
          />
        )}
        {dialog === "regenerate" && (
          <CancelPrebillDialog
            prebill={prebill}
            title={format(m.regenerateTitle, { number: String(prebill.number) })}
            description={m.regenerateBody}
            confirmLabel={m.regenerate}
            initialReason={m.regenerateReason}
            onClose={() => setDialog(null)}
            onDone={(outcome) => void regenerate(outcome)}
          />
        )}
      </DataRegion>
    </DataPage>
  );
}
