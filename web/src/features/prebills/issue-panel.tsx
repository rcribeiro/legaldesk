import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";

import { useApiClient, type ApiResult } from "@/api/http";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { DateInput } from "@/components/ui/date-input";
import { Dialog } from "@/components/ui/dialog";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { ActionDialog } from "@/features/draft-invoices/action-dialog";
import { documentNumber } from "@/features/draft-invoices/api";
import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { entryLabel } from "@/features/reference-lists/reference-lists";
import { useI18n } from "@/i18n/i18n";

import type { PrebillState } from "./api";
import { SeriesGapNote } from "./billing-office";
import { useOfficeLabel, type IssueOffice } from "./office";
import { officeMessages } from "./office-messages";
import { issueMessages, problemText } from "./issue-messages";
import { issueWait, type IssueWait, type WorkerSeen } from "./issue-wait";
import { issueWaitMessages } from "./issue-wait-messages";
import { IssueWaitNote } from "./issue-wait-note";
import { useGet } from "./use-get";

const INSTRUCTION_MAX = 2000;

type IssueView = {
  prebillId: string;
  state: PrebillState;
  version: number;
  forwardedBy: string | null;
  forwardedAt: string | null;
  adjustInstruction: string | null;
  adjustedBy: string | null;
  adjustedAt: string | null;
  lastIssue: {
    requestId: string;
    requestState: string;
    outcome: string;
    code: string | null;
    requestedAt: string;
  } | null;
  /** While its last issue waits or runs: when a worker last visited the queue (the server's clock). */
  worker?: WorkerSeen | null;
  drafts: { id: string; number: number; prefix: string | null; state: string; payorName: string | null }[];
  /** Its Invoices (invoices.md §3.4.4), each linked to its page (§3.4.5). */
  invoices: { id: string; number: number; prefix: string | null; state: string; payorName: string | null }[];
  /** Its billing offices and their series (invoices.md §3.3), while it can be forwarded or issued. */
  offices?: IssueOffice[];
};

/** What an issue makes: Draft Invoices from *Encaminhada para minuta*, Invoices from *Encaminhada para faturar*. */
type IssueDocument = "Draft" | "Invoice";

type RequestView = {
  id: string;
  document: IssueDocument;
  state: "Queued" | "Running" | "Done" | "Ended";
  createdAt: string;
  worker?: WorkerSeen | null;
  units: {
    outcome: "Pending" | "Issued" | "Refused";
    code: string | null;
    firstNumber: number | null;
    /** Null when the drafts took numbers of more than one office's series. */
    lastNumber: number | null;
  }[];
};

type Preview = {
  document?: IssueDocument;
  issueDate: string;
  version: number;
  series: { prefix: string | null; firstNumber: number } | null;
  /** Every office's draft series the Payors take; more than one when a Payor has its own billing office. */
  allSeries?: { officeId: string; office: EntryRef | null }[];
  /** The billing offices with no active series for the document (the no-series problem). */
  missingSeries?: EntryRef[];
  documents: number;
  payors: {
    position: number;
    name: string | null;
    currency: string;
    net: number | null;
    payorCurrency: string | null;
    netPayorCurrency: number | null;
    dueDate: string;
    termsOrigin: "Payor" | "Arrangement" | "Default";
    termsSummary: string | null;
    defaultDays: number | null;
    hasAddress: boolean;
    officeId?: string | null;
    office?: EntryRef | null;
    number?: number | null;
    prefix?: string | null;
  }[];
  rates: { from: string; to: string; rate: number | null; rateDate: string; ageDays: number }[];
  rateAgeWarningDays: number;
  oldRate: boolean;
  problems: string[];
};

/** Shown from *Revisada* on: the review is done and the Pre-bill heads to its Draft Invoices or Invoices. */
const SHOWN: PrebillState[] = [
  "Reviewed",
  "ReviewedWithRestrictions",
  "ForwardedDraft",
  "ForwardedInvoice",
  "Issuing",
  "DraftIssued",
  "Invoiced",
  "Adjusting",
];

/**
 * The Pre-bill's way to its documents (docs/specs/invoices.md §3.4.2, §3.4.4), one bar under the header: *Encaminhar para minuta* or
 * *para faturar*, *Recolher*, *Retornar à revisão*, *Emitir minutas* or *Emitir faturas* (a dialog with the job's own numbers and due
 * dates) and *Cancelar minutas e ajustar*, each saying why when disabled, and the documents issued. `onChanged` reloads the page after
 * every act.
 */
