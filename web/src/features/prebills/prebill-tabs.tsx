import { useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";

import { GridFilter } from "@/components/list/grid-filter";
import { EmptyState, KeysetPager, ListError, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import type { FilterField, SortKey } from "@/components/list/list-query";
import { SortableTh, SortButton } from "@/components/list/sort-filter";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { entryLabel, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";
import { useI18n } from "@/i18n/i18n";

import {
  isOpenPrebill,
  payorLabel,
  PREBILL_EVENT_KINDS,
  SECTION_STATES,
  sectionWhyNot,
  type Prebill,
  type PrebillState,
  type PrebillEvent,
  type PrebillPayor,
  type PrebillPayorDetail,
  type PrebillPayorMatter,
  type PrebillSectionRow,
} from "./api";
import { editMessages } from "./edit-messages";
import { useGridQuery } from "./grid-query";
import { prebillMessages, type PrebillMessages } from "./messages";
import { panelMessages } from "./panel-messages";
import { reviewMessages } from "./review-messages";
import { actError, useReviewPermissions, whyText } from "./review";
import { DelegateDialog, SectionStateBadge, TextDialog } from "./section-review";
import { useGet } from "./use-get";
import { useAppendPages, useKeyset } from "./use-keyset";

type Shared = {
  prebill: Prebill;
  amount: (value: number | null, currency?: string) => string;
  hours: (minutes: number) => string;
  /** The User's Professional (null: none). */
  me?: string | null;
  /** After an act changed sections (the workspace's navigator reads them again). */
  onChanged?: () => void;
};

/**
 * *Anteriores* / *Próximas* and the position ("51–100 de 120") of a keyset table, 50 a page, in the data page's footer: always on
 * screen (docs/ux/reference-patterns.md, "One scroll level").
 */
function Pager({
  m,
  keyset,
  total,
}: {
  m: PrebillMessages;
  keyset: {
    depth: number;
    page: { status: string; data?: { items: readonly unknown[] } };
    hasPrevious: boolean;
    hasNext: boolean;
    previous: () => void;
    next: () => void;
  };
  /** Known only when the list isn't filtered. */
  total?: number | null;
}) {
  if (keyset.page.status !== "ok") return null;
  return (
    <KeysetPager
      label={m.pages}
      from={keyset.depth * TAB_PAGE + 1}
      shown={keyset.page.data?.items.length ?? 0}
      total={total}
      hasPrevious={keyset.hasPrevious}
      hasNext={keyset.hasNext}
      onPrevious={keyset.previous}
      onNext={keyset.next}
      previousLabel={m.newer}
      nextLabel={m.older}
    />
  );
}

/** The tabs' page size (their requests ask pageSize=50). */
const TAB_PAGE = 50;

/**
 * *Casos*: the sections, 50 a page, sorted by the server (code order, hours or net; net only with amounts, since the order
 * alone would tell them), filtered by review state and reviewer (*Meus casos*, *Sem revisor*). Each opens its own page with its
 * lines; the row's *Ações* conclude, delegate or return it; checkboxes conclude or delegate many at once, each answered on its own
 * (docs/specs/prebill-review.md §3.2, §3.15).
 */
export function SectionsTab({ prebill, amount, hours, me = null, onChanged }: Shared) {
  const { m, format, count } = useI18n(prebillMessages);
  const { m: r } = useI18n(reviewMessages);
  const api = useApiClient();
  const navigate = useNavigate();
  const permissions = useReviewPermissions();
  const { confirm, dialog: confirmDialog } = useConfirm();
  const amounts = prebill.totals !== null;
  const [search, setSearch] = useSearchParams();
  const stateFilter = search.get("sectionState") ?? "";
  const reviewerFilter = search.get("reviewer") ?? "";
  const [sort, setSort] = useState<SortKey[]>([]);
  const [version, setVersion] = useState(0);
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [dialog, setDialog] = useState<null | { kind: "return" | "delegate"; rows: PrebillSectionRow[] }>(null);
  const [banner, setBanner] = useState<{ text: string; error: boolean } | null>(null);
  const key = sort[0];
  const field = key?.field === "net" && !amounts ? undefined : key?.field;
  const query = [
    field ? `sort=${field}&dir=${key!.descending ? "desc" : "asc"}` : "sort=position",
    stateFilter ? `state=${encodeURIComponent(stateFilter)}` : "",
    reviewerFilter ? `reviewer=${encodeURIComponent(reviewerFilter)}` : "",
  ]
    .filter(Boolean)
    .join("&");
  const keyset = useKeyset<PrebillSectionRow>(`/api/prebills/${prebill.id}/matters?${query}&pageSize=50`, version);
  const rows = keyset.page.status === "ok" ? keyset.page.data.items : null;
  const prebillOpen = isOpenPrebill(prebill.state);

  function filter(name: "sectionState" | "reviewer", value: string) {
    const next = new URLSearchParams(search);
    if (value) next.set(name, value);
    else next.delete(name);
    setSearch(next, { replace: true });
    setSelected(new Set());
  }

  /** Concluding marks entries Reviewed, which reopening doesn't undo: always asked first, naming how many sections. */
  async function conclude(targets: PrebillSectionRow[]) {
    const ok = await confirm({
      title: format(r.concludeConfirmTitle, { n: count(targets.length) }),
      description: r.concludeConfirmBody,
      confirmLabel: r.conclude,
    });
    if (ok) await bulk("conclude", targets);
  }

  async function bulk(
    action: "conclude" | "delegate" | "return",
    targets: PrebillSectionRow[],
    body: Record<string, unknown> = {},
  ) {
    if (targets.length === 1) {
      const t = targets[0]!;
      const res = await api.post<{ prebillState: PrebillState }>(
        `/api/prebills/${prebill.id}/sections/${t.matterId}/${action}`,
        { contentVersion: t.review?.contentVersion, ...body },
        { "Idempotency-Key": crypto.randomUUID() },
      );
      setBanner(
        res.ok
          ? { text: format(r.saved, { action: actionLabel(action), code: t.matterCode }), error: false }
          : { text: actError(r, res), error: true },
      );
      if (!res.ok && res.status === 422) return false;
    } else {
      const res = await api.post<{ done: number; refused: number }>(`/api/prebills/${prebill.id}/sections/${action}`, {
        matterIds: targets.map((t) => t.matterId),
        ...body,
      });
      setBanner(
        res.ok
          ? {
              text: format(action === "delegate" ? r.bulkDelegated : r.bulkDone, {
                done: count(res.data.done),
                refused: count(res.data.refused),
              }),
              error: res.data.refused > 0,
            }
          : { text: actError(r, res), error: true },
      );
      if (!res.ok && res.status === 422) return false;
    }
    setSelected(new Set());
    setVersion((v) => v + 1);
    onChanged?.();
    return true;
  }

  function actionLabel(action: "conclude" | "delegate" | "return") {
    return action === "conclude" ? r.conclude : action === "delegate" ? r.delegate : r.returnToReviewer;
  }

  const chosen = rows?.filter((s) => selected.has(s.matterId)) ?? [];
  const toggle = (id: string) =>
    setSelected((old) => {
      const next = new Set(old);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  if (keyset.page.status === "error") return <p className="text-sm text-destructive">{m.partError}</p>;
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-end gap-3" data-tour="prebill-sections-filters">
        <Field id="sections-state" label={r.filterState} help={r.filterStateHelp}>
          <Select
            value={stateFilter}
            onChange={(e) => filter("sectionState", e.target.value)}
            data-testid="sections-state-filter"
          >
            <option value="">{r.filterAll}</option>
            <option value="open">{r.filterOpen}</option>
            {SECTION_STATES.map((st) => (
              <option key={st} value={st}>
                {r[`sectionState.${st}`]}
              </option>
            ))}
          </Select>
        </Field>
        <Field id="sections-reviewer" label={r.filterReviewer} help={r.filterReviewerHelp}>
          <Select
            value={reviewerFilter}
            onChange={(e) => filter("reviewer", e.target.value)}
            data-testid="sections-reviewer-filter"
          >
            <option value="">{r.filterAnyone}</option>
            <option value="me">{r.filterMine}</option>
            <option value="none">{r.noReviewer}</option>
          </Select>
        </Field>
        {chosen.length > 0 && (
          <div
            className="flex flex-wrap items-center gap-2"
            role="group"
            data-tour="prebill-sections-bulk"
            aria-label={format(r.selected, { n: count(chosen.length) })}
          >
            <span className="text-sm">{format(r.selected, { n: count(chosen.length) })}</span>
            <Button
              size="sm"
              variant="outline"
              disabled={!prebillOpen}
              onClick={() => void conclude(chosen)}
              data-testid="sections-bulk-conclude"
            >
              <Icon name="task_alt" size="sm" /> {r.bulkConclude}
            </Button>
            <Button
              size="sm"
              variant="outline"
              disabled={!prebillOpen}
              title={prebillOpen ? undefined : r.whyNotInReview}
              onClick={() => setDialog({ kind: "delegate", rows: chosen })}
              data-testid="sections-bulk-delegate"
            >
              <Icon name="forward" size="sm" /> {r.bulkDelegate}
            </Button>
          </div>
        )}
      </div>
      {banner && (
        <div role="status" data-testid="sections-banner">
          <Banner error={banner.error}>{banner.text}</Banner>
        </div>
      )}
      {rows && rows.length === 0 && !keyset.hasPrevious ? (
        stateFilter || reviewerFilter ? (
          <EmptyState icon="filter_alt_off" title={r.sectionsFilteredEmpty} body={r.sectionsFilteredEmptyBody} />
        ) : (
          <EmptyState icon="folder_off" title={m.sectionsEmpty} />
        )
      ) : (
        <Table scroll="page" data-testid="prebill-sections">
          <thead>
            <tr>
              <Th>
                <input
                  type="checkbox"
                  data-tour="prebill-sections-select"
                  title={r.selectHelp}
                  aria-label={r.selectPage}
                  checked={!!rows && rows.length > 0 && rows.every((x) => selected.has(x.matterId))}
                  onChange={(e) =>
                    setSelected(e.target.checked && rows ? new Set(rows.map((x) => x.matterId)) : new Set())
                  }
                />
              </Th>
              <SortableTh
                field="position"
                label={m.matterCol}
                sort={sort}
                onSort={(k) => setSort(k.slice(0, 1))}
                isDefault={sort.length === 0}
              />
              <Th>{r.reviewer}</Th>
              <Th>{r.sectionStateCol}</Th>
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
            {!rows && <SkeletonRows columns={amounts ? 10 : 7} rows={5} />}
            {rows?.map((s) => {
              const why = (action: "conclude" | "delegate" | "return") => {
                const reason = s.review ? sectionWhyNot(action, s.review, prebillOpen, permissions, me) : "notInReview";
                return reason ? whyText(r, reason) : undefined;
              };
              return (
                <tr key={s.matterId} data-testid="prebill-section">
                  <Td>
                    <input
                      type="checkbox"
                      aria-label={format(r.selectSection, { code: s.matterCode })}
                      checked={selected.has(s.matterId)}
                      onChange={() => toggle(s.matterId)}
                    />
                  </Td>
                  <Td>
                    <Link
                      to={`/prebills/${prebill.id}/matters/${s.matterId}`}
                      className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                    >
                      {s.matterCode} · {s.matterTitle}
                    </Link>
                  </Td>
                  <Td className="text-sm" data-testid="section-reviewer-cell">
                    {s.review?.reviewerName
                      ? `${s.review.reviewerInitials ?? ""} · ${s.review.reviewerName}`
                      : r.noReviewer}
                  </Td>
                  <Td>{s.review && <SectionStateBadge state={s.review.state} />}</Td>
                  <Td className="text-right tabular-nums">{count(s.lines)}</Td>
                  <Td className="text-right tabular-nums">{hours(s.minutes)}</Td>
                  {amounts && <Td className="text-right tabular-nums">{amount(s.feesGross)}</Td>}
                  {amounts && <Td className="text-right tabular-nums">{amount(s.discounts)}</Td>}
                  {amounts && <Td className="text-right font-semibold tabular-nums">{amount(s.feesNet)}</Td>}
                  <Td className="text-right">
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent align="end">
                        <DropdownMenuItem onSelect={() => navigate(`/prebills/${prebill.id}/matters/${s.matterId}`)}>
                          <Icon name="open_in_new" size="sm" /> {m.actionOpen}
                        </DropdownMenuItem>
                        <DropdownMenuItem
                          disabled={!!why("conclude")}
                          reason={why("conclude")}
                          onSelect={() => void conclude([s])}
                        >
                          <Icon name="task_alt" size="sm" /> {r.conclude}
                        </DropdownMenuItem>
                        <DropdownMenuItem
                          disabled={!!why("delegate")}
                          reason={why("delegate")}
                          onSelect={() => setDialog({ kind: "delegate", rows: [s] })}
                        >
                          <Icon name="forward" size="sm" /> {r.delegate}
                        </DropdownMenuItem>
                        <DropdownMenuItem
                          disabled={!!why("return")}
                          reason={why("return")}
                          onSelect={() => setDialog({ kind: "return", rows: [s] })}
                        >
                          <Icon name="reply" size="sm" /> {r.returnToReviewer}
                        </DropdownMenuItem>
                      </DropdownMenuContent>
                    </DropdownMenu>
                  </Td>
                </tr>
              );
            })}
          </tbody>
        </Table>
      )}
      <Pager m={m} keyset={keyset} total={stateFilter || reviewerFilter ? null : prebill.matters} />
      {confirmDialog}
      {dialog?.kind === "delegate" && (
        <DelegateDialog
          title={
            dialog.rows.length === 1
              ? format(r.delegateTitle, { code: dialog.rows[0]!.matterCode })
              : format(r.bulkDelegateTitle, { n: count(dialog.rows.length) })
          }
          onClose={() => setDialog(null)}
          onSubmit={(professionalId, reason) => bulk("delegate", dialog.rows, { professionalId, reason })}
        />
      )}
      {dialog?.kind === "return" && (
        <TextDialog
          title={format(r.returnTitle, { code: dialog.rows[0]!.matterCode })}
          label={r.instruction}
          help={r.instructionHelp}
          confirmLabel={r.returnToReviewer}
          onClose={() => setDialog(null)}
          onSubmit={(text) => bulk("return", dialog.rows, { instruction: text })}
          m={r}
        />
      )}
    </div>
  );
}

/**
 * *Pagadores*: the Payors' totals, by position or net, 50 a page. A row opens that Payor's terms and its part of each Matter,
 * fetched only then and paged (§3.8.9: the server splits the page's Matters on read).
 */
/**
 * *Pagadores*: the Payors' totals, 50 a page. A header click sorts (again reverses, a third time clears; Shift+click adds one) and
 * "Filtrar" adds conditions shown as chips (ux-v2 §6 "Other grids", step 8c): the server sorts and filters every Payor of the
 * Pre-bill; the amounts only with `billing.view-amounts`. The state is in the address (`gsort`, `gf`).
 */
export function PayorsTab({ prebill, amount }: Shared) {
  const { m, number, locale } = useI18n(prebillMessages);
  const { m: p } = useI18n(panelMessages);
  const amounts = prebill.totals !== null;
  const view = useGridQuery("g");
  const [open, setOpen] = useState<number | null>(null);
  const keyset = useKeyset<PrebillPayor, { rows?: number | null }>(
    `/api/prebills/${prebill.id}/payors${view.api ? `?${view.api}` : ""}`,
  );
  // The billing offices for the filter: a firm has a few dozen, read once.
  const offices = useGet<ReferenceEntryPage>("/api/reference-lists/offices?pageSize=100&sort=name");
  const officeEntries = offices.status === "ok" ? offices.data.items : [];
  const fields: FilterField[] = [
    { key: "payor", label: p["payorSort.payor"], type: "text" },
    { key: "share", label: p["payorFilter.share"], type: "number" },
    { key: "ownDiscount", label: m.ownDiscount, type: "number" },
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
    ...(amounts
      ? [
          { key: "gross", label: m.gross, type: "number" as const },
          { key: "discounts", label: m.discounts, type: "number" as const },
          { key: "net", label: p["payorFilter.net"], type: "number" as const },
        ]
      : []),
  ];
  const page = keyset.page.status === "ok" ? keyset.page.data : null;
  const rows = page?.items ?? null;
  const percent = (v: number | null) => (v === null ? "—" : `${number(v, v % 1 === 0 ? 0 : 2)}%`);
  const th = (field: string, label: string, right = true) => (
    <SortableTh field={field} label={label} sort={view.sort} onSort={view.setSort} align={right ? "right" : "left"} />
  );
  if (keyset.page.status === "error")
    // A sort or filter the server refuses (a link from another version, an amount without the permission): words and a way out.
    return view.active ? (
      <div className="text-sm" data-testid="payors-refused">
        <ListError message={`HTTP ${keyset.page.httpStatus}`} onClear={view.clear} />
      </div>
    ) : (
      <p className="text-sm text-destructive">{m.partError}</p>
    );
  if (rows && rows.length === 0 && !keyset.hasPrevious && view.conditions.length === 0)
    return <EmptyState icon="group_off" title={m.payorsEmpty} />;
  return (
    <div className="flex flex-col gap-2">
      <GridFilter
        fields={fields}
        conditions={view.conditions}
        onChange={view.setConditions}
        tour="prebill-payors-filter"
      />
      {rows && rows.length === 0 && !keyset.hasPrevious ? (
        <EmptyState icon="filter_alt_off" title={p.payorsEmptyFilter} />
      ) : (
        <Table scroll="page" data-testid="prebill-payors">
          <thead>
            <tr>
              {th("payor", m.payorsTitle, false)}
              {th("share", m.share)}
              {th("ownDiscount", m.ownDiscount)}
              {amounts && th("gross", m.gross)}
              {amounts && th("discounts", m.discounts)}
              {amounts && th("net", m.net)}
              <Th>
                <span className="sr-only">{m.showPayorMatters}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {!rows && <SkeletonRows columns={amounts ? 7 : 4} rows={5} />}
            {rows?.map((row) => (
              <PayorRow
                key={row.payorId}
                prebill={prebill}
                payor={row}
                open={open === row.position}
                onToggle={() => setOpen((o) => (o === row.position ? null : row.position))}
                amount={amount}
                percent={percent}
                columns={amounts ? 7 : 4}
              />
            ))}
          </tbody>
        </Table>
      )}
      <Pager m={m} keyset={keyset} total={page?.rows ?? prebill.payors} />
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
        {amounts && (
          <Td className="text-right font-semibold tabular-nums">
            {amount(payor.net)}
            {payor.currency && payor.netInCurrency != null && (
              <span
                className="block text-xs font-normal text-muted-foreground"
                title={m.payorNetInCurrency}
                data-testid="prebill-payor-net-currency"
              >
                {amount(payor.netInCurrency, payor.currency)}
              </span>
            )}
          </Td>
        )}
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

/**
 * *Histórico*: newest first, 50 at a time with *Carregar mais*. Sorted by when, event or who, and filtered by event and who, on the
 * server over the whole history (ux-v2 §6 "Other grids", step 8c); the state is in the address (`hsort`, `hf`).
 */
export function HistoryTab({ prebill, version }: { prebill: Prebill; version: number }) {
  const { m, dateTime } = useI18n(prebillMessages);
  const view = useGridQuery("h");
  const fields: FilterField[] = [
    {
      key: "kind",
      label: m.historyKind,
      type: "enum",
      options: PREBILL_EVENT_KINDS.map((k) => ({ value: k, label: m[`event.${k}`] })),
    },
    { key: "by", label: m.historyBy, type: "text" },
  ];
  const columns = [
    { field: "at", label: m.historyAt },
    { field: "kind", label: m.historyKind },
    { field: "by", label: m.historyBy },
  ];
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1" data-tour="prebill-history-view">
        <div
          role="group"
          aria-label={m.sortLabel}
          className="flex flex-wrap items-center gap-x-2 text-xs text-muted-foreground"
          data-testid="history-sort"
        >
          <span aria-hidden>{m.sortLabel}:</span>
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
        <GridFilter fields={fields} conditions={view.conditions} onChange={view.setConditions} />
      </div>
      <HistoryList
        key={`${prebill.id}-${version}-${view.api}`}
        path={`/api/prebills/${prebill.id}/history${view.api ? `?${view.api}` : ""}`}
        arranged={view.active}
        filtered={view.conditions.length > 0}
        clear={view.clear}
        m={m}
        dateTime={dateTime}
      />
    </div>
  );
}

function HistoryList({
  path,
  arranged,
  filtered,
  clear,
  m,
  dateTime,
}: {
  path: string;
  /** Sorted or filtered: a refused link gets its words and a way out. */
  arranged: boolean;
  /** Filtered by a condition: an empty list means no match. */
  filtered: boolean;
  clear: () => void;
  m: PrebillMessages;
  dateTime: (iso: string) => string;
}) {
  const history = useAppendPages<PrebillEvent>(path);
  if (history.error)
    // A sort or filter the server refuses (a link from another version): words and a way out.
    return arranged ? (
      <ListError message={`HTTP ${history.errorStatus ?? 0}`} onClear={clear} />
    ) : (
      <p className="text-sm text-destructive">{m.partError}</p>
    );
  if (!history.loading && history.items.length === 0)
    return (
      <p className="text-sm text-muted-foreground" data-testid="history-empty">
        {filtered ? m.historyEmptyFilter : m.historyEmpty}
      </p>
    );
  return (
    <div className="flex flex-col gap-2">
      <ol className="flex flex-col gap-2 text-sm" data-testid="prebill-history">
        {history.items.map((e) => (
          <li key={e.id} className="border-l-2 pl-3">
            <span className="font-semibold">{m[`event.${e.kind}`]}</span>{" "}
            {e.kind === "Forwarded" && <ForwardedTo detail={e.detail} />}
            <span className="text-muted-foreground">
              {dateTime(e.at)} · {e.by}
            </span>
            {e.kind === "Edited" && <EditedSummary detail={e.detail} />}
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

/** Where a *Forwarded* event sent the Pre-bill, from its detail's `after` state: to a Draft Invoice or straight to invoicing. */
function ForwardedTo({ detail }: { detail: string | null }) {
  const { m } = useI18n(reviewMessages);
  let after: string | undefined;
  try {
    after = detail ? (JSON.parse(detail) as { after?: string }).after : undefined;
  } catch {
    return null;
  }
  const label =
    after === "ForwardedDraft" ? m.stateForwardedDraft : after === "ForwardedInvoice" ? m.stateForwardedInvoice : null;
  return label ? <span className="text-muted-foreground">({label}) </span> : null;
}

/** What an *Edited* event changed, in words: the action and how many entries ("Zerar · 3 lançamentos"). */
function EditedSummary({ detail }: { detail: string | null }) {
  const { m, format } = useI18n(editMessages);
  let parsed: { action?: string; lines?: number } = {};
  try {
    parsed = detail ? (JSON.parse(detail) as typeof parsed) : {};
  } catch {
    return null;
  }
  const key = `action.${parsed.action}` as keyof typeof m;
  if (!parsed.action || !(key in m)) return null;
  return <span className="block">{format(m.editedSummary, { action: m[key], n: String(parsed.lines ?? 0) })}</span>;
}
