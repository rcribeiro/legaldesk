import { GridFilter } from "@/components/list/grid-filter";
import type { FilterField } from "@/components/list/list-query";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { EmptyState, KeysetPager, ListError, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { Link } from "react-router";

import type { Prebill, PrebillProfessional, PrebillProfessionalTotals } from "./api";
import { editTotalMessages } from "./edit-total-messages";
import { EDIT_TOTAL_ITEM, EditTotalMenuLabel } from "./edit-total-trigger";
import { prebillMessages } from "./messages";
import { useGridQuery } from "./grid-query";
import { professionalsMessages } from "./professionals-messages";
import { useKeyset } from "./use-keyset";

/** The tab's page size (the request asks pageSize=50). */
const PAGE = 50;

/**
 * *Profissionais*: the per-Professional summary (docs/specs/prebill-review-ux-v2.md §3.1; LegalDesk 12 "Resumo dos Profissionais"):
 * per Category and billed-as Professional, and per rate with `billing.view-amounts`, the entries, Worked and Billable Time, their values
 * at the rate and each row's share; the totals row is the whole Pre-bill's (the server sends it with every page). Without amounts the
 * rate and money columns are left out and the share is of the hours, with a line saying why. 50 a page, keyset; CSV of every row.
 * A header click sorts by the column (again reverses, a third time clears; Shift+click adds one), and "Filtrar" adds conditions
 * shown as chips (ux-v2 §6 "Other grids"): the server sorts and filters the whole Pre-bill's rows, the totals row then sums the
 * rows kept, and the Export takes the same view. The state is in the address (`psort`, `pf`).
 */
export function ProfessionalsTab({
  prebill,
  amount,
  hours,
  version = 0,
  editTotal,
}: {
  prebill: Prebill;
  amount: (value: number | null, currency?: string) => string;
  hours: (minutes: number) => string;
  /** Changes after an edit: the page is read again. */
  version?: unknown;
  /** The row's Ações › Editar total… (docs/specs/prebill-review.md §3.5): why not (undefined: allowed) and how to open it. */
  /** `why`: why this row's Edit Total is disabled (undefined: enabled). */
  editTotal?: { why: (row: PrebillProfessional) => string | undefined; open: (row: PrebillProfessional) => void };
}) {
  const { m: pm } = useI18n(prebillMessages);
  const { m, count, number, format } = useI18n(professionalsMessages);
  const { m: et } = useI18n(editTotalMessages);
  const { m: lm } = useI18n(listMessages);
  const amounts = prebill.totals !== null;
  const view = useGridQuery("p");
  const keyset = useKeyset<PrebillProfessional, { totals?: PrebillProfessionalTotals }>(
    `/api/prebills/${prebill.id}/professionals?pageSize=${PAGE}${view.api ? `&${view.api}` : ""}`,
    version,
  );
  const filtered = view.conditions.length > 0;
  const fields: FilterField[] = [
    { key: "professional", label: m.professional, type: "text" },
    { key: "category", label: m.category, type: "text", nullable: true },
    ...(amounts ? [{ key: "rate", label: m.rate, type: "number" as const }] : []),
    { key: "lines", label: m.linesTitle, type: "number" },
    { key: "workedHours", label: m.workedHours, type: "number" },
    { key: "hours", label: m.hours, type: "number" },
    ...(amounts ? [{ key: "value", label: m.value, type: "number" as const }] : []),
    { key: "share", label: m.share, type: "number" },
  ];
  const th = (field: string, label: string, title?: string, right = true) => (
    <SortableTh
      field={field}
      label={label}
      title={title}
      sort={view.sort}
      onSort={view.setSort}
      align={right ? "right" : "left"}
    />
  );
  const page = keyset.page.status === "ok" ? keyset.page.data : null;
  const rows = page?.items ?? null;
  const totals = page?.totals ?? null;
  const share = (value: number | null) => (value === null ? "—" : `${number(value, 2)} %`);
  const columns = (amounts ? 9 : 6) + (editTotal ? 1 : 0);

  if (keyset.page.status === "error")
    // A sort or filter the server refuses (a link from another version, a value column without amounts): words and a way out.
    return view.active ? (
      <div className="text-sm" data-testid="professionals-refused">
        <ListError message={`HTTP ${keyset.page.httpStatus}`} onClear={view.clear} />
      </div>
    ) : (
      <p className="text-sm text-destructive">{pm.partError}</p>
    );
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <GridFilter
          fields={fields}
          conditions={view.conditions}
          onChange={view.setConditions}
          tour="prebill-professionals-filter"
        />
        <p className="text-sm text-muted-foreground" data-testid="professionals-no-amounts">
          {amounts ? null : m.noAmounts}
        </p>
        <span data-tour="prebill-professionals-export">
          <ExportButton
            list="prebill-professionals"
            query={`prebillId=${prebill.id}${view.api ? `&${view.api}` : ""}`}
            count={totals?.rows ?? null}
            label={m.export}
          />
        </span>
      </div>
      {rows && rows.length === 0 && !keyset.hasPrevious ? (
        filtered ? (
          <EmptyState icon="filter_alt_off" title={m.emptyFilter} body={m.emptyFilterBody} />
        ) : (
          <EmptyState icon="person_off" title={m.empty} body={m.emptyBody} />
        )
      ) : (
        <Table scroll="page" data-testid="prebill-professionals" data-tour="prebill-professionals-table">
          <thead>
            <tr>
              {th("category", m.category, undefined, false)}
              {th("professional", m.professional, undefined, false)}
              {amounts && th("rate", m.rate)}
              {th("lines", m.lines, m.linesTitle)}
              {th("workedHours", m.worked, m.workedTitle)}
              {amounts && th("workedValue", m.workedValue, m.workedValueTitle)}
              {th("hours", m.billable, m.billableTitle)}
              {amounts && th("value", m.value, m.valueTitle)}
              {th(
                "share",
                amounts ? m.shareOfValue : m.shareOfHours,
                amounts ? m.shareOfValueTitle : m.shareOfHoursTitle,
              )}
              {editTotal && (
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              )}
            </tr>
          </thead>
          <tbody>
            {!rows && <SkeletonRows columns={columns} rows={5} />}
            {rows?.map((p, n) => (
              // One row per Category and Professional without amounts, and per rate with them: the place on the page keeps keys unique.
              <tr key={`${p.professionalId}:${p.categoryId ?? "-"}:${n}`} data-testid="prebill-professional">
                <Td className="text-sm">{p.categoryName ?? m.categoryNone}</Td>
                <Td>
                  {/* The row's entries: Todos os casos › Lançamentos filtered to this billed-as Professional and Category (§6, 8b1). */}
                  <Link
                    to={entriesOf(prebill.id, p)}
                    className="text-[var(--ds-foreground-brand)] hover:underline"
                    title={format(m.entriesOf, { name: p.name ?? "—" })}
                    aria-label={format(m.entriesOf, { name: p.name ?? "—" })}
                    data-testid="professional-entries"
                    data-tour={n === 0 ? "prebill-professional-entries" : undefined}
                  >
                    {p.name ? `${p.initials ?? ""} · ${p.name}` : "—"}
                  </Link>
                </Td>
                {amounts && (
                  <Td className="text-right tabular-nums">{amount(p.rate, p.rateCurrency ?? prebill.currency)}</Td>
                )}
                <Td className="text-right tabular-nums">{count(p.lines)}</Td>
                <Td className="text-right tabular-nums">{hours(p.workedMinutes)}</Td>
                {amounts && <Td className="text-right tabular-nums">{amount(p.workedValue)}</Td>}
                <Td className="text-right tabular-nums">{hours(p.minutes)}</Td>
                {amounts && <Td className="text-right font-semibold tabular-nums">{amount(p.value)}</Td>}
                <Td className="text-right tabular-nums">{share(p.share)}</Td>
                {editTotal && (
                  <Td className="text-right" data-tour={n === 0 ? "prebill-professional-actions" : undefined}>
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem
                          disabled={editTotal.why(p) !== undefined}
                          reason={editTotal.why(p)}
                          onSelect={() => editTotal.open(p)}
                          className={EDIT_TOTAL_ITEM}
                          data-testid="professional-edit-total"
                        >
                          <Icon name="calculate" size="sm" />{" "}
                          <EditTotalMenuLabel label={et["menu.professional"]} why={editTotal.why(p)} />
                        </DropdownMenuItem>
                      </DropdownMenuContent>
                    </DropdownMenu>
                  </Td>
                )}
              </tr>
            ))}
          </tbody>
          {totals && rows && rows.length > 0 && (
            <tfoot>
              <tr
                className="border-t-2 font-semibold"
                data-testid="prebill-professionals-total"
                title={filtered ? m.totalFilteredTitle : m.totalTitle}
              >
                <Td colSpan={amounts ? 3 : 2}>{filtered ? m.totalFiltered : m.total}</Td>
                <Td className="text-right tabular-nums">{count(totals.lines)}</Td>
                <Td className="text-right tabular-nums">{hours(totals.workedMinutes)}</Td>
                {amounts && <Td className="text-right tabular-nums">{amount(totals.workedValue)}</Td>}
                <Td className="text-right tabular-nums">{hours(totals.minutes)}</Td>
                {amounts && <Td className="text-right tabular-nums">{amount(totals.value)}</Td>}
                <Td className="text-right tabular-nums">{share(totals.share ?? 100)}</Td>
                {editTotal && <Td />}
              </tr>
            </tfoot>
          )}
        </Table>
      )}
      {keyset.page.status === "ok" && (
        <KeysetPager
          label={pm.pages}
          from={keyset.depth * PAGE + 1}
          shown={rows?.length ?? 0}
          hasPrevious={keyset.hasPrevious}
          hasNext={keyset.hasNext}
          onPrevious={keyset.previous}
          onNext={keyset.next}
          previousLabel={pm.newer}
          nextLabel={pm.older}
        />
      )}
    </div>
  );
}

/** Todos os casos › Lançamentos with the entries of one row: its billed-as Professional and its Category (or none). */
function entriesOf(prebillId: string, p: PrebillProfessional): string {
  const query = new URLSearchParams([["view", "all"]]);
  query.append("lf", `billedAs:in:${p.professionalId}`);
  query.append("lf", p.categoryId ? `category:in:${p.categoryId}` : "category:empty:");
  return `/prebills/${prebillId}?${query}`;
}
