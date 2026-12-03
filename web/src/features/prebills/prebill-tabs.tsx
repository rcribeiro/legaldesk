import { useState } from "react";
import { Link } from "react-router";

import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import type { SortKey } from "@/components/list/list-query";
import { SortableTh } from "@/components/list/sort-filter";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";

import {
  payorLabel,
  type Prebill,
  type PrebillEvent,
  type PrebillPayor,
  type PrebillPayorDetail,
  type PrebillPayorMatter,
  type PrebillProfessional,
  type PrebillSectionRow,
} from "./api";
import { prebillMessages, type PrebillMessages } from "./messages";
import { useGet } from "./use-get";
import { useAppendPages, useKeyset } from "./use-keyset";

type Shared = {
  prebill: Prebill;
  amount: (value: number | null, currency?: string) => string;
  hours: (minutes: number) => string;
};

/** *Anteriores* / *Próximas* under a keyset table, shown only when there is somewhere to go. */
function Pager({
  m,
  keyset,
}: {
  m: PrebillMessages;
  keyset: { hasPrevious: boolean; hasNext: boolean; previous: () => void; next: () => void };
}) {
  if (!keyset.hasPrevious && !keyset.hasNext) return null;
  return (
    <nav className="flex items-center justify-end gap-2 text-sm" aria-label={m.pages}>
      <Button variant="outline" size="sm" disabled={!keyset.hasPrevious} onClick={keyset.previous}>
        {m.newer}
      </Button>
      <Button variant="outline" size="sm" disabled={!keyset.hasNext} onClick={keyset.next}>
        {m.older}
      </Button>
    </nav>
  );
}

/**
 * *Casos*: the sections, 50 a page, sorted by the server (code order, hours or net; net only with amounts, since the order
 * alone would tell them). Each opens its own page with its lines (docs/specs/prebill-review.md §3.15).
 */
export function SectionsTab({ prebill, amount, hours }: Shared) {
  const { m } = useI18n(prebillMessages);
  const amounts = prebill.totals !== null;
  const [sort, setSort] = useState<SortKey[]>([]);
  const key = sort[0];
  const field = key?.field === "net" && !amounts ? undefined : key?.field;
  const query = field ? `sort=${field}&dir=${key!.descending ? "desc" : "asc"}` : "sort=position";
  const keyset = useKeyset<PrebillSectionRow>(`/api/prebills/${prebill.id}/matters?${query}&pageSize=50`);
  const rows = keyset.page.status === "ok" ? keyset.page.data.items : null;
  if (keyset.page.status === "error") return <p className="text-sm text-destructive">{m.partError}</p>;
  if (rows && rows.length === 0 && !keyset.hasPrevious) return <EmptyState icon="folder_off" title={m.sectionsEmpty} />;
  return (
    <div className="flex flex-col gap-2">
      <Table data-testid="prebill-sections">
        <thead>
          <tr>
            <SortableTh
              field="position"
              label={m.matterCol}
              sort={sort}
              onSort={(k) => setSort(k.slice(0, 1))}
              isDefault={sort.length === 0}
            />
            <Th className="text-right">{m.linesCol}</Th>
            <SortableTh
              field="minutes"
              label={m.hours}
              sort={sort}
              onSort={(k) => setSort(k.slice(0, 1))}
              align="right"
            />
            {amounts && <Th className="text-right">{m.feesGross}</Th>}
            {amounts && <Th className="text-right">{m.discounts}</Th>}
            {amounts && (
              <SortableTh
                field="net"
                label={m.feesNet}
                sort={sort}
                onSort={(k) => setSort(k.slice(0, 1))}
                align="right"
              />
            )}
            <Th>
              <span className="sr-only">{m.actionOpen}</span>
            </Th>
          </tr>
        </thead>
        <tbody>
          {!rows && <SkeletonRows columns={amounts ? 7 : 4} rows={5} />}
          {rows?.map((s) => (
            <tr key={s.matterId} data-testid="prebill-section">
              <Td>
                <Link
                  to={`/prebills/${prebill.id}/matters/${s.matterId}`}
                  className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                >
                  {s.matterCode} · {s.matterTitle}
                </Link>
              </Td>
              <Td className="text-right tabular-nums">{s.lines}</Td>
              <Td className="text-right tabular-nums">{hours(s.minutes)}</Td>
              {amounts && <Td className="text-right tabular-nums">{amount(s.feesGross)}</Td>}
              {amounts && <Td className="text-right tabular-nums">{amount(s.discounts)}</Td>}
              {amounts && <Td className="text-right font-semibold tabular-nums">{amount(s.feesNet)}</Td>}
              <Td className="text-right">
                <Button asChild variant="outline" size="sm">
                  <Link to={`/prebills/${prebill.id}/matters/${s.matterId}`}>{m.actionOpen}</Link>
                </Button>
              </Td>
            </tr>
          ))}
        </tbody>
      </Table>
      <Pager m={m} keyset={keyset} />
    </div>
  );
}

