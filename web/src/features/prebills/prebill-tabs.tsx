import { useId, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";

import { EmptyState, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import type { SortKey } from "@/components/list/list-query";
import { SortableTh } from "@/components/list/sort-filter";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";

import {
  isOpenPrebill,
  payorLabel,
  SECTION_STATES,
  sectionWhyNot,
  type Prebill,
  type PrebillState,
  type PrebillEvent,
  type PrebillPayor,
  type PrebillPayorDetail,
  type PrebillPayorMatter,
  type PrebillProfessional,
  type PrebillSectionRow,
} from "./api";
import { editMessages } from "./edit-messages";
import { prebillMessages, type PrebillMessages } from "./messages";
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
};

/** *Anteriores* / *Próximas* under a keyset table, shown only when there is somewhere to go. */
function Pager({
  m,
  keyset,
}: {
  m: PrebillMessages;
  keyset: { hasPrevious: boolean; hasNext: boolean; previous: () => void; next: () => void };
}) {
  const { m: lm } = useI18n(listMessages);
  const id = useId();
  if (!keyset.hasPrevious && !keyset.hasNext) return null;
  return (
    <nav className="flex items-center justify-end gap-2 text-sm" aria-label={m.pages}>
      <span title={keyset.hasPrevious ? undefined : lm.onFirstPage}>
        <Button
          variant="outline"
          size="sm"
          disabled={!keyset.hasPrevious}
          aria-describedby={keyset.hasPrevious ? undefined : `${id}-first`}
          onClick={keyset.previous}
        >
          {m.newer}
        </Button>
      </span>
      <span title={keyset.hasNext ? undefined : lm.onLastPage}>
        <Button
          variant="outline"
          size="sm"
          disabled={!keyset.hasNext}
          aria-describedby={keyset.hasNext ? undefined : `${id}-last`}
          onClick={keyset.next}
        >
          {m.older}
        </Button>
      </span>
      <span id={`${id}-first`} className="sr-only">
        {lm.onFirstPage}
      </span>
      <span id={`${id}-last`} className="sr-only">
        {lm.onLastPage}
      </span>
    </nav>
  );
}

/**
 * *Casos*: the sections, 50 a page, sorted by the server (code order, hours or net; net only with amounts, since the order
 * alone would tell them), filtered by review state and reviewer (*Meus casos*, *Sem revisor*). Each opens its own page with its
 * lines; the row's *Ações* conclude, delegate or return it; checkboxes conclude or delegate many at once, each answered on its own
 * (docs/specs/prebill-review.md §3.2, §3.15).
 */
export function SectionsTab({ prebill, amount, hours, me = null }: Shared) {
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
        <Table data-testid="prebill-sections">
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
      <Pager m={m} keyset={keyset} />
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

/** *Profissionais*: per billed-as Professional and rate, by name, 50 a page. */
export function ProfessionalsTab({ prebill, amount, hours }: Shared) {
  const { m, count } = useI18n(prebillMessages);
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
              <Td className="text-right tabular-nums">{count(p.lines)}</Td>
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
