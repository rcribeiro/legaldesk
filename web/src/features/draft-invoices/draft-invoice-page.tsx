import { useState } from "react";
import { Link, useParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { DocumentsCard } from "@/features/invoices/documents-card";
import { useGet } from "@/features/prebills/use-get";
import { useI18n } from "@/i18n/i18n";

import { ActionDialog } from "./action-dialog";
import { documentNumber, stateTone, type DraftEventPage, type DraftInvoice, type DraftMatterPage } from "./api";
import { draftMessages } from "./messages";

const APPROVER_MAX = 200;
const TEXT_MAX = 2000;
/** The most Drafts one *Emitir mesmo assim* confirmation may name (`IssueRequestUnit.MaxUnapprovedConfirmed`). */
const ANYWAY_MAX = 100;

/**
 * A Draft Invoice (docs/specs/invoices.md §3.14 "Draft Invoice page"): its header and state, the Payor data frozen at issue, the
 * amounts and the rates kept, its Matters (keyset pages) and its history; *Registrar aprovação* and *Desfazer aprovação* with
 * `draft-invoices.approve`; *Emitir fatura* from approved Drafts with `invoices.issue` (plan step 4d: the Pre-bill's Drafts together, one
 * Invoice each); *Emitir mesmo assim* with `invoices.issue-unapproved` too, after a confirmation naming the Drafts still awaiting
 * approval (§3.4.6). Every act confirms with a banner; a refusal says why.
 */
export function DraftInvoicePage() {
  const { id = "" } = useParams();
  const { can } = useAccess();
  const { m, format, date, dateTime, money, number } = useI18n(draftMessages);
  const [reload, setReload] = useState(0);
  const result = useGet<DraftInvoice>(`/api/draft-invoices/${id}`, reload, true);
  const [mattersAfter, setMattersAfter] = useState<number | null>(null);
  const matters = useGet<DraftMatterPage>(
    `/api/draft-invoices/${id}/matters${mattersAfter !== null ? `?after=${mattersAfter}` : ""}`,
    reload,
  );
  const [historyBefore, setHistoryBefore] = useState<string | null>(null);
  const history = useGet<DraftEventPage>(
    `/api/draft-invoices/${id}/history${historyBefore ? `?before=${historyBefore}` : ""}`,
    reload,
  );
  const [dialog, setDialog] = useState<"approve" | "undo" | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const { confirm, dialog: confirmDialog } = useConfirm();
  const api = useApiClient();
  const [issuing, setIssuing] = useState(false);

  if (result.status === "error") return <EmptyState icon="search_off" title={m.notFound} />;
  if (result.status === "loading") {
    return (
      <Table>
        <tbody>
          <SkeletonRows columns={4} />
        </tbody>
      </Table>
    );
  }

  const d = result.data;
  const docNumber = documentNumber(d);
  const canApprove = can("draft-invoices.approve");
  const approveReason = !canApprove
    ? m.noApprovePermission
    : d.state !== "AwaitingApproval"
      ? m.notAwaiting
      : undefined;
  const undoReason = !canApprove ? m.noApprovePermission : d.state !== "Approved" ? m.notApproved : undefined;
  // Emitir mesmo assim (§3.4.6): only when approval blocks the issue, the User holds both Permissions and the list fits one confirmation.
  const unapproved = d.issueBlockedBy === "draft-not-approved" ? (d.unapprovedDrafts ?? []) : [];
  const anyway =
    unapproved.length > 0 &&
    can("invoices.issue") &&
    can("invoices.issue-unapproved") &&
    unapproved.length <= ANYWAY_MAX;
  const issueReason = !can("invoices.issue")
    ? m.noIssuePermission
    : d.state !== "Approved" && d.state !== "AwaitingApproval"
      ? m.notIssuable
      : d.issueBlockedBy === "draft-not-approved" && !anyway
        ? unapproved.length > ANYWAY_MAX && can("invoices.issue-unapproved")
          ? format(m.issueAnywayTooMany, { max: String(ANYWAY_MAX) })
          : m["issueError.draft-not-approved"]
        : undefined;
  async function issueInvoices() {
    const ok = await confirm(
      anyway
        ? {
            title: format(m.issueAnywayTitle, { prebill: String(d.prebillNumber) }),
            description: (
              <div className="flex flex-col gap-2" data-testid="issue-anyway-confirm">
                <p>{m.issueAnywayBody}</p>
                <ul className="max-h-48 list-disc overflow-y-auto pl-5">
                  {unapproved.map((u) => (
                    <li key={u.id}>
                      {documentNumber(u)}
                      {u.payorName && ` · ${u.payorName}`}
                    </li>
                  ))}
                </ul>
                <p>{m.issueAnywayRecord}</p>
              </div>
            ),
            confirmLabel: m.issueAnyway,
            destructive: true,
          }
        : {
            title: format(m.issueTitle, { prebill: String(d.prebillNumber) }),
            description: m.issueBody,
            confirmLabel: m.issueInvoice,
          },
    );
    if (!ok) return;
    setIssuing(true);
    const r = await api
      .post(
        "/api/draft-invoices/issue-invoices",
        anyway ? { draftIds: [d.id], unapprovedConfirmed: unapproved.map((u) => u.id) } : { draftIds: [d.id] },
      )
      .finally(() => setIssuing(false));
    const code = r.ok ? undefined : (r.code ?? r.problems[0]?.code);
    setBanner(
      r.ok
        ? { kind: "ok", text: m.issueQueued }
        : {
            kind: "error",
            text:
              anyway && code === "no-active-profile"
                ? m["issueError.no-active-profile"]
                : anyway && (r.status === 403 || code === "forbidden")
                  ? m["issueError.anyway-forbidden"]
                  : anyway && (code === "draft-not-approved" || code === "unknown")
                    ? m["issueError.anyway-changed"]
                    : code === "draft-not-approved" || code === "invalid-state" || code === "items-still-marking"
                      ? m[`issueError.${code}`]
                      : m.actionError,
          },
    );
    setReload((n) => n + 1);
  }
  const amount = (value: number | null, currency = d.currency) => (value === null ? m.hidden : money(value, currency));
  const terms = d.addressee?.paymentTerms;
  const termsOrigin =
    terms?.origin === "Default"
      ? format(m["termsOrigin.Default"], { days: String(terms.defaultDays ?? "") })
      : terms?.origin === "Payor"
        ? m["termsOrigin.Payor"]
        : terms?.origin === "Arrangement"
          ? m["termsOrigin.Arrangement"]
          : null;
  const codeMessage = (code: string | undefined) =>
    code === "busy" || code === "invalid-state" || code === "stale" ? m[`error.${code}`] : m.actionError;
  const done = (ok: string) => (r: { ok: boolean; code?: string; status?: number }) => {
    setDialog(null);
    setBanner(
      r.ok
        ? { kind: "ok", text: ok }
        : { kind: "error", text: codeMessage(r.code ?? (r.status === 409 ? "stale" : undefined)) },
    );
    setMattersAfter(null);
    setHistoryBefore(null);
    setReload((n) => n + 1);
  };

  return (
    <DataPage aria-labelledby="draft-heading" className="gap-3">
      <header className="flex flex-wrap items-center gap-3">
        <Link to="/draft-invoices" className="text-xs text-[var(--ds-foreground-brand)] hover:underline">
          <Icon name="arrow_back" size="sm" /> {m.title}
        </Link>
        <h1 id="draft-heading" className="flex items-center gap-2 text-base font-semibold">
          {format(m.draftTitle, { number: docNumber })}
          <Badge tone={stateTone(d.state)} data-testid="draft-state">
            {m[`state.${d.state}`]}
          </Badge>
        </h1>
        <p className="text-xs text-muted-foreground" data-tour="draft-header">
          {d.client.code} · {d.client.name} · {m.prebill}{" "}
          <Link to={`/prebills/${d.prebillId}`} className="text-[var(--ds-foreground-brand)] hover:underline">
            {d.prebillNumber}
          </Link>
          {d.arrangement && ` · ${d.arrangement.code}`}
        </p>
        <div className="ml-auto flex gap-2" data-tour="draft-approval">
          {d.invoiceId ? (
            <Link
              to={`/invoices/${d.invoiceId}`}
              className="self-center text-sm text-[var(--ds-foreground-brand)] hover:underline"
              data-testid="draft-invoice-link"
            >
              <Icon name="receipt_long" size="sm" /> {m.viewInvoice}
            </Link>
          ) : (
            <span title={issueReason} data-tour="draft-issue-invoice">
              <Button
                size="sm"
                disabled={!!issueReason || issuing}
                onClick={() => void issueInvoices()}
                data-testid="draft-issue-invoice"
              >
                <Icon name="receipt_long" size="sm" /> {anyway ? m.issueAnyway : m.issueInvoice}
              </Button>
            </span>
          )}
          <span title={approveReason}>
            <Button
              size="sm"
              disabled={!!approveReason}
              onClick={() => setDialog("approve")}
              data-testid="draft-approve"
            >
              <Icon name="task_alt" size="sm" /> {m.approve}
            </Button>
          </span>
          <span title={undoReason}>
            <Button
              size="sm"
              variant="outline"
              disabled={!!undoReason}
              onClick={() => setDialog("undo")}
              data-testid="draft-undo-approval"
            >
              <Icon name="undo" size="sm" /> {m.undoApproval}
            </Button>
          </span>
        </div>
      </header>
      {!canApprove && <p className="text-xs text-muted-foreground">{m.noApprovePermission}.</p>}

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}

      <div className="grid gap-4 md:grid-cols-3">
        <section
          aria-labelledby="draft-addressee"
          className="rounded-md border p-3 text-sm"
          data-tour="draft-addressee"
        >
          <h2 id="draft-addressee" className="font-semibold">
            {m.addresseeTitle}
          </h2>
          <p className="mb-2 text-xs text-muted-foreground">{m.addresseeHelp}</p>
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
            <dt className="text-muted-foreground">{m.payor}</dt>
            <dd>{d.addressee?.person?.name ?? d.payorName ?? "—"}</dd>
            <dt className="text-muted-foreground">{m.taxId}</dt>
            <dd>{d.addressee?.person?.taxId ?? "—"}</dd>
            <dt className="text-muted-foreground">{m.address}</dt>
            <dd>{d.addressee?.address?.label ?? "—"}</dd>
            {d.addressee?.payor?.poNumber && (
              <>
                <dt className="text-muted-foreground">{m.poNumber}</dt>
                <dd>{d.addressee.payor.poNumber}</dd>
              </>
            )}
            <dt className="text-muted-foreground">{m.contacts}</dt>
            <dd>
              {(d.addressee?.contacts ?? []).length === 0
                ? "—"
                : (d.addressee?.contacts ?? []).map((c, i) => (
                    <span key={i} className="block">
                      {c.name}
                      {c.email && <span className="text-muted-foreground"> · {c.email}</span>}
                    </span>
                  ))}
            </dd>
            <dt className="text-muted-foreground">{m.paymentTerms}</dt>
            <dd>
              {terms?.summary ?? "—"}
              {termsOrigin && <span className="block text-xs text-muted-foreground">{termsOrigin}</span>}
            </dd>
          </dl>
        </section>

        <section aria-labelledby="draft-totals" className="rounded-md border p-3 text-sm" data-tour="draft-totals">
          <h2 id="draft-totals" className="mb-2 font-semibold">
            {m.totalsTitle}
          </h2>
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
            <dt className="text-muted-foreground">{m.issueDate}</dt>
            <dd className="tabular-nums">{date(d.issueDate)}</dd>
            <dt className="text-muted-foreground">{m.dueDate}</dt>
            <dd className="tabular-nums" data-testid="draft-due-date">
              {date(d.dueDate)}
            </dd>
            <dt className="text-muted-foreground">{m.gross}</dt>
            <dd className="text-right tabular-nums">{amount(d.gross)}</dd>
            <dt className="text-muted-foreground">{m.discounts}</dt>
            <dd className="text-right tabular-nums">{amount(d.discounts)}</dd>
            <dt className="font-semibold">{m.net}</dt>
            <dd className="text-right font-semibold tabular-nums" data-testid="draft-net">
              {amount(d.net)}
            </dd>
            {d.payorCurrency && d.payorCurrency !== d.currency && (
              <>
                <dt className="text-muted-foreground">{m.netPayor}</dt>
                <dd className="text-right tabular-nums">{amount(d.netPayorCurrency, d.payorCurrency)}</dd>
              </>
            )}
          </dl>
          <p className="mt-2 text-xs text-muted-foreground">{format(m.documents, { n: String(d.documents) })}</p>
        </section>

        <section aria-labelledby="draft-rates" className="rounded-md border p-3 text-sm">
          <h2 id="draft-rates" className="font-semibold">
            {m.ratesTitle}
          </h2>
          <p className="mb-2 text-xs text-muted-foreground">{m.ratesHelp}</p>
          {d.rates.length === 0
            ? "—"
            : d.rates.map((r) => (
                <p key={`${r.from}-${r.to}`} className="tabular-nums">
                  {format(m.rateLine, {
                    from: r.from,
                    to: r.to,
                    rate: r.rate === null ? m.hidden : number(r.rate, 6),
                    source: r.source,
                    date: date(r.rateDate),
                  })}
                </p>
              ))}
          <p className="mt-2 text-xs text-muted-foreground">
            {format(m.createdBy, { by: d.createdBy, at: dateTime(d.createdAt) })}
          </p>
          {d.approvedAt && d.approvedBy && (
            <p className="text-xs text-muted-foreground">
              {format(m.approvedBy, { by: d.approvedBy, at: dateTime(d.approvedAt) })}
              {d.approverName && ` · ${format(m.approvedByClient, { name: d.approverName })}`}
            </p>
          )}
          {d.canceledAt && d.canceledBy && (
            <p className="text-xs text-muted-foreground">
              {format(m.canceledBy, { by: d.canceledBy, at: dateTime(d.canceledAt), reason: d.cancelReason ?? "" })}
            </p>
          )}
        </section>
      </div>

      <DocumentsCard base="/api/draft-invoices" id={id} />

      <section aria-labelledby="draft-matters" data-tour="draft-matters">
        <h2 id="draft-matters" className="mb-1 text-sm font-semibold">
          {m.mattersTitle}
        </h2>
        <Table>
          <thead>
            <tr>
              <Th>{m.matter}</Th>
              <Th>{m.itemKind}</Th>
              <Th className="text-right">{m.gross}</Th>
              <Th className="text-right">{m.discounts}</Th>
              <Th className="text-right">{m.net}</Th>
            </tr>
          </thead>
          <tbody>
            {matters.status === "loading" && <SkeletonRows columns={5} rows={3} />}
            {matters.status === "ok" &&
              matters.data.items.map((row) => (
                <tr key={`${row.position}-${row.itemKind}`}>
                  <Td>
                    {row.code ?? "—"} {row.title && <span className="text-muted-foreground">· {row.title}</span>}
                    {row.discountLines.map((l, i) => (
                      <span key={i} className="block text-xs text-muted-foreground">
                        {l.label}
                        {l.percent !== null && ` (${number(l.percent, 2)}%)`}: {amount(l.amount)}
                      </span>
                    ))}
                  </Td>
                  <Td>
                    {row.itemKind === "Fees" || row.itemKind === "Expenses"
                      ? m[`itemKind.${row.itemKind}`]
                      : row.itemKind}
                  </Td>
                  <Td className="text-right tabular-nums">{amount(row.gross)}</Td>
                  <Td className="text-right tabular-nums">{amount(row.discounts)}</Td>
                  <Td className="text-right tabular-nums">{amount(row.net)}</Td>
                </tr>
              ))}
          </tbody>
        </Table>
        {matters.status === "ok" && matters.data.next !== null && (
          <Button variant="outline" size="sm" className="mt-1" onClick={() => setMattersAfter(matters.data.next)}>
            {m.moreMatters}
          </Button>
        )}
      </section>

      <section aria-labelledby="draft-history" data-tour="draft-history">
        <h2 id="draft-history" className="mb-1 text-sm font-semibold">
          {m.historyTitle}
        </h2>
        <ul className="flex flex-col gap-1 text-sm">
          {history.status === "ok" &&
            history.data.items.map((e) => (
              <li key={e.id}>
                <span className="text-muted-foreground tabular-nums">{dateTime(e.at)}</span> · {e.by} ·{" "}
                {e.kind === "Issued" ||
                e.kind === "Approved" ||
                e.kind === "ApprovalUndone" ||
                e.kind === "Canceled" ||
                e.kind === "Invoiced" ||
                e.kind === "ApprovalSkipped" ||
                e.kind === "DocumentGenerated" ||
                e.kind === "DocumentFailed" ||
                e.kind === "DocumentRequested"
                  ? m[`event.${e.kind}`]
                  : e.kind}
                {e.reason && <span className="text-muted-foreground">: {e.reason}</span>}
              </li>
            ))}
        </ul>
        {history.status === "ok" && history.data.next && (
          <Button variant="outline" size="sm" className="mt-1" onClick={() => setHistoryBefore(history.data.next)}>
            {m.moreHistory}
          </Button>
        )}
      </section>

      {confirmDialog}
      {dialog === "approve" && (
        <ActionDialog
          title={format(m.approveTitle, { number: docNumber })}
          description={m.approveBody}
          fields={[
            { key: "approverName", label: m.approverName, help: m.approverNameHelp, max: APPROVER_MAX, line: true },
            { key: "note", label: m.approvalNote, help: m.approvalNoteHelp, max: TEXT_MAX },
          ]}
          confirmLabel={m.approve}
          closeLabel={m.close}
          backLabel={m.back}
          path={`/api/draft-invoices/${d.id}/approve`}
          version={d.version}
          onClose={() => setDialog(null)}
          onDone={done(m.approved)}
        />
      )}
      {dialog === "undo" && (
        <ActionDialog
          title={format(m.undoTitle, { number: docNumber })}
          description={m.undoBody}
          fields={[{ key: "reason", label: m.undoReason, required: true, max: TEXT_MAX }]}
          confirmLabel={m.undoApproval}
          closeLabel={m.close}
          backLabel={m.back}
          destructive
          path={`/api/draft-invoices/${d.id}/undo-approval`}
          version={d.version}
          onClose={() => setDialog(null)}
          onDone={done(m.undone)}
        />
      )}
    </DataPage>
  );
}
