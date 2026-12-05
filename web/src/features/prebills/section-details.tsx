import { GridFilter } from "@/components/list/grid-filter";
import { ListError } from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { SortButton } from "@/components/list/sort-filter";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { entryLabel, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import {
  monthText,
  payorLabel,
  type Prebill,
  type PrebillDiscount,
  type PrebillSectionDetail,
  type PrebillSectionPayor,
} from "./api";
import { InstructionsPanel } from "./instructions";
import { prebillMessages, type PrebillMessages } from "./messages";
import { panelMessages } from "./panel-messages";
import { useGridQuery } from "./grid-query";
import { useGet } from "./use-get";
import { useAppendPages } from "./use-keyset";

/**
 * The detail panel's Caso tab (docs/specs/prebill-review-ux-v2.md §2.4): the section's totals (gross, discounts, net), its lines with
 * how many are edited and its revised hours; its Matter-wide discount lines; each Payor's part with the office that bills it (computed
 * by the server, 50 at a time); the reviewer flow with who concluded or returned it; and its instructions and invoice text (compose
 * included). Every amount is the server's; amounts only with `billing.view-amounts`.
 */
export function SectionDetails({
  prebill,
  detail,
  editedLines,
  sectionReviewer,
}: {
  prebill: Prebill;
  detail: PrebillSectionDetail;
  /** How many of its lines differ from their originals (the navigator's count); null while unknown. */
  editedLines: number | null;
  /** The User is the open section's reviewer: they may write its instructions. */
  sectionReviewer: boolean;
}) {
  const { m, format, money, number, count, dateTime, locale } = useI18n(prebillMessages);
  const { m: p } = useI18n(panelMessages);
  const { section, discountLines, payors, flow } = detail;
  const amounts = prebill.totals !== null;
  const amount = (value: number | null) => (value === null ? m.hidden : money(value, prebill.currency));
  const facts: [string, string, string][] = [
    ...(amounts
      ? ([
          [m.feesGross, amount(section.feesGross), "gross"],
          [m.discounts, amount(section.discounts), "discounts"],
          [m.feesNet, amount(section.feesNet), "net"],
        ] as [string, string, string][])
      : []),
    [p.caseLines, count(detail.lineRows), "lines"],
    [p.caseEdited, editedLines === null ? "—" : count(editedLines), "edited"],
    [p.caseHours, formatDecimalHours(section.minutes, locale), "hours"],
  ];
  return (
    <div className="flex flex-col gap-4 text-sm" data-testid="section-details">
      <section aria-labelledby="section-totals-title" className="flex flex-col gap-1" data-tour="section-totals">
        <h3 id="section-totals-title" className="text-xs font-semibold text-muted-foreground uppercase">
          {p.caseTotals}
        </h3>
        {!amounts && <p className="text-xs text-muted-foreground">{m.amountsHidden}</p>}
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5">
          {facts.map(([label, value, id]) => (
            <div key={id} className="contents">
              <dt className="text-xs text-muted-foreground">{label}</dt>
              <dd className="text-right font-semibold tabular-nums" data-testid={`case-${id}`}>
                {value}
              </dd>
            </div>
          ))}
        </dl>
      </section>

      {discountLines.length > 0 && (
        <section aria-labelledby="section-discounts">
          <h3 id="section-discounts" className="text-xs font-semibold text-muted-foreground uppercase">
            {m.discountLines}
          </h3>
          <DiscountList lines={discountLines} m={m} format={format} number={number} amount={amounts ? amount : null} />
        </section>
      )}

      {payors.items.length > 0 && (
        <section aria-labelledby="section-payors" className="flex flex-col gap-1" data-tour="section-payors">
          <h3 id="section-payors" className="text-xs font-semibold text-muted-foreground uppercase">
            {m.payorAmounts}
          </h3>
          <SectionPayors
            path={`/api/prebills/${prebill.id}/matters/${section.matterId}/payors`}
            first={payors}
            amounts={amounts}
            amount={amount}
          />
        </section>
      )}

      <section aria-labelledby="section-flow" className="flex flex-col gap-1" data-tour="section-flow">
        <h3 id="section-flow" className="text-xs font-semibold text-muted-foreground uppercase">
          {p.flow}
        </h3>
        {flow.length === 0 ? (
          <p className="text-xs text-muted-foreground">{p.flowEmpty}</p>
        ) : (
          <ol className="flex flex-col gap-0.5" data-testid="case-flow">
            {flow.map((step) => (
              <li key={step.step} className={cn(step.current && "font-semibold")}>
                {step.step + 1}. {step.initials ? `${step.initials} · ` : ""}
                {step.name ?? "—"}
                {step.current && <span className="text-xs font-normal text-muted-foreground"> · {p.flowCurrent}</span>}
              </li>
            ))}
          </ol>
        )}
        {detail.concludedBy && detail.concludedAt && (
          <p className="text-xs text-muted-foreground">
            {format(p.concluded, { by: detail.concludedBy, at: dateTime(detail.concludedAt) })}
          </p>
        )}
        {detail.returnedBy && detail.returnedAt && (
          <p className="text-xs text-muted-foreground">
            {format(p.returned, { by: detail.returnedBy, at: dateTime(detail.returnedAt) })}
          </p>
        )}
      </section>

      <InstructionsPanel
        prebillId={prebill.id}
        inReview={prebill.state === "InReview"}
        matterId={section.matterId}
        sectionReviewer={sectionReviewer}
      />
    </div>
  );
}

function DiscountList({
  lines,
  m,
  format,
  number,
  amount,
}: {
  lines: PrebillDiscount[];
  m: PrebillMessages;
  format: (t: string, v: Record<string, string>) => string;
  number: (value: number, digits?: number) => string;
  amount: ((value: number | null) => string) | null;
}) {
  return (
    <ul className="flex flex-col gap-1 text-sm" data-testid="prebill-discounts">
      {lines.map((d) => (
        <li key={`${d.position}-${d.month ?? ""}-${d.payorId ?? ""}`} className="flex flex-wrap items-baseline gap-2">
          <span className="mr-auto">
            {d.label}
            {d.percent !== null &&
              ` (${format(m.discountPercent, { percent: number(d.percent, d.percent % 1 === 0 ? 0 : 2) })})`}{" "}
            <Badge>{originOf(m, d.source)}</Badge>
            {d.month && (
              <span className="ml-1 text-xs text-muted-foreground" data-testid="prebill-discount-month">
                {format(m.discountMonth, { month: monthText(d.month) })}
              </span>
            )}
          </span>
          {amount && <span className="tabular-nums">−{amount(d.amount)}</span>}
        </li>
      ))}
    </ul>
  );
}

/**
 * Each Payor's part of this Matter: the first 50 came with the section; *Carregar mais* asks the server for the next 50. With two
 * Payors or more they sort by Pagador, Parcela or Líquido and filter by those and the billing office (ux-v2 §6 "Other grids"): the
 * server orders every Payor of the Pre-bill and pages them (`ysort`, `yf` in the address).
 */
function SectionPayors(props: {
  path: string;
  first: PrebillSectionDetail["payors"];
  amounts: boolean;
  amount: (value: number | null) => string;
}) {
  const view = useGridQuery("y");
  // A new view starts again from its first page (the pages read so far belong to the old one).
  return (
    <SectionPayorList
      key={view.api}
      {...props}
      path={view.active ? `${props.path}?${view.api}` : props.path}
      first={view.active ? undefined : props.first}
      view={view}
    />
  );
}

function SectionPayorList({
  path,
  first,
  amounts,
  amount,
  view,
}: {
  path: string;
  first: PrebillSectionDetail["payors"] | undefined;
  amounts: boolean;
  amount: (value: number | null) => string;
  view: ReturnType<typeof useGridQuery>;
}) {
  const { m, format, number, locale } = useI18n(prebillMessages);
  const { m: p } = useI18n(panelMessages);
  const pages = useAppendPages<PrebillSectionPayor>(path, first);
  // The billing offices' names: a firm has a few dozen offices, read once and only when a Payor names one (or the filter does).
  const offices = useGet<ReferenceEntryPage>(
    pages.items.some((x) => x.billingOfficeId) || view.conditions.some((c) => c.field === "billingOffice")
      ? "/api/reference-lists/offices?pageSize=100&sort=name"
      : null,
  );
  const officeEntries = offices.status === "ok" ? offices.data.items : [];
  // Sorting and filtering make sense with two Payors or more (or once a view is set, so it can be undone).
  const several = pages.items.length > 1 || pages.hasMore || view.active;
  const fields: FilterField[] = [
    { key: "payor", label: p["payorSort.payor"], type: "text" },
    { key: "share", label: p["payorFilter.share"], type: "number" },
    ...(officeEntries.length > 0
      ? [
          {
            key: "billingOffice",
            label: p.billingOffice,
            type: "reference" as const,
            nullable: true,
            options: officeEntries.map((o) => ({ value: o.id, label: entryLabel(o, locale) })),
          },
        ]
      : []),
    ...(amounts ? [{ key: "net", label: p["payorFilter.net"], type: "number" as const }] : []),
  ];
  const columns = [
    { field: "payor", label: p["payorSort.payor"] },
    { field: "share", label: p["payorSort.share"] },
    ...(amounts ? [{ field: "net", label: p["payorSort.net"] }] : []),
  ];
  const officeOf = (id: string | null | undefined) => {
    if (!id) return null;
    const entry = offices.status === "ok" ? offices.data.items.find((o) => o.id === id) : undefined;
    return entry ? entryLabel(entry, locale) : "—";
  };
  return (
    <div className="flex flex-col gap-2">
      {several && (
        <div className="flex flex-col gap-1" data-tour="section-payors-view">
          <div
            role="group"
            aria-label={p.payorSortLabel}
            className="flex flex-wrap items-center gap-x-2 text-[11px] text-muted-foreground"
            data-testid="payor-sort"
          >
            <span aria-hidden>{p.payorSortLabel}:</span>
            {columns.map((col) => (
              <SortButton
                key={col.field}
                field={col.field}
                label={col.label}
                sort={view.sort}
                onSort={view.setSort}
                className="font-normal"
              />
            ))}
          </div>
          <GridFilter compact fields={fields} conditions={view.conditions} onChange={view.setConditions} />
        </div>
      )}
      {!pages.loading && !pages.error && pages.items.length === 0 && view.active && (
        <p className="text-xs text-muted-foreground" data-testid="payors-empty-filter">
          {p.payorsEmptyFilter}
        </p>
      )}
      {/* One block per Payor: the panel is narrow, so the amounts sit under the name instead of in five columns. */}
      <ul className="flex flex-col divide-y divide-border" data-testid="prebill-payor-amounts">
        {pages.items.map((row) => (
          <li key={row.payorId} className="py-1.5">
            <div className="flex items-baseline justify-between gap-2">
              <span className="min-w-0 font-medium">{payorLabel(row, (n) => format(m.payorN, { n: String(n) }))}</span>
              <span className="shrink-0 text-xs text-muted-foreground tabular-nums">
                {row.share === null ? "—" : `${number(row.share, row.share % 1 === 0 ? 0 : 2)}%`}
              </span>
            </div>
            {officeOf(row.billingOfficeId) && (
              <p className="text-xs text-muted-foreground" data-testid="case-payor-office">
                {p.billingOffice}: {officeOf(row.billingOfficeId)}
              </p>
            )}
            {amounts && (
              <dl className="mt-0.5 grid grid-cols-[auto_1fr] gap-x-3 text-xs">
                <dt className="text-muted-foreground">{m.gross}</dt>
                <dd className="text-right tabular-nums">{amount(row.gross)}</dd>
                <dt className="text-muted-foreground">{m.discounts}</dt>
                <dd className="text-right tabular-nums">{amount(row.discounts)}</dd>
                <dt className="text-muted-foreground">{m.net}</dt>
                <dd className="text-right font-semibold tabular-nums">{amount(row.net)}</dd>
              </dl>
            )}
            {row.discountLines.length > 0 && (
              <DiscountList
                lines={row.discountLines}
                m={m}
                format={format}
                number={number}
                amount={amounts ? amount : null}
              />
            )}
          </li>
        ))}
      </ul>
      {pages.error &&
        (view.active ? (
          // A sort or filter the server refuses (a link from another version): words and "Limpar filtros", never "no Payor matches".
          <div className="text-xs" data-testid="payors-refused">
            <ListError message={`HTTP ${pages.errorStatus ?? 0}`} onClear={view.clear} />
          </div>
        ) : (
          <p className="text-sm text-destructive">{m.partError}</p>
        ))}
      {pages.hasMore && (
        <Button variant="outline" size="sm" className="self-start" disabled={pages.loading} onClick={pages.more}>
          {m.loadMore}
        </Button>
      )}
    </div>
  );
}

function originOf(m: PrebillMessages, source: string): string {
  switch (source) {
    case "matter":
      return m["origin.matter"];
    case "payor":
      return m["origin.payor"];
    case "invoice":
      return m["origin.invoice"];
    default:
      return m["origin.arrangement"];
  }
}
