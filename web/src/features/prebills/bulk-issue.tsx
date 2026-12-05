import { useEffect, useRef, useState } from "react";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { bulkIssueMessages } from "./bulk-issue-messages";

type Document = "invoice" | "draft";
type Job = { state: string; issued: number; refused: number; total: number };

/** The Pre-bills list's filters the bulk issue takes; the state is the chosen document's forwarded state. */
export type BulkIssueFilter = { clientId?: string; arrangementId?: string; batchId?: string; feesTo?: string };

/**
 * The bulk *Emitir* of the *Encaminhadas* tab (docs/specs/invoices.md §3.4.5): the User chooses the document, sees how many
 * Pre-bills it takes, and the server issues the filter's Pre-bills when it still finds that many (else `counts-changed`), in requests
 * of 500 run in the background; the bar follows them and tells how they ended.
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
  const { m, format, count } = useI18n(bulkIssueMessages);
  const canInvoices = can("invoices.issue");
  const canDrafts = can("draft-invoices.issue");
  const [open, setOpen] = useState(false);
  const [document, setDocument] = useState<Document>(canInvoices && forwardedInvoice > 0 ? "invoice" : "draft");
  const [busy, setBusy] = useState(false);
  const [jobs, setJobs] = useState<string[] | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const changed = useRef(onChanged);
  useEffect(() => {
    changed.current = onChanged;
  });

  // Follow every request until each one ended, then sum their outcomes.
  useEffect(() => {
    if (!jobs) return;
    let stop = false;
    let failures = 0;
    const tick = async () => {
      const answers = await Promise.all(jobs.map((id) => api.get<Job>(`/api/invoice-jobs/${id}`)));
      if (stop) return;
      // An answer that isn't the request (not found, forbidden, or the server failing 5 times running): stop following and say so;
      // the issue goes on in the background and the list shows its result.
      const lost = answers.some((a) => !a.ok && (a.status === 404 || a.status === 403));
      failures = answers.every((a) => a.ok) ? 0 : failures + 1;
      if (lost || failures >= 5) {
        setJobs(null);
        setBanner({ kind: "error", text: m.followLost });
        changed.current();
        return;
      }
      const done = answers.every((a) => a.ok && (a.data.state === "Done" || a.data.state === "Ended"));
      if (done) {
        const issued = answers.reduce((n, a) => n + (a.ok ? a.data.issued : 0), 0);
        const refused = answers.reduce((n, a) => n + (a.ok ? a.data.refused : 0), 0);
        setJobs(null);
        setBanner({
          kind: refused > 0 ? "error" : "ok",
          text:
            refused > 0
              ? format(m.finished, { issued: count(issued), refused: count(refused) })
              : format(m.finishedAll, { issued: count(issued) }),
        });
        changed.current();
        return;
      }
      setTimeout(() => void tick(), 2000);
    };
    void tick();
    return () => {
      stop = true;
    };
  }, [jobs, api, format, count, m]);

  const chosen = document === "invoice" ? forwardedInvoice : forwardedDraft;
  const reason =
    !canInvoices && !canDrafts ? m.noPermission : forwardedInvoice + forwardedDraft === 0 ? m.nothing : undefined;

  async function issue() {
    setBusy(true);
    const r = await api
      .post<{ jobIds: string[]; total: number }>("/api/prebills/issue", { document, filter, expectedCount: chosen })
      .finally(() => setBusy(false));
    setOpen(false);
    if (r.ok) {
      setBanner({ kind: "ok", text: format(m.started, { count: count(r.data.total) }) });
      setJobs(r.data.jobIds);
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
            : code === "already-issuing"
              ? m.alreadyIssuing
              : m.failed,
    });
    changed.current();
  }

  return (
    <div className="flex flex-col gap-2">
      <DisabledReason reason={reason ?? (jobs ? m.started : undefined)} data-tour="prebills-bulk-issue">
        <Button
          variant="outline"
          title={reason ? undefined : m.openHelp}
          onClick={() => {
            setBanner(null);
            setDocument(canInvoices && forwardedInvoice > 0 ? "invoice" : "draft");
            setOpen(true);
          }}
          data-testid="prebills-bulk-issue"
        >
          <Icon name="receipt_long" size="sm" /> {m.open}
        </Button>
      </DisabledReason>
      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}
      <Dialog
        open={open}
        onOpenChange={setOpen}
        title={m.title}
        description={m.body}
        closeLabel={m.close}
        footer={
          <>
            <Button type="button" variant="outline" onClick={() => setOpen(false)}>
              {m.cancel}
            </Button>
            <Button
              type="button"
              disabled={busy || chosen === 0 || !(document === "invoice" ? canInvoices : canDrafts)}
              onClick={() => void issue()}
              data-testid="prebills-bulk-issue-confirm"
            >
              {format(document === "invoice" ? m.confirmInvoices : m.confirmDrafts, { count: count(chosen) })}
            </Button>
          </>
        }
      >
        <fieldset className="flex flex-col gap-2 text-sm">
          {(
            [
              ["invoice", forwardedInvoice, canInvoices, m.invoices, m.noInvoicePermission],
              ["draft", forwardedDraft, canDrafts, m.drafts, m.noDraftPermission],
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
                {format(label, { count: count(n) })}
                {!allowed && <span className="block text-xs text-muted-foreground">{denied}</span>}
              </span>
            </label>
          ))}
        </fieldset>
      </Dialog>
    </div>
  );
}
