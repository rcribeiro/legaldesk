import { useVirtualizer } from "@tanstack/react-virtual";
import { useEffect, useRef, useState } from "react";

import { useApiClient } from "@/api/http";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import {
  instalmentOf,
  LINES_PAGE,
  minimumOf,
  pageQuery,
  pagesToKeep,
  reviewStates,
  type PrebillLine,
  type PrebillLinePage,
} from "./api";
import { prebillMessages, type PrebillMessages } from "./messages";

const ROW_HEIGHT = 56;

/**
 * One section's lines, virtualized (docs/specs/prebill-review.md §3.15): about 40 rows in the DOM, keyset pages of 100 fetched
 * as the User scrolls, at most 5 pages kept (the ones nearest the view; the others are fetched again on return). A page's
 * cursor is the page before it's `next`; a jump down the scrollbar asks for the page in view by its place in the section (the
 * server seeks the line ordinal, never OFFSET). Only the default order jumps; other sorts (with the review steps) load by keyset.
 */
export function LinesGrid({
  prebillId,
  position,
  total,
  currency,
  amounts,
  label,
  hours,
}: {
  prebillId: string;
  /** The section's position: its lines are one range of the index. */
  position: number;
  /** The section's line count, from the section itself. */
  total: number;
  currency: string;
  amounts: boolean;
  label: string;
  hours: (minutes: number) => string;
}) {
  const api = useApiClient();
  const { m, format, date, money } = useI18n(prebillMessages);
  const scroller = useRef<HTMLDivElement>(null);
  const [pages, setPages] = useState<ReadonlyMap<number, PrebillLine[]>>(new Map());
  const [cursors, setCursors] = useState<ReadonlyMap<number, string>>(new Map());
  const [error, setError] = useState(false);
  const loading = useRef(new Set<number>());

  // The grid is never memoized, so the virtualizer's unstable functions are fine here (React Compiler's warning is about memoizing).
  // eslint-disable-next-line react-hooks/incompatible-library
  const virtualizer = useVirtualizer({
    count: total,
    getScrollElement: () => scroller.current,
    estimateSize: () => ROW_HEIGHT,
    overscan: 10,
  });
  const items = virtualizer.getVirtualItems();
  const first = Math.floor((items[0]?.index ?? 0) / LINES_PAGE);
  const last = Math.floor((items.at(-1)?.index ?? 0) / LINES_PAGE);

  useEffect(() => {
    if (error || total === 0) return;
    for (let target = first; target <= last; target++) {
      if (pages.has(target)) continue;
      // The page in view, straight away: by its cursor when the page before was read, else by its place in the section (a jump
      // down the scrollbar never walks the pages in between).
      const page = target;
      if (loading.current.has(page)) return;
      loading.current.add(page);
      void api
        .get<PrebillLinePage>(
          `/api/prebills/${prebillId}/lines?matterPosition=${position}&pageSize=${LINES_PAGE}${pageQuery(page, cursors)}`,
        )
        .then((r) => {
          loading.current.delete(page);
          if (!r.ok) {
            setError(true);
            return;
          }
          if (r.data.next) setCursors((c) => new Map(c).set(page + 1, r.data.next!));
          setPages((p) => {
            const keep = pagesToKeep([...p.keys(), page], first);
            return new Map(keep.map((k) => [k, k === page ? r.data.items : p.get(k)!]));
          });
        });
      return; // one request at a time: the next effect run asks for what is still missing
    }
  }, [api, prebillId, position, total, first, last, pages, cursors, error]);

  if (total === 0) return <p className="text-sm text-muted-foreground">{m.linesEmpty}</p>;
  if (error) {
    return (
      <p role="alert" className="flex flex-wrap items-center gap-2 text-sm text-destructive">
        {m.linesError}
        <Button
          variant="outline"
          size="sm"
          onClick={() => {
            loading.current.clear();
            setError(false);
          }}
        >
          <Icon name="refresh" size="sm" /> {m.retry}
        </Button>
      </p>
    );
  }

  const columns = amounts
    ? "grid-cols-[6rem_minmax(12rem,2fr)_minmax(8rem,1fr)_5rem_7rem_7rem_minmax(8rem,1fr)]"
    : "grid-cols-[6rem_minmax(12rem,2fr)_minmax(8rem,1fr)_5rem_minmax(8rem,1fr)]";
  return (
    <div className="flex flex-col gap-1">
      <p className="text-xs text-muted-foreground">{m.gridHelp}</p>
      <div
        role="table"
        aria-label={label}
        aria-rowcount={total + 1}
        className="rounded-sm border text-sm"
        data-testid="prebill-lines"
      >
        <div role="rowgroup">
          <div
            role="row"
            aria-rowindex={1}
            className={`grid ${columns} gap-2 border-b bg-muted px-3 py-2 text-xs font-semibold`}
          >
            <span role="columnheader">{m.lineDay}</span>
            <span role="columnheader">{m.lineItem}</span>
            <span role="columnheader">{m.lineProfessional}</span>
            <span role="columnheader" className="text-right">
              {m.lineTime}
            </span>
            {amounts && (
              <span role="columnheader" className="text-right">
                {m.lineRate}
              </span>
            )}
            {amounts && (
              <span role="columnheader" className="text-right">
                {m.lineValue}
              </span>
            )}
            <span role="columnheader">{m.lineReview}</span>
          </div>
        </div>
        <div ref={scroller} role="rowgroup" className="h-[60vh] min-h-64 overflow-auto" tabIndex={0}>
          <div className="relative w-full" style={{ height: virtualizer.getTotalSize() }}>
            {items.map((item) => {
              const line = pages.get(Math.floor(item.index / LINES_PAGE))?.[item.index % LINES_PAGE];
              return (
                <div
                  key={item.key}
                  role="row"
                  aria-rowindex={item.index + 2}
                  data-testid={line ? "prebill-line" : undefined}
                  className={`absolute left-0 grid w-full ${columns} items-start gap-2 border-b px-3 py-1.5`}
                  style={{ height: ROW_HEIGHT, transform: `translateY(${item.start}px)` }}
                >
                  {line ? (
                    <LineCells
                      line={line}
                      m={m}
                      format={format}
                      date={date}
                      money={money}
                      hours={hours}
                      amounts={amounts}
                      currency={currency}
                    />
                  ) : (
                    <span
                      role="cell"
                      aria-busy="true"
                      className="col-span-full mt-2 block h-3 animate-pulse rounded-xs bg-muted"
                    >
                      <span className="sr-only">{m.loadingLines}</span>
                    </span>
                  )}
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </div>
  );
}

function LineCells({
  line,
  m,
  format,
  date,
  money,
  hours,
  amounts,
  currency,
}: {
  line: PrebillLine;
  m: PrebillMessages;
  format: (text: string, values: Record<string, string>) => string;
  date: (iso: string) => string;
  money: (value: number, currency: string) => string;
  hours: (minutes: number) => string;
  amounts: boolean;
  currency: string;
}) {
  const review = reviewStates(line.reviewState);
  const lineCurrency = line.rateCurrency ?? currency;
  return (
    <>
      <span role="cell" className="tabular-nums">
        {date(line.day)}
      </span>
      <span role="cell" className="min-w-0">
        <span className="block truncate">
          {kindLabel(line, m, format, date)}
          {line.activityType && <span className="text-xs text-muted-foreground"> · {line.activityType}</span>}
        </span>
        {line.narrative && (
          <span className="block truncate text-xs text-muted-foreground" title={line.narrative}>
            {line.narrative}
          </span>
        )}
      </span>
      <span role="cell" className="truncate">
        {line.billedAs ?? "—"}
      </span>
      <span role="cell" className="text-right tabular-nums">
        {line.minutes === null ? "—" : hours(line.minutes)}
      </span>
      {amounts && (
        <span role="cell" className="text-right tabular-nums">
          {line.rate === null ? "—" : money(line.rate, lineCurrency)}
        </span>
      )}
      {amounts && (
        <span role="cell" className="text-right tabular-nums">
          {line.value === null ? "—" : money(line.value, lineCurrency)}
        </span>
      )}
      <span role="cell" className="flex flex-wrap gap-1">
        {review.approval && (
          <Badge tone={review.approval === "Approved" ? "success" : "warning"}>
            {reviewLabel(m, "approval", review.approval)}
          </Badge>
        )}
        {review.billingReview && (
          <Badge tone={review.billingReview === "Reviewed" ? "success" : "warning"}>
            {reviewLabel(m, "billingReview", review.billingReview)}
          </Badge>
        )}
      </span>
    </>
  );
}

/** What a line bills, in words: time, an instalment, a minimum-fee or cap line with its period. */
function kindLabel(
  line: PrebillLine,
  m: PrebillMessages,
  format: (text: string, values: Record<string, string>) => string,
  date: (iso: string) => string,
): string {
  const period = (value: string | null) => {
    const [from, to] = (value ?? "").split("/");
    return from && to ? `${date(from)} – ${date(to)}` : "";
  };
  if (line.kind === "TimeInFixedFee") return m.includedInFixedFee;
  if (line.kind === "ExcessAllowance") {
    const a = minimumOf(line.instalment);
    return format(a?.late ? m.kindExcessLate : m.kindExcessAllowance, { period: period(a?.period ?? null) });
  }
  if (line.kind === "InvoiceCapExcess") return m.kindInvoiceCapExcess;
  if (line.kind === "CarriedBalanceDraw") return m.kindCarriedBalanceDraw;
  if (line.kind === "OverallCapExcess") return m.kindOverallCapExcess;
  if (line.kind === "MinimumAdjustment") {
    const a = minimumOf(line.instalment);
    // Late entries of a billed period: what they add to it. Without amounts the sign isn't known: a plain minimum only ever
    // tops up; the other calculations say "adjustment".
    const label = a?.late
      ? m.kindMinimumLate
      : line.value !== null && line.value < 0
        ? a?.variant === "MinimumDiscount"
          ? m.kindMinimumDiscount
          : m.kindMinimumAdjustment
        : line.value !== null || a?.variant === "Plain"
          ? m.kindMinimumComplement
          : m.kindMinimumAdjustment;
    return format(label, { period: period(a?.period ?? null) });
  }
  if (line.kind === "Instalment") {
    const i = instalmentOf(line.instalment);
    const head = i?.number ? format(m.kindInstalment, { number: String(i.number) }) : m.kindInstalmentNoNumber;
    return i?.description ? `${head} – ${i.description}` : head;
  }
  return m.kindTime;
}

function reviewLabel(m: PrebillMessages, kind: "approval" | "billingReview", value: string): string {
  const key = `${kind}.${value}` as keyof PrebillMessages;
  return key in m ? m[key] : value;
}