/** *Profissionais*: per billed-as Professional and rate, by name, 50 a page. */
export function ProfessionalsTab({ prebill, amount, hours }: Shared) {
  const { m } = useI18n(prebillMessages);
  const amounts = prebill.totals !== null;
  const keyset = useKeyset<PrebillProfessional>(`/api/prebills/${prebill.id}/professionals?pageSize=50`);
  const rows = keyset.page.status === "ok" ? keyset.page.data.items : null;
  if (keyset.page.status === "error") return <p className="text-sm text-destructive">{m.partError}</p>;
  if (rows && rows.length === 0 && !keyset.hasPrevious)
    return <EmptyState icon="person_off" title={m.professionalsEmpty} />;
  return (
    <div className="flex flex-col gap-2">
      <Table data-testid="prebill-professionals">
        <thead>
          <tr>
            <Th>{m.lineProfessional}</Th>
            {amounts && <Th className="text-right">{m.lineRate}</Th>}
            <Th className="text-right">{m.linesCol}</Th>
            <Th className="text-right">{m.hours}</Th>
            {amounts && <Th className="text-right">{m.lineValue}</Th>}
          </tr>
        </thead>
        <tbody>
          {!rows && <SkeletonRows columns={amounts ? 5 : 3} rows={5} />}
          {rows?.map((p, n) => (
            // One row per Professional without amounts, per Professional and rate with them: the place on the page keeps keys unique.
            <tr key={`${p.professionalId}:${n}`}>
              <Td>{p.name ? `${p.initials ?? ""} · ${p.name}` : "—"}</Td>
              {amounts && (
                <Td className="text-right tabular-nums">{amount(p.rate, p.rateCurrency ?? prebill.currency)}</Td>
              )}
              <Td className="text-right tabular-nums">{p.lines}</Td>
              <Td className="text-right tabular-nums">{hours(p.minutes)}</Td>
              {amounts && <Td className="text-right tabular-nums">{amount(p.value)}</Td>}
            </tr>
          ))}
        </tbody>
      </Table>
      <Pager m={m} keyset={keyset} />
    </div>
  );
}

/**
 * *Pagadores*: the Payors' totals, by position or net, 50 a page. A row opens that Payor's terms and its part of each Matter,
 * fetched only then and paged (§3.8.9: the server splits the page's Matters on read).
 */
