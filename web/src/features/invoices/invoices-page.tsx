import { useState } from "react";
import { Link, useNavigate } from "react-router";

import { useAccess } from "@/auth/access";
import { DataPage } from "@/components/list/data-page";
import { DataTable } from "@/components/list/data-table";
import {
  EmptyState,
  FilterBar,
  KeysetPager,
  ListError,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Notice } from "@/components/ui/notice";
import { Td, Th } from "@/components/ui/table";
import { useArrangementFilter } from "@/features/billing-arrangements/use-arrangement-filter";
import { documentNumber } from "@/features/draft-invoices/api";
import { cursorStack, type CursorStack } from "@/features/prebills/api";
import { answerFor, useGet } from "@/features/prebills/use-get";
import { useProfessionalFilter } from "@/features/professionals/professional-ref";
import { entryLabel, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { invoiceTone, SERIES_KINDS, type InvoicePage, type InvoiceTab } from "./api";
import { useClientFilter } from "./filters";
import { invoiceMessages } from "./messages";

const PAGE_SIZE = 25;

/**
 * Faturamento › Faturas (docs/specs/invoices.md §3.4.5, §3.15): status tabs with counts, the tab's totals per currency, the advanced
 * filter over the list's fields (chips kept in the URL), sortable number, issue date and due date, keyset pages, row "Ações" (Abrir,
 * Abrir pré-fatura) and the Export with the same filters and order. Amounts only with `billing.view-amounts` (the API sends null).
 */
export function InvoicesPage() {
  const navigate = useNavigate();
  const { can } = useAccess();
  const { m, format, date, money, count, locale } = useI18n(invoiceMessages);
  const { m: lm } = useI18n(listMessages);
  const { params, sort, isDefaultSort, setSort, conditions, go, clearAll, api: listParams } = useListUrl("-issueDate");
  const tab = (params.get("tab") || "issued") as InvoiceTab;
  const amounts = can("billing.view-amounts");

  const filterKey = `${params.get("tab") ?? ""}${listParams}`;
  const [cursors, setCursors] = useState<CursorStack>([]);
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setCursors([]);
  }
  const after = cursorStack.current(cursors);
  const tabParam = tab === "all" ? "" : tab;
  const listQuery = `${tabParam ? `tab=${tabParam}` : ""}${listParams}`.replace(/^&/, "");
  const path = `/api/invoices?pageSize=${PAGE_SIZE}${after ? `&after=${encodeURIComponent(after)}` : ""}${listQuery ? `&${listQuery}` : ""}`;
  const result = useGet<InvoicePage>(path);

  // A firm has a few dozen offices: one page of them, inactive ones included (an Invoice keeps the one it was issued from).
  const offices = useApi<ReferenceEntryPage>("/api/reference-lists/offices?pageSize=100&sort=name");
  const officeOptions =
    offices.status === "ok" ? offices.data.items.map((o) => ({ value: o.id, label: entryLabel(o, locale) })) : [];
  const clientField = useClientFilter("clientId", m.client, conditions);
  const arrangementField = useArrangementFilter("arrangementId", m.arrangement, conditions);
  const attorneyField = useProfessionalFilter("billingAttorneyId", m.billingAttorney, conditions);
  const advanced: FilterField[] = [
    { key: "number", label: m.number, type: "number" },
    {
      key: "seriesKind",
      label: m.seriesKind,
      type: "enum",
      options: SERIES_KINDS.map((k) => ({ value: k, label: m[`kind.${k}`] })),
    },
    { key: "officeId", label: m.office, type: "reference", options: officeOptions },
    clientField,
    arrangementField,
    attorneyField,
    { key: "issueDate", label: m.issueDate, type: "date" },
    { key: "dueDate", label: m.dueDate, type: "date" },
    { key: "currency", label: m.currency, type: "code" },
    ...(amounts
      ? [
          { key: "gross", label: m.gross, type: "number" as const },
          { key: "discounts", label: m.discounts, type: "number" as const },
          { key: "net", label: m.net, type: "number" as const },
          { key: "netPayorCurrency", label: m.netPayor, type: "number" as const },
        ]
      : []),
    { key: "payorCurrency", label: m.payorCurrency, type: "code" },
    {
      key: "state",
      label: m.state,
      type: "enum",
      options: (["Issued", "Canceled"] as const).map((s) => ({ value: s, label: m[`state.${s}`] })),
    },
    { key: "prebillNumber", label: m.prebillNumber, type: "number" },
  ];

  // Counts and totals come with the first page only: they stay while the User pages; the counts also while they switch tabs.
  const countsFor = listParams.replace(/&sort=[^&]*/, "");
  const [summary, setSummary] = useState<{
    key: string;
    counts: NonNullable<InvoicePage["counts"]>;
    totals: InvoicePage["totals"];
    capped: boolean;
  } | null>(null);
  const summaryKey = `${tab}|${countsFor}`;
  const fresh = answerFor(result, path, 0);
  if (fresh?.counts && summary?.key !== summaryKey) {
    setSummary({ key: summaryKey, counts: fresh.counts, totals: fresh.totals, capped: fresh.totalsCapped });
  }
  const shown = summary?.key.endsWith(`|${countsFor}`) ? summary : null;
  const totalsShown = summary?.key === summaryKey ? summary : null;
  // A bounded count ("50.000+") is no total: the pager and the export then show none.
  const tabTotal = shown && !shown.counts.atLeast ? shown.counts[tab] : null;
  const filtered = conditions.length > 0;
  const amount = (value: number | null, currency: string) => (value === null ? m.hidden : money(value, currency));

  return (
    <DataPage aria-labelledby="invoices-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <h1 id="invoices-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
          <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
        </div>
        <span data-tour="invoices-export">
          <ExportButton list="invoices" query={listQuery} count={tabTotal} />
        </span>
      </div>
      {!amounts && (
        <Notice icon="visibility_off" data-testid="invoices-amounts-hidden">
          {m.amountsHidden}
        </Notice>
      )}

      <FilterBar
        values={{}}
        onChange={go}
        tour="invoices-filters"
        advanced={{ fields: advanced, conditions }}
        filters={[]}
      />

      <StatusTabs
        value={tab}
        onChange={(t) => go({ tab: t === "issued" ? "" : t, page: "" })}
        tabs={[
          {
            value: "issued",
            label: m.tabIssued,
            // Above the cap only Todas shows its bound ("50.000+"): a split of a capped count would read as exact.
            count: shown?.counts.atLeast ? undefined : shown?.counts.issued,
            tone: "success",
          },
          {
            value: "canceled",
            label: m.tabCanceled,
            // Above the cap only Todas shows its bound ("50.000+"): a split of a capped count would read as exact.
            count: shown?.counts.atLeast ? undefined : shown?.counts.canceled,
            tone: "neutral",
          },
          { value: "all", label: m.tabAll, count: shown?.counts.all, atLeast: shown?.counts.atLeast },
        ]}
      />

      {/* The tab's totals per currency (Conta Azul's totals tabs): the server's sums, never the browser's. */}
      {amounts && totalsShown && (totalsShown.capped || (totalsShown.totals ?? []).length > 0) && (
        <div className="flex flex-wrap gap-3" data-tour="invoices-totals" aria-label={m.totalsTitle}>
          {totalsShown.capped ? (
            <p className="text-sm text-muted-foreground" data-testid="invoices-totals-capped">
              {m.totalsCapped}
            </p>
          ) : (
            (totalsShown.totals ?? []).map((t) => (
              <div key={t.currency} className="rounded-md border px-3 py-2 text-sm" data-testid="invoices-total">
                <span className="block text-xs text-muted-foreground">
                  {t.currency} · {format(m.totalsCount, { count: count(t.count) })}
                </span>
                <span className="block font-semibold tabular-nums">
                  {m.net} {amount(t.net, t.currency)}
                </span>
                <span className="block text-xs text-muted-foreground tabular-nums" data-testid="invoices-total-gross">
                  {m.gross} {amount(t.gross, t.currency)} · {m.discounts} {amount(t.discounts, t.currency)}
                </span>
              </div>
            ))
          )}
        </div>
      )}

      {result.status === "error" && <ListError message={m.loadError} onClear={clearAll} />}
      {result.status === "ok" && result.data.items.length === 0 ? (
        filtered ? (
          <EmptyState
            icon="search_off"
            title={m.emptyFiltered}
            action={
              <Button variant="outline" size="sm" onClick={clearAll}>
                {m.clearFilters}
              </Button>
            }
          />
        ) : (
          <EmptyState
            icon="receipt_long"
            title={m.emptyTitle}
            body={m.emptyBody}
            action={
              <Button variant="outline" size="sm" onClick={() => navigate("/prebills?state=Forwarded")}>
                {m.emptyAction}
              </Button>
            }
          />
        )
      ) : (
        result.status !== "error" && (
          <DataTable data-tour="invoices-list">
            <thead>
              <tr>
                <SortableTh field="number" label={m.number} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
                <Th>
                  {m.client} / {m.payor}
                </Th>
                <SortableTh
                  field="issueDate"
                  label={m.issueDate}
                  sort={sort}
                  onSort={setSort}
                  isDefault={isDefaultSort}
                />
                <SortableTh field="dueDate" label={m.dueDate} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
                {amounts && <Th className="text-right">{m.net}</Th>}
                <Th>{m.state}</Th>
                <Th>{m.prebill}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {result.status === "loading" && <SkeletonRows columns={amounts ? 8 : 7} />}
              {result.status === "ok" &&
                result.data.items.map((row) => (
                  <tr key={row.id} className="hover:bg-muted" data-testid="invoice-row">
                    <Td>
                      <Link
                        to={`/invoices/${row.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                      >
                        {documentNumber(row)}
                      </Link>
                      {row.seriesKind !== "Standard" && (
                        <span className="block text-xs text-muted-foreground">{m[`kind.${row.seriesKind}`]}</span>
                      )}
                    </Td>
                    <Td>
                      <span className="block">
                        {row.client.code} · {row.client.name}
                      </span>
                      <span className="block text-xs text-muted-foreground">{row.payorName ?? "—"}</span>
                    </Td>
                    <Td className="tabular-nums">{date(row.issueDate)}</Td>
                    <Td className="tabular-nums">{date(row.dueDate)}</Td>
                    {amounts && (
                      <Td className="text-right tabular-nums">
                        {amount(row.net, row.currency)}
                        {row.payorCurrency && row.payorCurrency !== row.currency && (
                          <span className="block text-xs text-muted-foreground">
                            {amount(row.netPayorCurrency, row.payorCurrency)}
                          </span>
                        )}
                      </Td>
                    )}
                    <Td>
                      <Badge tone={invoiceTone(row.state)}>{m[`state.${row.state}`]}</Badge>
                    </Td>
                    <Td className="tabular-nums">
                      <Link to={`/prebills/${row.prebillId}`} className="hover:underline">
                        {row.prebillNumber}
                      </Link>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent align="end">
                          <DropdownMenuItem onSelect={() => navigate(`/invoices/${row.id}`)}>
                            <Icon name="open_in_new" size="sm" /> {m.actionOpen}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => navigate(`/prebills/${row.prebillId}`)}>
                            <Icon name="receipt_long" size="sm" /> {m.actionPrebill}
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
          previousLabel={m.previousPage}
          nextLabel={m.nextPage}
        />
      )}
    </DataPage>
  );
}