export function IssuePanel({
  prebill,
  version,
  onChanged,
}: {
  prebill: { id: string; number: number; state: PrebillState };
  version: unknown;
  onChanged: () => void;
}) {
  const api = useApiClient();
  const { can } = useAccess();
  const { m, format, dateTime } = useI18n(issueMessages);
  const { m: wm, time } = useI18n(issueWaitMessages);
  const { m: om } = useI18n(officeMessages);
  const officeLabel = useOfficeLabel();
  const shown = SHOWN.includes(prebill.state);
  const view = useGet<IssueView>(shown ? `/api/prebills/${prebill.id}/issue` : null, version);
  const [dialog, setDialog] = useState<"recall" | "cancel" | "issue" | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [job, setJob] = useState<string | null>(null);
  // The followed request as last read: queued (since when, and whether a worker visits the queue) or running (eyeball 2026-12-05).
  const [live, setLive] = useState<{ id: string; wait: IssueWait | null } | null>(null);
  const [busy, setBusy] = useState(false);
  const changed = useRef(onChanged);
  useEffect(() => {
    changed.current = onChanged;
  });

  // The issue job: poll its request until every unit ran (a few seconds for one Pre-bill); after a reload, the Pre-bill's running one.
  const last = view.status === "ok" ? view.data.lastIssue : null;
  const lastPending =
    !!last && last.outcome === "Pending" && (last.requestState === "Queued" || last.requestState === "Running");
  const following = job ?? (lastPending ? last.requestId : null);
  useEffect(() => {
    if (!following) return;
    let stop = false;
    let failures = 0;
    const tick = async () => {
      const r = await api.get<RequestView>(`/api/invoice-jobs/${following}?worker=true`);
      if (stop) return;
      if (r.ok) setLive({ id: following, wait: issueWait(r.data.state, r.data.createdAt, r.data.worker) });
      // Someone else's request the User may not read: stop following; the page shows *Emitindo* until it is reloaded.
      if (!r.ok && r.status === 404) return;
      // The server failing 5 times running: stop following and say so (the issue goes on in the background).
      failures = r.ok ? 0 : failures + 1;
      if (failures >= 5) {
        setJob(null);
        setBanner({ kind: "error", text: m.followLost });
        return;
      }
      if (r.ok && (r.data.state === "Done" || r.data.state === "Ended")) {
        const unit = r.data.units[0];
        const invoices = r.data.document === "Invoice";
        setJob(null);
        setBanner(
          unit?.outcome === "Issued"
            ? {
                kind: "ok",
                text:
                  unit.lastNumber === null
                    ? invoices
                      ? m.issuedInvoicesOkOffices
                      : m.issuedOkOffices
                    : format(invoices ? m.issuedInvoicesOk : m.issuedOk, {
                        numbers:
                          unit.firstNumber === unit.lastNumber
                            ? String(unit.firstNumber)
                            : `${unit.firstNumber}–${unit.lastNumber}`,
                      }),
              }
            : {
                kind: "error",
                text: format(invoices ? m.issueInvoicesRefused : m.issueRefused, {
                  reason: problemText(m, unit?.code, format),
                }),
              },
        );
        changed.current();
        return;
      }
      setTimeout(() => void tick(), 1500);
    };
    void tick();
    return () => {
      stop = true;
    };
  }, [following, api, format, m]);

  if (!shown || view.status !== "ok") return null;
  const v = view.data;
  // What the page says about the issue that hasn't ended: the followed request as last read, else the view's last issue.
  const wait =
    live && live.id === following
      ? live.wait
      : lastPending && last
        ? issueWait(last.requestState, last.requestedAt, v.worker)
        : null;
  const pendingReason = !wait
    ? undefined
    : wait.status === "running"
      ? wm.pendingRunning
      : format(wm.pendingQueued, { time: time(wait.since) });
  const state = v.state;
  const refusal = (r: ApiResult<unknown>, ok: string) =>
    r.ok
      ? { kind: "ok" as const, text: ok }
      : { kind: "error" as const, text: problemText(m, r.code ?? (r.status === 409 ? "stale" : undefined), format) };
  const done = (ok: string) => (r: ApiResult<unknown>) => {
    setDialog(null);
    setBanner(refusal(r, ok));
    onChanged();
  };

  async function post(path: string, ok: string, body: Record<string, unknown> = {}) {
    setBusy(true);
    const r = await api.post(path, { version: v.version, ...body }).finally(() => setBusy(false));
    done(ok)(r);
  }

  const canForward = can("prebills.forward");
  const canRecall = can("prebills.recall");
  const canReturn = can("prebills.review-edit");
  const canIssue = can("draft-invoices.issue");
  const canIssueInvoices = can("invoices.issue");
  const canCancel = can("draft-invoices.cancel");
  const reviewed = state === "Reviewed" || state === "ReviewedWithRestrictions";
  // An office of its Payors with no active series for a document: said before the click (invoices.md §3.4.5 "Known refusals"). While
  // reviewed, for both documents (forwarding still works: the series can be created before the issue); once forwarded, for its document,
  // and the issue is disabled until the series exists.
  const offices = v.offices ?? [];
  const forwardedDocument: IssueDocument | null =
    state === "ForwardedDraft" ? "Draft" : state === "ForwardedInvoice" ? "Invoice" : null;
  const gaps = (reviewed ? (["Draft", "Invoice"] as const) : forwardedDocument ? [forwardedDocument] : []).flatMap(
    (document) =>
      offices.filter((o) => !(document === "Draft" ? o.draftSeries : o.invoiceSeries)).map((o) => ({ ...o, document })),
  );
  const issueGap = forwardedDocument ? gaps[0] : undefined;
  const issueBlocked = issueGap
    ? format(om.noSeriesIssue, { office: officeLabel(issueGap.office), document: om[`document.${issueGap.document}`] })
    : undefined;

  return (
    <section
      aria-label={m.panelLabel}
      className="flex shrink-0 flex-col gap-1 border-b py-2 text-sm"
      data-tour="prebill-issue"
      data-testid="prebill-issue"
    >
      {state === "Adjusting" && v.adjustInstruction && (
        <p
          role="note"
          className="rounded-sm bg-[var(--ds-background-warning-emphasis)] px-2 py-1 text-[var(--ds-foreground-warning)]"
        >
          {format(m.adjusting, { instruction: v.adjustInstruction })}{" "}
          {v.adjustedBy && v.adjustedAt && format(m.adjustingBy, { by: v.adjustedBy, at: dateTime(v.adjustedAt) })}
        </p>
      )}
      {(state === "ForwardedDraft" || state === "ForwardedInvoice") && v.forwardedBy && v.forwardedAt && (
        <p className="text-xs text-muted-foreground">
          {format(m.forwardedBy, { by: v.forwardedBy, at: dateTime(v.forwardedAt) })}
        </p>
      )}
      <div className="flex flex-wrap items-center gap-2">
        {reviewed && (
          <>
            <span title={canForward ? m.forwardHelp : m.noPermissionForward}>
              <Button
                size="sm"
                disabled={!canForward || busy}
                onClick={() => void post(`/api/prebills/${v.prebillId}/forward`, m.forwarded, { document: "draft" })}
                data-testid="prebill-forward"
              >
                <Icon name="forward" size="sm" /> {m.forward}
              </Button>
            </span>
            <span title={canForward ? m.forwardInvoiceHelp : m.noPermissionForward}>
              <Button
                size="sm"
                variant="outline"
                disabled={!canForward || busy}
                onClick={() =>
                  void post(`/api/prebills/${v.prebillId}/forward`, m.forwardedInvoice, { document: "invoice" })
                }
                data-testid="prebill-forward-invoice"
                data-tour="prebill-forward-invoice"
              >
                <Icon name="receipt_long" size="sm" /> {m.forwardInvoice}
              </Button>
            </span>
          </>
        )}
        {(state === "ForwardedDraft" || state === "ForwardedInvoice") && (
          <>
            {state === "ForwardedDraft" ? (
              <DisabledReason reason={canIssue ? (pendingReason ?? issueBlocked) : m.noPermissionIssue}>
                <Button
                  size="sm"
                  title={m.issueHelp}
                  disabled={!!job}
                  onClick={() => setDialog("issue")}
                  data-testid="prebill-issue-open"
                >
                  <Icon name="request_page" size="sm" /> {m.issue}
                </Button>
              </DisabledReason>
            ) : (
              <DisabledReason
                reason={canIssueInvoices ? (pendingReason ?? issueBlocked) : m.noPermissionIssueInvoices}
                data-tour="prebill-issue-invoices"
              >
                <Button
                  size="sm"
                  title={m.issueInvoicesHelp}
                  disabled={!!job}
                  onClick={() => setDialog("issue")}
                  data-testid="prebill-issue-invoices-open"
                >
                  <Icon name="receipt_long" size="sm" /> {m.issueInvoices}
                </Button>
              </DisabledReason>
            )}
            <span title={canRecall ? undefined : m.noPermissionRecall}>
              <Button
                size="sm"
                variant="outline"
                disabled={!canRecall || !!job}
                onClick={() => setDialog("recall")}
                data-testid="prebill-recall"
              >
                <Icon name="undo" size="sm" /> {m.recall}
              </Button>
            </span>
          </>
        )}
        {state === "Adjusting" && (
          <span title={canReturn ? m.returnHelp : m.noPermissionReturn}>
            <Button
              size="sm"
              disabled={!canReturn || busy}
              onClick={() => void post(`/api/prebills/${v.prebillId}/return-to-review`, m.returned)}
              data-testid="prebill-return"
            >
              <Icon name="rate_review" size="sm" /> {m.returnToReview}
            </Button>
          </span>
        )}
        {state === "DraftIssued" && (
          <span title={canCancel ? undefined : m.noPermissionCancel}>
            <Button
              size="sm"
              variant="outline"
              disabled={!canCancel}
              onClick={() => setDialog("cancel")}
              data-testid="prebill-cancel-drafts"
            >
              <Icon name="cancel" size="sm" /> {m.cancelDrafts}
            </Button>
          </span>
        )}
        {wait ? (
          <IssueWaitNote wait={wait} testId="prebill-issue-wait" />
        ) : (
          state === "Issuing" && (
            <span role="status" className="text-muted-foreground">
              {m.issuingAny}
            </span>
          )
        )}
        {v.drafts.length > 0 && (
          <span className="flex flex-wrap items-center gap-2" data-testid="prebill-drafts">
            <span className="text-muted-foreground">{m.documents}:</span>
            {v.drafts.map((d) => (
              <Link
                key={d.id}
                to={`/draft-invoices/${d.id}`}
                className="text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                title={d.payorName ?? undefined}
              >
                {documentNumber(d)}
              </Link>
            ))}
          </span>
        )}
        {v.invoices.length > 0 && (
          <span className="flex flex-wrap items-center gap-2" data-testid="prebill-invoices">
            <span className="text-muted-foreground">{m.invoices}:</span>
            {v.invoices.map((d) => (
              <Link
                key={d.id}
                to={`/invoices/${d.id}`}
                className="text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                title={d.payorName ?? undefined}
              >
                {documentNumber(d)}
              </Link>
            ))}
          </span>
        )}
      </div>
      {!canForward && reviewed && <p className="text-xs text-muted-foreground">{m.noPermissionForward}.</p>}
      {gaps.length > 0 && (
        <p
          role="note"
          className="rounded-sm bg-[var(--ds-background-warning-emphasis)] px-2 py-1 text-[var(--ds-foreground-warning)]"
          data-testid="prebill-series-gaps"
          data-tour="prebill-series-gaps"
        >
          {gaps.map((g) => (
            <SeriesGapNote
              key={`${g.officeId}-${g.document}`}
              office={g.office}
              officeId={g.officeId}
              document={g.document}
            />
          ))}
        </p>
      )}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}

      {dialog === "recall" && (
        <ActionDialog
          title={format(m.recallTitle, { number: String(prebill.number) })}
          description={m.recallBody}
          fields={[
            { key: "instruction", label: m.instruction, help: m.instructionHelp, required: true, max: INSTRUCTION_MAX },
          ]}
          confirmLabel={m.recall}
          closeLabel={m.close}
          backLabel={m.back}
          path={`/api/prebills/${v.prebillId}/recall`}
          version={v.version}
          onClose={() => setDialog(null)}
          onDone={done(m.recalled)}
        />
      )}
      {dialog === "cancel" && (
        <ActionDialog
          title={format(m.cancelDraftsTitle, { number: String(prebill.number) })}
          description={m.cancelDraftsBody}
          fields={[
            { key: "instruction", label: m.instruction, help: m.instructionHelp, required: true, max: INSTRUCTION_MAX },
          ]}
          confirmLabel={m.cancelDrafts}
          closeLabel={m.close}
          backLabel={m.back}
          destructive
          path={`/api/prebills/${v.prebillId}/draft-invoices/cancel`}
          version={v.version}
          tour="prebill-cancel-drafts-dialog"
          onClose={() => setDialog(null)}
          onDone={done(m.canceledDrafts)}
        />
      )}
      {dialog === "issue" && (
        <IssueDialog
          prebill={prebill}
          document={state === "ForwardedInvoice" ? "Invoice" : "Draft"}
          onClose={() => setDialog(null)}
          onQueued={(jobId) => {
            setDialog(null);
            setBanner(null);
            setJob(jobId);
          }}
          onRefused={(r) => {
            setDialog(null);
            setBanner(refusal(r, ""));
            onChanged();
          }}
        />
      )}
    </section>
  );
}