export function PayorsTab({ prebill, amount }: Shared) {
  const { m, number } = useI18n(prebillMessages);
  const amounts = prebill.totals !== null;
  const [byNet, setByNet] = useState(false);
  const [open, setOpen] = useState<number | null>(null);
  const keyset = useKeyset<PrebillPayor>(
    `/api/prebills/${prebill.id}/payors?${byNet && amounts ? "sort=net&dir=desc" : "sort=position"}`,
  );
  const rows = keyset.page.status === "ok" ? keyset.page.data.items : null;
  const percent = (v: number | null) => (v === null ? "—" : `${number(v, v % 1 === 0 ? 0 : 2)}%`);
  if (keyset.page.status === "error") return <p className="text-sm text-destructive">{m.partError}</p>;
  if (rows && rows.length === 0 && !keyset.hasPrevious) return <EmptyState icon="group_off" title={m.payorsEmpty} />;
  const sort: SortKey[] = byNet ? [{ field: "net", descending: true }] : [];
  return (
    <div className="flex flex-col gap-2">
      <Table data-testid="prebill-payors">
        <thead>
          <tr>
            <Th>{m.payorsTitle}</Th>
            <Th className="text-right">{m.share}</Th>
            <Th className="text-right">{m.ownDiscount}</Th>
            {amounts && <Th className="text-right">{m.gross}</Th>}
            {amounts && <Th className="text-right">{m.discounts}</Th>}
            {amounts && (
              <SortableTh field="net" label={m.net} sort={sort} onSort={(k) => setByNet(k.length > 0)} align="right" />
            )}
            <Th>
              <span className="sr-only">{m.showPayorMatters}</span>
            </Th>
          </tr>
        </thead>
        <tbody>
          {!rows && <SkeletonRows columns={amounts ? 7 : 4} rows={5} />}
          {rows?.map((p) => (
            <PayorRow
              key={p.payorId}
              prebill={prebill}
              payor={p}
              open={open === p.position}
              onToggle={() => setOpen((o) => (o === p.position ? null : p.position))}
              amount={amount}
              percent={percent}
              columns={amounts ? 7 : 4}
            />
          ))}
        </tbody>
      </Table>
      <Pager m={m} keyset={keyset} />
    </div>
  );
}

function PayorRow({
  prebill,
  payor,
  open,
  onToggle,
  amount,
  percent,
  columns,
}: {
  prebill: Prebill;
  payor: PrebillPayor;
  open: boolean;
  onToggle: () => void;
  amount: (value: number | null, currency?: string) => string;
  percent: (value: number | null) => string;
  columns: number;
}) {
  const { m, format } = useI18n(prebillMessages);
  const amounts = prebill.totals !== null;
  const name = payorLabel(payor, (n) => format(m.payorN, { n: String(n) }));
  const panel = `prebill-payor-${payor.position}`;
  return (
    <>
      <tr data-testid="prebill-payor">
        <Td>{name}</Td>
        <Td className="text-right tabular-nums">{percent(payor.share)}</Td>
        <Td className="text-right tabular-nums">{percent(payor.ownDiscountPercent)}</Td>
        {amounts && <Td className="text-right tabular-nums">{amount(payor.gross)}</Td>}
        {amounts && <Td className="text-right tabular-nums">{amount(payor.discounts)}</Td>}
        {amounts && <Td className="text-right font-semibold tabular-nums">{amount(payor.net)}</Td>}
        <Td className="text-right">
          <Button variant="outline" size="sm" aria-expanded={open} aria-controls={panel} onClick={onToggle}>
            <Icon name={open ? "expand_less" : "expand_more"} size="sm" />{" "}
            {open ? m.hidePayorMatters : m.showPayorMatters}
          </Button>
        </Td>
      </tr>
      {open && (
        <tr id={panel}>
          <td colSpan={columns} className="bg-muted/40 p-3">
            <PayorPanel prebill={prebill} payor={payor} name={name} amount={amount} />
          </td>
        </tr>
      )}
    </>
  );
}

