import { ExportButton } from "@/components/list/sort-filter";
import { EmptyState, KeysetPager, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";

import type { Prebill, PrebillProfessional, PrebillProfessionalTotals } from "./api";
import { editTotalMessages } from "./edit-total-messages";
import { prebillMessages } from "./messages";
import { professionalsMessages } from "./professionals-messages";
import { useKeyset } from "./use-keyset";

/** The tab's page size (the request asks pageSize=50). */
const PAGE = 50;

/**
 * *Profissionais*: the per-Professional summary (docs/specs/prebill-review-ux-v2.md §3.1; LegalDesk 12 "Resumo dos Profissionais"):
 * per Category and billed-as Professional, and per rate with `billing.view-amounts`, the entries, Worked and Billable Time, their values
 * at the rate and each row's share; the totals row is the whole Pre-bill's (the server sends it with every page). Without amounts the
 * rate and money columns are left out and the share is of the hours, with a line saying why. 50 a page, keyset; CSV of every row.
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
  const { m, count, number } = useI18n(professionalsMessages);
  const { m: et } = useI18n(editTotalMessages);
  const { m: lm } = useI18n(listMessages);
  const amounts = prebill.totals !== null;
  const keyset = useKeyset<PrebillProfessional, { totals?: PrebillProfessionalTotals }>(
    `/api/prebills/${prebill.id}/professionals?pageSize=${PAGE}`,
    version,
  );
  const page = keyset.page.status === "ok" ? keyset.page.data : null;
  const rows = page?.items ?? null;
  const totals = page?.totals ?? null;
  const share = (value: number | null) => (value === null ? "—" : `${number(value, 2)} %`);
  const columns = (amounts ? 9 : 6) + (editTotal ? 1 : 0);

  if (keyset.page.status === "error") return <p className="text-sm text-destructive">{pm.partError}</p>;
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-sm text-muted-foreground" data-testid="professionals-no-amounts">
          {amounts ? null : m.noAmounts}
        </p>
        <span data-tour="prebill-professionals-export">
          <ExportButton
            list="prebill-professionals"
            query={`prebillId=${prebill.id}`}
            count={totals?.rows ?? null}
            label={m.export}
          />
        </span>
      </div>
      {rows && rows.length === 0 && !keyset.hasPrevious ? (
        <EmptyState icon="person_off" title={m.empty} body={m.emptyBody} />
      ) : (
        <Table scroll="page" data-testid="prebill-professionals" data-tour="prebill-professionals-table">
          <thead>
            <tr>
              <Th>{m.category}</Th>
              <Th>{m.professional}</Th>
              {amounts && <Th className="text-right">{m.rate}</Th>}
              <Th className="text-right" title={m.linesTitle}>
                {m.lines}
              </Th>
              <Th className="text-right" title={m.workedTitle}>
                {m.worked}
              </Th>
              {amounts && (
                <Th className="text-right" title={m.workedValueTitle}>
                  {m.workedValue}
                </Th>
              )}
              <Th className="text-right" title={m.billableTitle}>
                {m.billable}
              </Th>
              {amounts && (
                <Th className="text-right" title={m.valueTitle}>
                  {m.value}
                </Th>
              )}
              <Th className="text-right" title={amounts ? m.shareOfValueTitle : m.shareOfHoursTitle}>
                {amounts ? m.shareOfValue : m.shareOfHours}
              </Th>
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
                <Td>{p.name ? `${p.initials ?? ""} · ${p.name}` : "—"}</Td>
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
                          data-testid="professional-edit-total"
                        >
                          <Icon name="calculate" size="sm" /> {et["menu.professional"]}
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
              <tr className="border-t-2 font-semibold" data-testid="prebill-professionals-total" title={m.totalTitle}>
                <Td colSpan={amounts ? 3 : 2}>{m.total}</Td>
                <Td className="text-right tabular-nums">{count(totals.lines)}</Td>
                <Td className="text-right tabular-nums">{hours(totals.workedMinutes)}</Td>
                {amounts && <Td className="text-right tabular-nums">{amount(totals.workedValue)}</Td>}
                <Td className="text-right tabular-nums">{hours(totals.minutes)}</Td>
                {amounts && <Td className="text-right tabular-nums">{amount(totals.value)}</Td>}
                <Td className="text-right tabular-nums">{share(100)}</Td>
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