/**
 * *Emitir minutas* or *Emitir faturas* (docs/specs/invoices.md §3.4 "The issue dialog"): the numbers the job will write (per Payor the
 * net, due date and where its terms came from, the first number of the series, the rates kept and their age) and the problems that
 * would refuse it. A due date may be changed (never before today, the issue date).
 */
function IssueDialog({
  prebill,
  document,
  onClose,
  onQueued,
  onRefused,
}: {
  prebill: { id: string; number: number };
  document: IssueDocument;
  onClose: () => void;
  onQueued: (jobId: string) => void;
  onRefused: (r: ApiResult<unknown>) => void;
}) {
  const api = useApiClient();
  const { m, format, date, money, number, count, locale } = useI18n(issueMessages);
  const { m: om } = useI18n(officeMessages);
  const officeLabel = useOfficeLabel();
  const [preview, setPreview] = useState<Preview | null>(null);
  const [due, setDue] = useState<Record<number, string>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let stop = false;
    void api.post<Preview>(`/api/prebills/${prebill.id}/issue/preview`, {}).then((r) => {
      if (stop) return;
      if (r.ok) setPreview(r.data);
      else setError(m.actionError);
    });
    return () => {
      stop = true;
    };
  }, [api, prebill.id, m.actionError]);

  async function submit() {
    if (!preview) return;
    const typed = Object.fromEntries(
      preview.payors
        .filter((p) => due[p.position] && due[p.position] !== p.dueDate)
        .map((p) => [p.position, due[p.position]]),
    );
    setBusy(true);
    const r = await api
      .post<{ jobId: string }>(`/api/prebills/${prebill.id}/issue`, {
        version: preview.version,
        document: document === "Invoice" ? "invoice" : "draft",
        dueDates: Object.keys(typed).length ? typed : null,
      })
      .finally(() => setBusy(false));
    if (r.ok) return onQueued(r.data.jobId);
    if (r.status === 422) return setError(r.problems[0] ? problemText(m, r.problems[0].code, format) : m.actionError);
    onRefused(r);
  }

  const origin = (p: Preview["payors"][number]) =>
    p.termsOrigin === "Default"
      ? format(m["origin.Default"], { days: String(p.defaultDays ?? "") })
      : m[`origin.${p.termsOrigin}`];

  // A Payor with its own billing office: its Draft takes that office's series, so each row says which (invoices.md §3.3).
  const severalOffices = (preview?.allSeries?.length ?? 0) > 1;
  const officeName = (id: string | null | undefined) => {
    const office = preview?.allSeries?.find((x) => x.officeId === id)?.office;
    return office ? entryLabel(office, locale) : "—";
  };

  const invoices = document === "Invoice";
  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={format(invoices ? m.issueInvoicesTitle : m.issueTitle, { number: String(prebill.number) })}
      description={invoices ? m.issueInvoicesBody : m.issueBody}
      closeLabel={m.close}
      className="max-w-3xl"
      tour="prebill-issue-dialog"
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.back}
          </Button>
          <Button
            type="button"
            disabled={busy || !preview || preview.problems.length > 0}
            onClick={() => void submit()}
            data-testid="prebill-issue-confirm"
          >
            {format(invoices ? m.confirmIssueInvoices : m.confirmIssue, { n: count(preview?.documents ?? 0) })}
          </Button>
        </>
      }
    >
      {!preview && !error && <p role="status">{invoices ? m.invoicesPreviewLoading : m.previewLoading}</p>}
      {error && (
        <p role="alert" className="text-destructive">
          {error}
        </p>
      )}
      {preview && (
        <>
          <p className="text-sm">
            {format(m.issueDate, { date: date(preview.issueDate) })}
            {preview.series && !severalOffices && (
              <>
                {" · "}
                {preview.series.prefix
                  ? format(m.series, { prefix: preview.series.prefix, first: String(preview.series.firstNumber) })
                  : format(m.seriesNoPrefix, { first: String(preview.series.firstNumber) })}
              </>
            )}
          </p>
          {preview.problems.length > 0 && (
            <ul role="alert" className="list-disc pl-5 text-sm text-destructive" data-testid="prebill-issue-problems">
              {preview.problems
                .filter((p) => p !== "no-series" || !preview.missingSeries?.length)
                .map((p) => (
                  <li key={p}>{problemText(m, p, format)}</li>
                ))}
              {/* no-series names each office, with the way to create its series. */}
              {(preview.missingSeries ?? []).map((o) => (
                <li key={o.id}>
                  <SeriesGapNote office={o} officeId={o.id} document={document} issue />
                </li>
              ))}
            </ul>
          )}
          <Table>
            <thead>
              <tr>
                <Th>{m.payor}</Th>
                <Th>{om.office}</Th>
                <Th className="text-right">{m.net}</Th>
                <Th>{m.dueDate}</Th>
              </tr>
            </thead>
            <tbody>
              {preview.payors.map((p) => (
                <tr key={p.position}>
                  <Td>
                    {p.name ?? "—"}
                    {!p.hasAddress && <span className="block text-xs text-destructive">{m.noAddress}</span>}
                    {severalOffices && p.number != null && (
                      <span
                        className="block text-xs text-muted-foreground"
                        data-testid={`prebill-issue-number-${p.position}`}
                      >
                        {format(m.payorDraftNumber, {
                          office: officeName(p.officeId),
                          number: documentNumber({ prefix: p.prefix ?? null, number: p.number }),
                        })}
                      </span>
                    )}
                  </Td>
                  <Td className="text-xs" data-testid={`prebill-issue-office-${p.position}`}>
                    {officeLabel(p.office)}
                  </Td>
                  <Td className="text-right tabular-nums">
                    {p.net === null ? "—" : money(p.net, p.currency)}
                    {p.payorCurrency && p.payorCurrency !== p.currency && p.netPayorCurrency !== null && (
                      <span className="block text-xs text-muted-foreground">
                        {money(p.netPayorCurrency, p.payorCurrency)}
                      </span>
                    )}
                  </Td>
                  <Td>
                    <DateInput
                      aria-label={m.dueDate}
                      title={m.dueDateHelp}
                      min={preview.issueDate}
                      value={due[p.position] ?? p.dueDate}
                      onChange={(e) => setDue((d) => ({ ...d, [p.position]: e.target.value }))}
                      data-testid={`prebill-issue-due-${p.position}`}
                    />
                    <span className="block text-xs text-muted-foreground">
                      {format(m.termsFrom, { origin: origin(p) })}
                      {p.termsSummary && ` · ${p.termsSummary}`}
                    </span>
                  </Td>
                </tr>
              ))}
            </tbody>
          </Table>
          {preview.rates.length > 0 && (
            <div className="text-sm">
              <p className="font-semibold">{m.rates}</p>
              {preview.rates.map((r) => (
                <p key={`${r.from}-${r.to}`} className="tabular-nums">
                  {format(m.rateAge, {
                    from: r.from,
                    to: r.to,
                    rate: r.rate === null ? "—" : number(r.rate, 6),
                    date: date(r.rateDate),
                    days: String(r.ageDays),
                  })}
                </p>
              ))}
              {preview.oldRate && (
                <p role="note" className="text-[var(--ds-foreground-warning)]">
                  {format(m.oldRate, { days: String(preview.rateAgeWarningDays) })}
                </p>
              )}
            </div>
          )}
        </>
      )}
    </Dialog>
  );
}
