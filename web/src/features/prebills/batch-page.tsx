import { useEffect, useState } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";

import {
  batchProgress,
  batchSummary,
  canRerun,
  cursorStack,
  isBatchActive,
  UNIT_OUTCOMES,
  type CursorStack,
  type PrebillBatch,
  type PrebillUnit,
  type PrebillUnitOutcome,
  type PrebillUnitPage,
  withoutReviewerPath,
} from "./api";
import { prebillMessages } from "./messages";
import { useGet } from "./use-get";

const POLL_MS = 5000;
const UNITS_PAGE = 50;

const TONES: Partial<Record<PrebillUnitOutcome, "success" | "warning" | "danger" | "neutral">> = {
  Generated: "success",
  BillingIssues: "warning",
  Failed: "danger",
};

/**
 * A Pre-bill Batch (docs/specs/prebill-emission.md §3.10, §3.13): state, progress, counts per outcome as chips that filter the
 * arrangements below (keyset pages of 50, one held), links to the Pre-bills and Billing Issues, *Cancelar lote* (its owner) and
 * *Reprocessar falhas*. Polls every 5 s while it runs and the tab is visible (spec §4, Browser).
 */
export function BatchPage() {
  const { id = "" } = useParams();
  // A new batch (after "Reprocessar falhas") starts with fresh state: its own banner, filter and pages.
  return <BatchView key={id} id={id} />;
}

