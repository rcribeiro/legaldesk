import { useState } from "react";
import { Link, useParams } from "react-router";

import { DataPage, DataRegion } from "@/components/list/data-page";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table } from "@/components/ui/table";
import { useAccess } from "@/auth/access";
import { useMyProfessional } from "@/features/time-entries/api";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";

import {
  isOpenSection,
  monthText,
  payorLabel,
  type Prebill,
  type PrebillDiscount,
  type PrebillSectionDetail,
  type PrebillSectionPayor,
} from "./api";
import { InstructionsPanel } from "./instructions";
import { LinesGrid } from "./lines-grid";
import { prebillMessages, type PrebillMessages } from "./messages";
import { reviewMessages } from "./review-messages";
import { reviewedLabel } from "./review";
import { SectionReviewPanel, SectionStateBadge } from "./section-review";
import { useGet } from "./use-get";
import { useAppendPages } from "./use-keyset";

/**
 * One section of a Pre-bill, its own page (docs/specs/prebill-review.md §3.15): the Matter's amounts and discount lines, each
 * Payor's part collapsed until asked (computed by the server, 50 at a time), and the virtualized lines grid. Every amount is the
 * server's. Amounts only with `billing.view-amounts`.
 */
export function PrebillSectionPage() {
  const { id = "", matterId = "" } = useParams();
  const { m, format, money, number, locale, count } = useI18n(prebillMessages);
  const { m: r } = useI18n(reviewMessages);
  // A Section Reviewer without prebills.view still opens the Pre-bills they review (prebill-review §3.2): the server decides (403).
  const [version, setVersion] = useState(0);
  const myProfessional = useMyProfessional();
  const summary = useGet<Prebill>(`/api/prebills/${id}`, version);
  const detail = useGet<PrebillSectionDetail>(`/api/prebills/${id}/matters/${matterId}`, version);
  const [payorsOpen, setPayorsOpen] = useState(false);
  const { can } = useAccess();

  if (summary.status === "error" && summary.httpStatus === 403) return <EmptyState icon="lock" title={m.noAccess} />;
  if (summary.status === "error") return <EmptyState icon="search_off" title={m.notFound} />;
  if (detail.status === "error") return <EmptyState icon="search_off" title={m.sectionNotFound} />;
  if (summary.status !== "ok" || detail.status !== "ok") {
    return (
      <Table>
        <tbody>
          <SkeletonRows columns={4} />
        </tbody>
      </Table>
    );
  }

  const prebill = summary.data;
  const { section, discountLines, payors, flow, returnedBy } = detail.data;
  const amounts = prebill.totals !== null;
  const amount = (value: number | null) => (value === null ? m.hidden : money(value, prebill.currency));
  const hours = (minutes: number) => formatDecimalHours(minutes, locale);
  const title = `${section.matterCode} · ${section.matterTitle}`;
  return (
    <DataPage aria-labelledby="section-heading">
      <div className="flex shrink-0 flex-col gap-1" data-tour="section-header">
        <Link to={`/prebills/${prebill.id}`} className="text-sm text-[var(--ds-foreground-brand)] hover:underline">
          <Icon name="arrow_back" size="sm" /> {format(m.prebillTitle, { number: String(prebill.number) })}
        </Link>
        <h1 id="section-heading" className="flex items-center gap-3 text-xl font-semibold">
          {title}
          <Badge tone={prebill.state === "Canceled" ? "neutral" : prebill.state === "InReview" ? "warning" : "success"}>
            {reviewedLabel(r, prebill.state) ?? (prebill.state === "InReview" ? m.stateInReview : m.stateCanceled)}
          </Badge>
          {section.review && <SectionStateBadge state={section.review.state} />}
        </h1>
        <p className="text-sm text-muted-foreground">
          {format(m.sectionSummary, { lines: count(section.lines), hours: hours(section.minutes) })}
        </p>
      </div>

      {/* The review, totals, instructions and the lines scroll as one region; the grid virtualizes against it and its header
          sticks at the top, its position in the footer (one scroll level). */}
      <DataRegion className="flex flex-col gap-5">
        {section.review && (
          <SectionReviewPanel
            prebillId={prebill.id}
            prebillState={prebill.state}
            matterId={section.matterId}
            code={section.matterCode}
            review={section.review}
            flow={flow}
            returnedBy={returnedBy}
            me={myProfessional?.id ?? null}
            onDone={() => setVersion((v) => v + 1)}
          />
        )}

        {!amounts && <p className="text-xs text-muted-foreground">{m.amountsHidden}</p>}
        {amounts && (
          <dl className="grid grid-cols-3 gap-3" data-tour="section-totals">
            {(
              [
                [m.feesGross, section.feesGross],
                [m.discounts, section.discounts],
                [m.feesNet, section.feesNet],
              ] as const
            ).map(([label, value]) => (
              <div key={label} className="rounded-sm border p-3">
                <dt className="text-xs text-muted-foreground">{label}</dt>
                <dd className="text-lg font-semibold tabular-nums">{amount(value)}</dd>
              </div>
            ))}
          </dl>
        )}

        {discountLines.length > 0 && (
          <section aria-labelledby="section-discounts">
            <h2 id="section-discounts" className="text-xs font-semibold text-muted-foreground uppercase">
              {m.discountLines}
            </h2>
            <DiscountList
              lines={discountLines}
              m={m}
              format={format}
              number={number}
              amount={amounts ? amount : null}
            />
          </section>
        )}

        {payors.items.length > 0 && (
          <section aria-labelledby="section-payors" className="flex flex-col gap-2" data-tour="section-payors">
            <h2 id="section-payors" className="sr-only">
              {m.payorAmounts}
            </h2>
            <Button
              variant="outline"
              size="sm"
              className="self-start"
              aria-expanded={payorsOpen}
              aria-controls="section-payors-panel"
              onClick={() => setPayorsOpen((o) => !o)}
            >
              <Icon name={payorsOpen ? "expand_less" : "expand_more"} size="sm" />{" "}
              {payorsOpen ? m.hideSectionPayors : format(m.showSectionPayors, { n: count(prebill.payors) })}
            </Button>
            {payorsOpen && (
              <div id="section-payors-panel">
                <SectionPayors
                  path={`/api/prebills/${prebill.id}/matters/${section.matterId}/payors`}
                  first={payors}
                  amounts={amounts}
                  amount={amount}
                />
              </div>
            )}
          </section>
        )}

        <InstructionsPanel
          prebillId={prebill.id}
          inReview={prebill.state === "InReview"}
          matterId={section.matterId}
          sectionReviewer={
            !!section.review &&
            isOpenSection(section.review.state) &&
            myProfessional !== undefined &&
            myProfessional !== null &&
            section.review.reviewerId === myProfessional.id
          }
        />

        <section aria-labelledby="section-lines" className="flex flex-col gap-2" data-tour="section-lines">
          <h2 id="section-lines" className="text-base font-semibold">
            {m.linesTitle}{" "}
            <span className="text-sm font-normal text-muted-foreground">
              {format(m.linesCount, { count: count(section.lines) })}
            </span>
          </h2>
          <LinesGrid
            key={`${prebill.id}-${section.position}`}
            prebillId={prebill.id}
            position={section.position}
            total={detail.data.lineRows}
            currency={prebill.currency}
            amounts={amounts}
            label={format(m.gridLabel, { code: section.matterCode })}
            hours={hours}
            editing={{
              matterId: section.matterId,
              contentVersion: section.review?.contentVersion ?? 0,
              ctx: {
                prebillState: prebill.state,
                review: section.review,
                me: myProfessional?.id ?? null,
                reviewAny: can("prebills.review-edit"),
                can,
              },
              feesGross: section.feesGross,
              onEdited: () => setVersion((v) => v + 1),
            }}
          />
        </section>
      </DataRegion>
    </DataPage>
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

/** Each Payor's part of this Matter: the first 50 came with the section; *Carregar mais* asks the server for the next 50. */
function SectionPayors({
  path,
  first,
  amounts,
  amount,
}: {
  path: string;
  first: PrebillSectionDetail["payors"];
  amounts: boolean;
  amount: (value: number | null) => string;
}) {
  const { m, format, number } = useI18n(prebillMessages);
  const pages = useAppendPages<PrebillSectionPayor>(path, first);
  return (
    <div className="flex flex-col gap-2">
      <table className="w-full text-sm" data-testid="prebill-payor-amounts">
        <thead>
          <tr className="text-xs text-muted-foreground">
            <th className="text-left font-normal">{m.payorsTitle}</th>
            <th className="text-right font-normal">{m.share}</th>
            {amounts && <th className="text-right font-normal">{m.gross}</th>}
            {amounts && <th className="text-right font-normal">{m.discounts}</th>}
            {amounts && <th className="text-right font-normal">{m.net}</th>}
          </tr>
        </thead>
        <tbody>
          {pages.items.map((p) => (
            <tr key={p.payorId} className="align-top">
              <td>
                {payorLabel(p, (n) => format(m.payorN, { n: String(n) }))}
                {p.discountLines.length > 0 && (
                  <DiscountList
                    lines={p.discountLines}
                    m={m}
                    format={format}
                    number={number}
                    amount={amounts ? amount : null}
                  />
                )}
              </td>
              <td className="text-right tabular-nums">
                {p.share === null ? "—" : `${number(p.share, p.share % 1 === 0 ? 0 : 2)}%`}
              </td>
              {amounts && <td className="text-right tabular-nums">{amount(p.gross)}</td>}
              {amounts && <td className="text-right tabular-nums">{amount(p.discounts)}</td>}
              {amounts && <td className="text-right tabular-nums">{amount(p.net)}</td>}
            </tr>
          ))}
        </tbody>
      </table>
      {pages.error && <p className="text-sm text-destructive">{m.partError}</p>}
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
