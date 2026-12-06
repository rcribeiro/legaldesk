import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Icon } from "@/components/ui/icon";
import { Notice } from "@/components/ui/notice";
import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { useI18n } from "@/i18n/i18n";

import { SeriesGapNote } from "./billing-office";
import type { SeriesDocument } from "./office";
import { bulkIssueMessages, bulkIssueText } from "./bulk-issue-messages";
import { issueMessages, problemText } from "./issue-messages";
import { issueWait, type IssueWait, type WorkerSeen } from "./issue-wait";
import { IssueWaitNote } from "./issue-wait-note";

type Document = "invoice" | "draft";
type Unit = {
  seq: number;
  prebillId: string;
  prebillNumber: number;
  outcome: "Pending" | "Issued" | "Refused";
  code: string | null;
};
type Job = {
  state: string;
  issued: number;
  refused: number;
  total: number;
  createdAt: string;
  worker?: WorkerSeen | null;
  units: Unit[];
};
type Refusal = { code: string; count: number; office: EntryRef | null; prebills: { id: string; number: number }[] };
type Check = { total: number; willIssue: number; refusals: Refusal[] };
/** How the issue ended: its counts, and the refused Pre-bills grouped by reason. */
type Outcome = {
  issued: number;
  refused: number;
  byCode: { code: string; prebills: { id: string; number: number }[] }[];
};

/** The refused Pre-bills a reason links to (the rest are counted): a notice stays short whatever the issue's size. */
const LINKS_PER_REASON = 20;

/** The Pre-bills list's filters the bulk issue takes; the state is the chosen document's forwarded state. */
export type BulkIssueFilter = {
  clientId?: string;
  arrangementId?: string;
  batchId?: string;
  feesTo?: string;
  f?: string[];
};

/** Sums the requests' outcomes and groups their refused units by code, in the order the server gave them. */
function outcomeOf(jobs: Job[]): Outcome {
  const byCode = new Map<string, { id: string; number: number }[]>();
  for (const unit of jobs.flatMap((j) => j.units)) {
    if (unit.outcome !== "Refused") continue;
    const code = unit.code ?? "other";
    byCode.set(code, [...(byCode.get(code) ?? []), { id: unit.prebillId, number: unit.prebillNumber }]);
  }
  return {
    issued: jobs.reduce((n, j) => n + j.issued, 0),
    refused: jobs.reduce((n, j) => n + j.refused, 0),
    byCode: [...byCode].map(([code, prebills]) => ({ code, prebills })),
  };
}

/**
 * The bulk *Emitir* of the *Encaminhadas* tab (docs/specs/invoices.md §3.4.5): the User chooses the document and sees, before the click,
 * how many Pre-bills it takes and which ones the issue would refuse for a reason known now (an office without a series, another issue
 * running, amounts still recalculating), with a way to fix each. The server issues the filter's Pre-bills when it still finds that many
 * (else `counts-changed`), in requests of 500 run in the background; the notice follows them, says when they sit in the queue, and ends
 * with what was issued and what was refused, by reason, linking each refused Pre-bill.
 */