function BatchView({ id }: { id: string }) {
  const api = useApiClient();
  const navigate = useNavigate();
  const location = useLocation();
  const { can, access } = useAccess();
  const { m, format, date, dateTime, count } = useI18n(prebillMessages);
  const { confirm, dialog } = useConfirm();
  const arrived = location.state as { started?: number; banner?: string } | null;
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(
    arrived?.banner
      ? { kind: "ok", text: arrived.banner }
      : arrived?.started
        ? { kind: "ok", text: format(m.started, { number: String(arrived.started) }) }
        : null,
  );

  // A poll that fails after the first load keeps the last answer and tries again on the next tick (never "not found").
  const [tick, setTick] = useState(0);
  const batch = useGet<PrebillBatch>(`/api/prebill-batches/${id}`, tick, true);

  const active = batch.status === "ok" && isBatchActive(batch.data.state);
  useEffect(() => {
    if (!active) return;
    const timer = setInterval(() => {
      if (document.visibilityState === "visible") setTick((n) => n + 1);
    }, POLL_MS);
    return () => clearInterval(timer);
  }, [active]);

  const [outcome, setOutcome] = useState<PrebillUnitOutcome | "">("");
  const [cursors, setCursors] = useState<CursorStack>([]);
  const after = cursorStack.current(cursors);
  // The units are read again only when the counts changed (one request per tick at most, not two).
  const countsKey = batch.status === "ok" ? JSON.stringify(batch.data.outcomes) : "";
  const units = useGet<PrebillUnitPage>(
    batch.status === "ok"
      ? `/api/prebill-batches/${id}/units?pageSize=${UNITS_PAGE}${outcome ? `&outcome=${outcome}` : ""}${after ? `&after=${encodeURIComponent(after)}` : ""}`
      : null,
    countsKey,
  );

  if (batch.status === "loading") {
    return (
      <Table>
        <tbody>
          <SkeletonRows columns={4} />
        </tbody>
      </Table>
    );
  }
  if (batch.status === "error") return <EmptyState icon="search_off" title={m.batchNotFound} />;
  const b = batch.data;
  const summary = batchSummary(b);
  const progress = batchProgress(b);
  const canRun = can("prebill-batches.run");
  const owner = access?.login === b.requestedBy;
  const cancelReason = !canRun || !owner ? m.notOwner : !isBatchActive(b.state) ? m.batchEnded : undefined;
  const rerunReason = !canRun
    ? m.noRunPermission
    : isBatchActive(b.state)
      ? m.waitEnd
      : !canRerun(b)
        ? m.nothingToRerun
        : undefined;
  const seesArrangements = can("billing-arrangements.view") || can("billing-arrangements.edit");
  const criterionLabel =
    b.criterion === "Arrangements"
      ? m.criterionArrangements
      : b.criterion === "Clients"
        ? m.criterionClients
        : m.criterionAll;

  async function cancelBatch() {
    const yes = await confirm({
      title: format(m.cancelBatchTitle, { number: String(b.number) }),
      description: m.cancelBatchBody,
      confirmLabel: m.confirmCancelBatch,
      cancelLabel: m.back,
      destructive: true,
    });
    if (!yes) return;
    const r = await api.post<PrebillBatch>(`/api/prebill-batches/${b.id}/cancel`, {});
    setBanner(
      r.ok
        ? { kind: "ok", text: format(m.batchCanceled, { number: String(b.number) }) }
        : { kind: "error", text: r.status === 409 ? m.batchEnded : r.status === 403 ? m.notOwner : m.actionError },
    );
    setTick((n) => n + 1);
  }

  async function rerun() {
    const yes = await confirm({
      title: format(m.rerunTitle, { number: String(b.number) }),
      description: m.rerunBody,
      confirmLabel: m.confirmRerun,
      cancelLabel: m.back,
    });
    if (!yes) return;
    const r = await api.post<PrebillBatch>(`/api/prebill-batches/${b.id}/rerun`, {});
    if (!r.ok) {
      setBanner({ kind: "error", text: r.status === 422 ? m.nothingToRerun : m.actionError });
      return;
    }
    setOutcome("");
    setCursors([]);
    navigate(`/prebill-batches/${r.data.id}`, { state: { started: r.data.number } });
  }

  function filterBy(next: PrebillUnitOutcome | "") {
    setOutcome(next);
    setCursors([]);
  }

  const summaryTone =
    summary === "done"
      ? "success"
      : summary === "done-with-failures"
        ? "danger"
        : summary === "canceled"
          ? "neutral"
          : "warning";

  return (
    <section className="flex flex-col gap-4" aria-labelledby="batch-heading">
      <div className="flex flex-wrap items-start gap-3">
        <div className="mr-auto flex flex-col gap-1">
          <Link to="/prebills" className="text-sm text-[var(--ds-foreground-brand)] hover:underline">
            <Icon name="arrow_back" size="sm" /> {m.title}
          </Link>
          <h1 id="batch-heading" className="flex items-center gap-3 text-xl font-semibold">
            {format(m.batchTitle, { number: String(b.number) })}
            <Badge tone={summaryTone} data-testid="batch-state">
              {m[`summary.${summary}`]}
            </Badge>
          </h1>
          <p className="text-sm text-muted-foreground">
            {b.criterion === "All"
              ? criterionLabel
              : format(m.criterionLine, { criterion: criterionLabel, count: count(b.selection.length) })}
            {" · "}
            {b.feesFrom
              ? format(m.periodFromTo, { from: date(b.feesFrom), to: date(b.feesTo) })
              : format(m.periodUpTo, { to: date(b.feesTo) })}
          </p>
          <p className="text-xs text-muted-foreground">
            {format(m.requestedInfo, { date: dateTime(b.requestedAt), by: b.requestedBy })}
            {b.finishedAt && ` · ${format(m.finishedInfo, { date: dateTime(b.finishedAt) })}`}
          </p>
          {b.parentId && (
            <p className="text-xs">
              {m.successorOf} ·{" "}
              <Link to={`/prebill-batches/${b.parentId}`} className="text-[var(--ds-foreground-brand)] hover:underline">
                {m.seeParent}
              </Link>
            </p>
          )}
        </div>
        <div className="flex flex-wrap gap-2" data-tour="batch-actions">
          <span title={rerunReason}>
            <Button variant="outline" disabled={!!rerunReason} onClick={() => void rerun()}>
              <Icon name="replay" size="sm" /> {m.rerun}
            </Button>
          </span>
          <span title={cancelReason}>
            <Button variant="outline" disabled={!!cancelReason} onClick={() => void cancelBatch()}>
              <Icon name="cancel" size="sm" /> {m.cancelBatch}
            </Button>
          </span>
        </div>
      </div>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}

      <div className="flex flex-col gap-1" data-tour="batch-progress">
        <div
          role="progressbar"
          aria-valuemin={0}
          aria-valuemax={100}
          aria-valuenow={progress}
          aria-label={format(m.progress, { percent: String(progress) })}
          className="h-2 overflow-hidden rounded-full bg-muted"
        >
          <div className="h-full bg-primary transition-[width]" style={{ width: `${progress}%` }} />
        </div>
        <p className="text-xs text-muted-foreground">
          {format(m.progress, { percent: String(progress) })}
          {active && ` · ${m.polling}`}
        </p>
        {batch.stale && (
          <p role="status" className="text-xs text-muted-foreground">
            {m.refreshFailed}
          </p>
        )}
      </div>

      {b.notCoveredIssues > 0 && (
        <p
          role="status"
          className="rounded-sm border border-[var(--ds-border-warning-base)] bg-[var(--ds-background-warning-emphasis)] p-3 text-sm text-[var(--ds-foreground-warning)]"
        >
          {format(m.notCovered, { count: count(b.notCoveredIssues) })}{" "}
          <Link to="/billing-issues?code=not-covered" className="font-semibold underline">
            {m.seeNotCovered}
          </Link>
        </p>
      )}

      {(b.sectionsWithoutReviewer ?? 0) > 0 && (
        <p
          role="status"
          data-tour="batch-without-reviewer"
          className="rounded-sm border border-[var(--ds-border-warning-base)] bg-[var(--ds-background-warning-emphasis)] p-3 text-sm text-[var(--ds-foreground-warning)]"
        >
          {format(m.withoutReviewer, { count: count(b.sectionsWithoutReviewer ?? 0) })}
        </p>
      )}

      <div className="flex flex-wrap gap-3 text-sm">
        <Link to={`/prebills?state=All&batchId=${b.id}`} className="text-[var(--ds-foreground-brand)] hover:underline">
          <Icon name="receipt_long" size="sm" /> {m.viewPrebills}
        </Link>
        {can("billing-issues.view") && (
          <Link
            to={`/billing-issues?state=All&batchId=${b.id}`}
            className="text-[var(--ds-foreground-brand)] hover:underline"
          >
            <Icon name="assignment_late" size="sm" /> {m.viewIssues}
          </Link>
        )}
      </div>

      <div className="flex flex-wrap gap-2" data-tour="batch-outcomes">
        <OutcomeChip label={m.allOutcomes} value={b.units} pressed={outcome === ""} onClick={() => filterBy("")} />
        {UNIT_OUTCOMES.filter((o) => (b.outcomes[o] ?? 0) > 0 || o === outcome).map((o) => (
          <OutcomeChip
            key={o}
            label={m[`outcome.${o}`]}
            value={b.outcomes[o] ?? 0}
            pressed={outcome === o}
            onClick={() => filterBy(outcome === o ? "" : o)}
          />
        ))}
      </div>

      <h2 className="text-base font-semibold">{m.units}</h2>
      {units.status === "ok" && units.data.items.length === 0 ? (
        <EmptyState icon="inbox" title={b.state === "Expanding" ? m.unitsPreparing : m.unitsEmpty} />
      ) : (
        <Table data-tour="batch-units">
          <thead>
            <tr>
              <Th>{m.unitArrangement}</Th>
              <Th>{m.unitOutcome}</Th>
              <Th>{m.unitResult}</Th>
              <Th>{m.unitFinished}</Th>
            </tr>
          </thead>
          <tbody>
            {units.status !== "ok" && <SkeletonRows columns={4} />}
            {units.status === "ok" &&
              units.data.items.map((u) => (
                <UnitRow key={u.id} unit={u} batchId={b.id} seesArrangements={seesArrangements} />
              ))}
          </tbody>
        </Table>
      )}
      {units.status === "ok" && (cursorStack.hasPrevious(cursors) || units.data.next) && (
        <nav className="flex items-center justify-end gap-2 text-sm" aria-label={m.pages}>
          <Button
            variant="outline"
            size="sm"
            disabled={!cursorStack.hasPrevious(cursors)}
            onClick={() => setCursors((c) => cursorStack.previous(c))}
          >
            {m.newer}
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={!units.data.next}
            onClick={() => setCursors((c) => cursorStack.next(c, units.data.next))}
          >
            {m.older}
          </Button>
        </nav>
      )}
      {dialog}
    </section>
  );
}

