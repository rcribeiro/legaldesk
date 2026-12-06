import { useState } from "react";
import { Link, useParams } from "react-router";

import { DataPage } from "@/components/list/data-page";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { documentNumber } from "@/features/draft-invoices/api";
import { useGet } from "@/features/prebills/use-get";
import { useI18n } from "@/i18n/i18n";

import { invoiceTone, type InvoiceEventPage, type InvoiceMatterPage, type InvoiceView } from "./api";
import { DocumentsCard } from "./documents-card";
import { invoiceMessages } from "./messages";

/**
 * An Invoice (docs/specs/invoices.md §3.4.5, §3.15 "Invoice page"): its number, series, state and links, the Payor's data frozen at
 * issue, the amounts and the rates kept, the Payor's amount per Matter (keyset pages) and the history. Sending, reissue and cancel
 * come with their steps; the lines are on the Pre-bill.
 */
export function InvoicePage() {
  const { id = "" } = useParams();
  const { m, format, date, dateTime, money, number } = useI18n(invoiceMessages);
  const result = useGet<InvoiceView>(`/api/invoices/${id}`, 0, true);
  // The pages seen so far, as cursors: *Mais* pushes one, *Anteriores* pops one (keyset pages keep no offset to go back to).
  const [mattersPages, setMattersPages] = useState<string[]>([]);
  const mattersAfter = mattersPages.at(-1) ?? null;
  const matters = useGet<InvoiceMatterPage>(
    `/api/invoices/${id}/matters${mattersAfter ? `?after=${encodeURIComponent(mattersAfter)}` : ""}`,
  );
  const [historyPages, setHistoryPages] = useState<string[]>([]);
  const historyBefore = historyPages.at(-1) ?? null;
  const history = useGet<InvoiceEventPage>(
    `/api/invoices/${id}/history${historyBefore ? `?before=${historyBefore}` : ""}`,
  );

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

  const v = result.data;
  const d = v.invoice;
  const amount = (value: number | null, currency = d.currency) => (value === null ? m.hidden : money(value, currency));

  return (
    <DataPage aria-labelledby="invoice-heading" className="gap-3">
      <header className="flex flex-wrap items-center gap-3">
        <Link to="/invoices" className="text-xs text-[var(--ds-foreground-brand)] hover:underline">
          <Icon name="arrow_back" size="sm" /> {m.title}
        </Link>
        <h1 id="invoice-heading" className="flex items-center gap-2 text-base font-semibold">
          {format(m.invoiceTitle, { number: documentNumber(d) })}
          <Badge tone={invoiceTone(d.state)} data-testid="invoice-state">
            {m[`state.${d.state}`]}
          </Badge>
        </h1>
        <p className="text-xs text-muted-foreground" data-tour="invoice-header">
          {format(m.seriesLine, { kind: m[`kind.${d.seriesKind}`], office: d.officeName ?? "—" })} · {d.client.code} ·{" "}
          {d.client.name} · {m.prebill}{" "}
          <Link to={`/prebills/${d.prebillId}`} className="text-[var(--ds-foreground-brand)] hover:underline">
            {d.prebillNumber}
          </Link>
          {d.arrangement && ` · ${d.arrangement.code} · ${d.arrangement.name}`}
        </p>
      </header>

      <div className="grid gap-4 md:grid-cols-3">
        <section
          aria-labelledby="invoice-addressee"
          className="rounded-md border p-3 text-sm"
          data-tour="invoice-addressee"
        >
          <h2 id="invoice-addressee" className="font-semibold">
            {m.addresseeTitle}
          </h2>
          <p className="mb-2 text-xs text-muted-foreground">{m.addresseeHelp}</p>
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
            <dt className="text-muted-foreground">{m.payor}</dt>
            <dd>{v.addressee?.person?.name ?? d.payorName ?? "—"}</dd>
            <dt className="text-muted-foreground">{m.taxId}</dt>
            <dd>{v.addressee?.person?.taxId ?? "—"}</dd>
            <dt className="text-muted-foreground">{m.address}</dt>
            <dd>{v.addressee?.address?.label ?? "—"}</dd>
            {v.addressee?.payor?.poNumber && (
              <>
                <dt className="text-muted-foreground">{m.poNumber}</dt>
                <dd>{v.addressee.payor.poNumber}</dd>
              </>
            )}
            <dt className="text-muted-foreground">{m.contacts}</dt>
            <dd>
              {(v.addressee?.contacts ?? []).length === 0
                ? "—"
                : (v.addressee?.contacts ?? []).map((c, i) => (
                    <span key={i} className="block">
                      {c.name}
                      {c.email && <span className="text-muted-foreground"> · {c.email}</span>}
                    </span>
                  ))}
            </dd>
            <dt className="text-muted-foreground">{m.paymentTerms}</dt>
            <dd>{v.addressee?.paymentTerms?.summary ?? "—"}</dd>
          </dl>
        </section>

        <section aria-labelledby="invoice-values" className="rounded-md border p-3 text-sm" data-tour="invoice-values">
          <h2 id="invoice-values" className="mb-2 font-semibold">
            {m.valuesTitle}
          </h2>
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
            <dt className="text-muted-foreground">{m.issueDate}</dt>
            <dd className="tabular-nums">{date(d.issueDate)}</dd>
            <dt className="text-muted-foreground">{m.dueDate}</dt>
            <dd className="tabular-nums">{date(d.dueDate)}</dd>
            <dt className="text-muted-foreground">{m.gross}</dt>
            <dd className="text-right tabular-nums">{amount(d.gross)}</dd>
            <dt className="text-muted-foreground">{m.discounts}</dt>
            <dd className="text-right tabular-nums">{amount(d.discounts)}</dd>
            <dt className="font-semibold">{m.net}</dt>
            <dd className="text-right font-semibold tabular-nums" data-testid="invoice-net">
              {amount(d.net)}
            </dd>
            {d.payorCurrency && d.payorCurrency !== d.currency && (
              <>
                <dt className="text-muted-foreground">{m.payorRate}</dt>
                <dd className="text-right tabular-nums">{v.payorRate === null ? m.hidden : number(v.payorRate, 6)}</dd>
                <dt className="text-muted-foreground">{m.netPayor}</dt>
                <dd className="text-right tabular-nums">{amount(d.netPayorCurrency, d.payorCurrency)}</dd>
              </>
            )}
          </dl>
        </section>

        <section aria-labelledby="invoice-rates" className="rounded-md border p-3 text-sm">
          <h2 id="invoice-rates" className="font-semibold">
            {m.ratesTitle}
          </h2>
          <p className="mb-2 text-xs text-muted-foreground">{m.ratesHelp}</p>
          {v.rates.length === 0
            ? "—"
            : v.rates.map((r) => (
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
            {format(m.createdBy, { by: v.createdBy, at: dateTime(v.createdAt) })}
          </p>
          {v.canceledAt && v.canceledBy && (
            <p className="text-xs text-muted-foreground">
              {format(m.canceledBy, { by: v.canceledBy, at: dateTime(v.canceledAt) })}
              {v.cancelReason && `: ${v.cancelReason}`}
            </p>
          )}
        </section>
      </div>

      <DocumentsCard base="/api/invoices" id={id} />

      <section aria-labelledby="invoice-matters" data-tour="invoice-matters">
        <h2 id="invoice-matters" className="text-sm font-semibold">
          {m.mattersTitle}{" "}
          <span className="font-normal text-muted-foreground">· {format(m.matterCount, { n: String(v.matters) })}</span>
        </h2>
        <p className="mb-1 text-xs text-muted-foreground">{m.mattersHelp}</p>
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
        <div className="mt-1 flex gap-2">
          {mattersPages.length > 0 && (
            <Button variant="outline" size="sm" onClick={() => setMattersPages((p) => p.slice(0, -1))}>
              {m.previousMatters}
            </Button>
          )}
          {matters.status === "ok" && matters.data.next !== null && (
            <Button
              variant="outline"
              size="sm"
              onClick={() => setMattersPages((p) => [...p, matters.data.next as string])}
            >
              {m.moreMatters}
            </Button>
          )}
        </div>
      </section>

      <section aria-labelledby="invoice-history" data-tour="invoice-history">
        <h2 id="invoice-history" className="mb-1 text-sm font-semibold">
          {m.historyTitle}
        </h2>
        <ul className="flex flex-col gap-1 text-sm">
          {history.status === "ok" &&
            history.data.items.map((e) => (
              <li key={e.id}>
                <span className="text-muted-foreground tabular-nums">{dateTime(e.at)}</span> · {e.by} ·{" "}
                {e.kind === "Issued" ||
                e.kind === "Canceled" ||
                e.kind === "DocumentGenerated" ||
                e.kind === "DocumentFailed" ||
                e.kind === "DocumentRequested"
                  ? m[`event.${e.kind}`]
                  : e.kind}
                {e.reason && <span className="text-muted-foreground">: {e.reason}</span>}
              </li>
            ))}
        </ul>
        <div className="mt-1 flex gap-2">
          {historyPages.length > 0 && (
            <Button variant="outline" size="sm" onClick={() => setHistoryPages((p) => p.slice(0, -1))}>
              {m.previousHistory}
            </Button>
          )}
          {history.status === "ok" && history.data.next && (
            <Button
              variant="outline"
              size="sm"
              onClick={() => setHistoryPages((p) => [...p, history.data.next as string])}
            >
              {m.moreHistory}
            </Button>
          )}
        </div>
      </section>
    </DataPage>
  );
}