/** One Payor opened: its terms (from the snapshot) and its part of each Matter, 50 at a time. */
function PayorPanel({
  prebill,
  payor,
  name,
  amount,
}: {
  prebill: Prebill;
  payor: PrebillPayor;
  name: string;
  amount: (value: number | null, currency?: string) => string;
}) {
  const { m, format } = useI18n(prebillMessages);
  const amounts = prebill.totals !== null;
  const detail = useGet<PrebillPayorDetail>(`/api/prebills/${prebill.id}/payors/${payor.position}`);
  const matters = useAppendPages<PrebillPayorMatter>(`/api/prebills/${prebill.id}/payors/${payor.position}/matters`);
  const terms = detail.status === "ok" ? detail.data.terms?.overrides : undefined;
  const origin = (o: string | undefined) => (o === "Payor" ? m.originPayor : m.originArrangement);
  const primary =
    detail.status === "ok" ? (detail.data.contacts.find((c) => c.primary) ?? detail.data.contacts[0]) : undefined;
  return (
    <div className="flex flex-col gap-3" data-testid="prebill-payor-panel">
      <section aria-label={format(m.payorTerms, { payor: name })}>
        <h3 className="text-xs font-semibold text-muted-foreground uppercase">
          {format(m.payorTerms, { payor: name })}
        </h3>
        {detail.status === "error" && <p className="text-sm text-destructive">{m.partError}</p>}
        {detail.status === "ok" && (
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-sm">
            <dt className="text-muted-foreground">{m.payorCurrency}</dt>
            <dd>
              {terms?.currency?.currencyCode ?? m.none} ({origin(terms?.currency?.origin)})
            </dd>
            <dt className="text-muted-foreground">{m.payorLanguage}</dt>
            <dd>
              {terms?.invoiceLanguage?.language ?? m.none} ({origin(terms?.invoiceLanguage?.origin)})
            </dd>
            <dt className="text-muted-foreground">{m.primaryContact}</dt>
            <dd>{primary?.name ?? m.none}</dd>
          </dl>
        )}
      </section>
      <section aria-label={format(m.payorMattersTitle, { payor: name })}>
        <h3 className="text-xs font-semibold text-muted-foreground uppercase">
          {format(m.payorMattersTitle, { payor: name })}
        </h3>
        {matters.error && <p className="text-sm text-destructive">{m.partError}</p>}
        <table className="w-full text-sm" data-testid="prebill-payor-matters">
          <thead>
            <tr className="text-xs text-muted-foreground">
              <th className="text-left font-normal">{m.matterCol}</th>
              {amounts && <th className="text-right font-normal">{m.gross}</th>}
              {amounts && <th className="text-right font-normal">{m.discounts}</th>}
              {amounts && <th className="text-right font-normal">{m.net}</th>}
            </tr>
          </thead>
          <tbody>
            {matters.items.map((r) => (
              <tr key={r.matterId}>
                <td>
                  <Link
                    to={`/prebills/${prebill.id}/matters/${r.matterId}`}
                    className="text-[var(--ds-foreground-brand)] hover:underline"
                  >
                    {r.matterCode} · {r.matterTitle}
                  </Link>
                </td>
                {amounts && <td className="text-right tabular-nums">{amount(r.gross)}</td>}
                {amounts && <td className="text-right tabular-nums">{amount(r.discounts)}</td>}
                {amounts && <td className="text-right tabular-nums">{amount(r.net)}</td>}
              </tr>
            ))}
          </tbody>
        </table>
        {matters.hasMore && (
          <Button variant="outline" size="sm" className="mt-2" disabled={matters.loading} onClick={matters.more}>
            {m.loadMore}
          </Button>
        )}
      </section>
    </div>
  );
}

/** *Histórico*: newest first, 50 at a time with *Carregar mais*. */
export function HistoryTab({ prebill, version }: { prebill: Prebill; version: number }) {
  const { m, dateTime } = useI18n(prebillMessages);
  return <HistoryList key={`${prebill.id}-${version}`} prebillId={prebill.id} m={m} dateTime={dateTime} />;
}

function HistoryList({
  prebillId,
  m,
  dateTime,
}: {
  prebillId: string;
  m: PrebillMessages;
  dateTime: (iso: string) => string;
}) {
  const history = useAppendPages<PrebillEvent>(`/api/prebills/${prebillId}/history`);
  if (history.error) return <p className="text-sm text-destructive">{m.partError}</p>;
  if (!history.loading && history.items.length === 0)
    return <p className="text-sm text-muted-foreground">{m.historyEmpty}</p>;
  return (
    <div className="flex flex-col gap-2">
      <ol className="flex flex-col gap-2 text-sm" data-testid="prebill-history">
        {history.items.map((e, n) => (
          <li key={n} className="border-l-2 pl-3">
            <span className="font-semibold">{m[`event.${e.kind}`]}</span>{" "}
            <span className="text-muted-foreground">
              {dateTime(e.at)} · {e.by}
            </span>
            {e.reason && <span className="block">{e.reason}</span>}
          </li>
        ))}
      </ol>
      {history.hasMore && (
        <Button variant="outline" size="sm" className="self-start" disabled={history.loading} onClick={history.more}>
          {m.loadMore}
        </Button>
      )}
    </div>
  );
}