export function BulkIssue({
  forwardedInvoice,
  forwardedDraft,
  filter,
  onChanged,
}: {
  forwardedInvoice: number;
  forwardedDraft: number;
  filter: BulkIssueFilter;
  onChanged: () => void;
}) {
  const api = useApiClient();
  const { can } = useAccess();
  const { m, count } = useI18n(bulkIssueMessages);
  const { m: im, format } = useI18n(issueMessages);
  const t = bulkIssueText;
  const canInvoices = can("invoices.issue");
  const canDrafts = can("draft-invoices.issue");
  const [open, setOpen] = useState(false);
  const [document, setDocument] = useState<Document>(canInvoices && forwardedInvoice > 0 ? "invoice" : "draft");
  const [busy, setBusy] = useState(false);
  const [check, setCheck] = useState<{ key: string; value: Check | null } | null>(null);
  const [jobs, setJobs] = useState<{ ids: string[]; total: number; document: Document; refusals: Refusal[] } | null>(
    null,
  );
  const [progress, setProgress] = useState<{ done: number; wait: IssueWait | null } | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [outcome, setOutcome] = useState<{ value: Outcome; document: Document; refusals: Refusal[] } | null>(null);
  const changed = useRef(onChanged);
  useEffect(() => {
    changed.current = onChanged;
  });

  // The known refusals of the chosen document over the filter, read when the dialog opens or the document changes.
  const checkKey = `${document}|${JSON.stringify(filter)}`;
  useEffect(() => {
    if (!open) return;
    let stop = false;
    void api.post<Check>("/api/prebills/issue/check", { document, filter }).then((r) => {
      if (!stop) setCheck({ key: checkKey, value: r.ok ? r.data : null });
    });
    return () => {
      stop = true;
    };
    // checkKey stands for document and filter.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [api, open, checkKey]);
  const shownCheck = check?.key === checkKey ? check : null;

  // Follow every request until each one ended, then sum their outcomes and group the refusals by reason.
  useEffect(() => {
    if (!jobs) return;
    let stop = false;
    let failures = 0;
    const tick = async () => {
      // The workers' heartbeat is the same for every request: asked of the first one only.
      const answers = await Promise.all(
        jobs.ids.map((id, i) => api.get<Job>(`/api/invoice-jobs/${id}${i === 0 ? "?worker=true" : ""}`)),
      );
      if (stop) return;
      // An answer that isn't the request (not found, forbidden, or the server failing 5 times running): stop following and say so;
      // the issue goes on in the background and the list shows its result.
      const lost = answers.some((a) => !a.ok && (a.status === 404 || a.status === 403));
      failures = answers.every((a) => a.ok) ? 0 : failures + 1;
      if (lost || failures >= 5) {
        setJobs(null);
        setProgress(null);
        setBanner({ kind: "error", text: m.followLost });
        changed.current();
        return;
      }
      const ok = answers.flatMap((a) => (a.ok ? [a.data] : []));
      if (ok.length === answers.length && ok.every((j) => j.state === "Done" || j.state === "Ended")) {
        setJobs(null);
        setProgress(null);
        setBanner(null);
        setOutcome({ value: outcomeOf(ok), document: jobs.document, refusals: jobs.refusals });
        changed.current();
        return;
      }
      setProgress({
        done: ok.reduce((n, j) => n + j.issued + j.refused, 0),
        // Nothing taken yet: queued since when, and whether a worker visits the queue (the server's heartbeat).
        wait:
          ok.length > 0 && ok.every((j) => j.state === "Queued")
            ? issueWait("Queued", ok[0]!.createdAt, ok[0]!.worker)
            : null,
      });
      setTimeout(() => void tick(), 2000);
    };
    void tick();
    return () => {
      stop = true;
    };
  }, [jobs, api, m]);

  const chosen = document === "invoice" ? forwardedInvoice : forwardedDraft;
  const reason =
    !canInvoices && !canDrafts ? m.noPermission : forwardedInvoice + forwardedDraft === 0 ? m.nothing : undefined;
  const seriesDocument: SeriesDocument = document === "invoice" ? "Invoice" : "Draft";
  const noneWillIssue = shownCheck?.value ? shownCheck.value.willIssue === 0 && shownCheck.value.total > 0 : false;

  async function issue() {
    setBusy(true);
    const r = await api
      .post<{ jobIds: string[]; total: number }>("/api/prebills/issue", { document, filter, expectedCount: chosen })
      .finally(() => setBusy(false));
    setOpen(false);
    setOutcome(null);
    if (r.ok) {
      setBanner(null);
      setProgress({ done: 0, wait: null });
      setJobs({ ids: r.data.jobIds, total: r.data.total, document, refusals: shownCheck?.value?.refusals ?? [] });
      changed.current();
      return;
    }
    const code = r.code ?? r.problems[0]?.code;
    setBanner({
      kind: "error",
      text:
        code === "counts-changed" || code === "nothing-to-issue"
          ? m.countsChanged
          : code === "too-many"
            ? m.tooMany
            : m.failed,
    });
    changed.current();
  }

  const prebillLinks = (prebills: { id: string; number: number }[], total: number) => (
    <span className="ml-1 inline-flex flex-wrap gap-x-2">
      {prebills.slice(0, LINKS_PER_REASON).map((p) => (
        <Link
          key={p.id}
          to={`/prebills/${p.id}`}
          className="text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
          aria-label={t(m, "prebillNumber", { number: String(p.number) })}
        >
          {p.number}
        </Link>
      ))}
      {total > Math.min(prebills.length, LINKS_PER_REASON) && (
        <span className="text-muted-foreground">
          {t(m, "more", { count: count(total - Math.min(prebills.length, LINKS_PER_REASON)) })}
        </span>
      )}
    </span>
  );

  /** One known refusal: how many, why, a few to open, and for an office without a series the way to create it. */
  const refusalItem = (r: Refusal, doc: SeriesDocument) => (
    <li key={`${r.code}-${r.office?.id ?? ""}`}>
      {r.code === "no-series" && r.office ? (
        <SeriesGapNote office={r.office} officeId={r.office.id} document={doc} />
      ) : (
        t(m, "refusalCount", { count: count(r.count), reason: problemText(im, r.code, format) })
      )}
      {prebillLinks(r.prebills, r.count)}
    </li>
  );

  return (
    <div className="flex flex-col gap-2">
      <DisabledReason
        reason={reason ?? (jobs ? t(m, "started", { count: count(jobs.total) }) : undefined)}
        data-tour="prebills-bulk-issue"
      >
        <Button
          variant="outline"
          title={reason ? undefined : m.openHelp}
          onClick={() => {
            setBanner(null);
            setOutcome(null);
            setDocument(canInvoices && forwardedInvoice > 0 ? "invoice" : "draft");
            setOpen(true);
          }}
          data-testid="prebills-bulk-issue"
        >
          <Icon name="receipt_long" size="sm" /> {m.open}
        </Button>
      </DisabledReason>
      {jobs && progress && (
        <Notice
          icon={progress.wait?.status === "queued" && progress.wait.warning ? "hourglass_disabled" : "hourglass_top"}
          data-testid="prebills-bulk-issue-progress"
        >
          {progress.done === 0
            ? t(m, "started", { count: count(jobs.total) })
            : t(m, "running", { done: count(progress.done), total: count(jobs.total) })}
          {progress.wait && <IssueWaitNote wait={progress.wait} testId="prebills-bulk-issue-wait" />}
        </Notice>
      )}
      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}
      {outcome && (
        <div className="flex flex-col gap-1 text-sm" data-testid="prebills-bulk-issue-result">
          <Banner error={outcome.value.refused > 0}>
            {outcome.value.refused === 0
              ? t(m, "finishedAll", { issued: count(outcome.value.issued) })
              : outcome.value.issued === 0
                ? t(m, "finishedNone", { refused: count(outcome.value.refused) })
                : t(m, "finished", { issued: count(outcome.value.issued), refused: count(outcome.value.refused) })}
          </Banner>
          {outcome.value.byCode.length > 0 && (
            <>
              <p className="text-muted-foreground">{m.refusedBy}</p>
              <ul className="list-disc pl-5" data-testid="prebills-bulk-issue-refused">
                {outcome.value.byCode.map((g) => (
                  <li key={g.code}>
                    {t(m, "refusalCount", { count: count(g.prebills.length), reason: problemText(im, g.code, format) })}
                    {prebillLinks(g.prebills, g.prebills.length)}
                    {g.code === "no-series" &&
                      outcome.refusals
                        .filter((r) => r.code === "no-series" && r.office)
                        .map((r) => (
                          <SeriesGapNote
                            key={r.office!.id}
                            office={r.office}
                            officeId={r.office!.id}
                            document={outcome.document === "invoice" ? "Invoice" : "Draft"}
                          />
                        ))}
                  </li>
                ))}
              </ul>
            </>
          )}
        </div>
      )}
      <Dialog
        open={open}
        onOpenChange={setOpen}
        title={m.title}
        description={m.body}
        closeLabel={m.close}
        tour="prebills-bulk-issue-dialog"
        footer={
          <>
            <Button type="button" variant="outline" onClick={() => setOpen(false)}>
              {m.cancel}
            </Button>
            <DisabledReason reason={noneWillIssue ? m.noneWillIssue : undefined}>
              <Button
                type="button"
                disabled={busy || chosen === 0 || !(document === "invoice" ? canInvoices : canDrafts)}
                onClick={() => void issue()}
                data-testid="prebills-bulk-issue-confirm"
              >
                {t(m, document === "invoice" ? "confirmInvoices" : "confirmDrafts", { count: count(chosen) })}
              </Button>
            </DisabledReason>
          </>
        }
      >
        <fieldset className="flex flex-col gap-2 text-sm">
          {(
            [
              ["invoice", forwardedInvoice, canInvoices, "invoices", m.noInvoicePermission],
              ["draft", forwardedDraft, canDrafts, "drafts", m.noDraftPermission],
            ] as const
          ).map(([value, n, allowed, label, denied]) => (
            <label key={value} className="flex items-start gap-2" title={allowed ? undefined : denied}>
              <input
                type="radio"
                name="bulk-issue-document"
                checked={document === value}
                disabled={!allowed || n === 0}
                onChange={() => setDocument(value)}
              />
              <span>
                {t(m, label, { count: count(n) })}
                {!allowed && <span className="block text-xs text-muted-foreground">{denied}</span>}
              </span>
            </label>
          ))}
        </fieldset>
        <div
          className="mt-2 flex flex-col gap-1 text-sm"
          data-testid="prebills-bulk-issue-check"
          data-tour="prebills-bulk-issue-check"
        >
          {!shownCheck ? (
            <p role="status" className="text-muted-foreground">
              {m.checking}
            </p>
          ) : !shownCheck.value ? (
            <p className="text-muted-foreground">{m.checkFailed}</p>
          ) : (
            <>
              <p role="status">
                {t(m, "willIssue", { issue: count(shownCheck.value.willIssue), total: count(shownCheck.value.total) })}
              </p>
              {shownCheck.value.refusals.length > 0 && (
                <>
                  <p className="text-[var(--ds-foreground-warning)]">
                    {t(m, "willRefuse", { count: count(shownCheck.value.total - shownCheck.value.willIssue) })}
                  </p>
                  <ul className="list-disc pl-5" data-testid="prebills-bulk-issue-refusals">
                    {shownCheck.value.refusals.map((r) => refusalItem(r, seriesDocument))}
                  </ul>
                </>
              )}
            </>
          )}
        </div>
      </Dialog>
    </div>
  );
}