function OutcomeChip({
  label,
  value,
  pressed,
  onClick,
}: {
  label: string;
  value: number;
  pressed: boolean;
  onClick: () => void;
}) {
  const { count } = useI18n(prebillMessages);
  return (
    <button
      type="button"
      aria-pressed={pressed}
      onClick={onClick}
      className={`rounded-[var(--ds-radius-pill)] border px-3 py-1 text-sm ${pressed ? "bg-secondary font-semibold text-secondary-foreground" : "hover:bg-accent"}`}
    >
      {label} <span className="text-muted-foreground tabular-nums">{count(value)}</span>
    </button>
  );
}

function UnitRow({
  unit,
  batchId,
  seesArrangements,
}: {
  unit: PrebillUnit;
  batchId: string;
  seesArrangements: boolean;
}) {
  const { m, format, dateTime, count } = useI18n(prebillMessages);
  const link = "text-[var(--ds-foreground-brand)] hover:underline";
  return (
    <tr data-testid="batch-unit">
      <Td>
        {unit.arrangement ? (
          seesArrangements ? (
            <Link to={`/billing-arrangements/${unit.arrangement.id}`} className={link}>
              {unit.arrangement.code} · {unit.arrangement.name}
            </Link>
          ) : (
            `${unit.arrangement.code} · ${unit.arrangement.name}`
          )
        ) : (
          "—"
        )}
      </Td>
      <Td>
        <Badge tone={TONES[unit.outcome] ?? "neutral"}>{m[`outcome.${unit.outcome}`]}</Badge>
      </Td>
      <Td className="text-sm">
        {unit.prebillId && (
          <Link to={`/prebills/${unit.prebillId}`} className={link}>
            {format(m.prebillLink, { number: String(unit.prebillNumber ?? "") })}
          </Link>
        )}
        {unit.issues > 0 && (
          <Link
            to={`/billing-issues?state=All&batchId=${batchId}${unit.arrangement ? `&arrangementId=${unit.arrangement.id}` : ""}`}
            className={`${link} block`}
          >
            {format(m.unitIssues, { count: count(unit.issues) })}
          </Link>
        )}
        {(unit.sectionsWithoutReviewer ?? 0) > 0 && unit.prebillId && (
          <Link
            to={withoutReviewerPath(unit.prebillId)}
            className={`${link} block`}
            data-testid="unit-without-reviewer"
          >
            {format(m.unitWithoutReviewer, { count: count(unit.sectionsWithoutReviewer ?? 0) })}
          </Link>
        )}
        {unit.otherBatchId && (
          <Link to={`/prebill-batches/${unit.otherBatchId}`} className={`${link} block`}>
            {m.seeBatch}
          </Link>
        )}
        {unit.outcome === "Failed" && unit.errorCode && (
          <span className="block text-xs text-muted-foreground">{format(m.unitError, { code: unit.errorCode })}</span>
        )}
        {unit.note === "no-charge" && <span className="block text-xs text-muted-foreground">{m.unitNoCharge}</span>}
        {unit.note === "billing-stopped" && (
          <span className="block text-xs text-muted-foreground">{m.unitBillingStopped}</span>
        )}
      </Td>
      <Td className="text-sm tabular-nums">{unit.finishedAt ? dateTime(unit.finishedAt) : "—"}</Td>
    </tr>
  );
}
