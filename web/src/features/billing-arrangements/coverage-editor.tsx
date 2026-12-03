import { useEffect, useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { MonthInput } from "@/components/ui/month-input";
import { useI18n } from "@/i18n/i18n";
import type { Locale } from "@/i18n/locale";
import { useApi } from "@/useApi";

import { fromMonthInput, ITEM_KINDS, toMonthInput, type Arrangement, type ItemKind } from "./api";
import { formatDecimalInput, parseDecimalInput } from "./decimal-input";
import { billingMessages } from "./messages";
import { firmMonth } from "./firm-month";

type Row = { key: string; matterId: string; itemKind: ItemKind; from: string; to: string; discount: string };

let next = 0;
const rowsOf = (a: Arrangement, locale: Locale): Row[] =>
  a.coverage.map((c) => ({
    key: c.id,
    matterId: c.matterId,
    itemKind: c.itemKind,
    from: toMonthInput(c.fromMonth),
    to: toMonthInput(c.toMonth),
    discount: formatDecimalInput(c.matterDiscountPercent, locale),
  }));

/**
 * An arrangement's Billing Coverage (spec §1.1): which kind of item of which of the Client's Matters it bills, from which month.
 * The server refuses a row that overlaps another arrangement's, naming it; moving a Matter from another arrangement is done
 * from the Matter's Billing card.
 */
export function CoverageEditor({
  arrangement,
  canEdit,
  onSaved,
  onDirtyChange,
}: {
  arrangement: Arrangement;
  canEdit: boolean;
  onSaved: (a: Arrangement, message: string) => void;
  /** Rows changed and not saved yet: the arrangement's own Save warns before they are lost (walkthrough I-10). */
  onDirtyChange?: (dirty: boolean) => void;
}) {
  const api = useApiClient();
  const { m, locale, date } = useI18n(billingMessages);
  const { m: pm } = useI18n(problemMessages);
  const [rows, setRows] = useState<Row[]>(() => rowsOf(arrangement, locale));
  const [reason, setReason] = useState("");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const matters = useApi<{ items: { id: string; number: string; title: string }[] }>(
    `/api/matters?clientId=${arrangement.client.id}&pageSize=100&sort=number`,
  );
  const message = (p: ApiProblem) => problemText(p, pm, date);
  const set = (i: number, patch: Partial<Row>) => setRows(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const comparable = (list: Row[]) =>
    JSON.stringify(list.map((r) => [r.matterId, r.itemKind, r.from, r.to, r.discount]));
  const dirty = comparable(rows) !== comparable(rowsOf(arrangement, locale));
  useEffect(() => onDirtyChange?.(dirty), [dirty, onDirtyChange]);
  const known = new Map(arrangement.coverage.map((c) => [c.matterId, `${c.matterNumber} · ${c.matterTitle}`]));
  const options = matters.status === "ok" ? matters.data.items.map((x) => [x.id, `${x.number} · ${x.title}`]) : [];
  const matterOptions = new Map([...known, ...options] as [string, string][]);

  async function save() {
    const notNumbers = rows.flatMap((r, i) =>
      r.itemKind === "Fees" && Number.isNaN(parseDecimalInput(r.discount, locale))
        ? [`coverage[${i}].matterDiscountPercent`]
        : [],
    );
    if (notNumbers.length > 0) return setErrors(Object.fromEntries(notNumbers.map((k) => [k, m.invalidNumber])));
    setBusy(true);
    setFailure(null);
    const result = await api
      .put<Arrangement>(`/api/billing-arrangements/${arrangement.id}/coverage`, {
        version: arrangement.version,
        reason: reason.trim() || null,
        coverage: rows.map((r) => ({
          matterId: r.matterId,
          itemKind: r.itemKind,
          fromMonth: fromMonthInput(r.from),
          toMonth: fromMonthInput(r.to),
          matterDiscountPercent: r.itemKind === "Fees" ? parseDecimalInput(r.discount, locale) : null,
        })),
      })
      .finally(() => setBusy(false));
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setFailure(
        result.status === 409 ? pm.conflict : ((result.problems[0] && message(result.problems[0])) ?? result.message),
      );
      return;
    }
    setErrors({});
    setReason("");
    setRows(rowsOf(result.data, locale));
    onSaved(result.data, m.coverageSaved);
  }

  return (
    <section className="flex flex-col gap-3" aria-labelledby="coverage-heading" data-tour="arrangement-coverage">
      <h2 id="coverage-heading" className="text-base font-semibold">
        {m.coverage}
      </h2>
      <p className="text-xs text-muted-foreground">{m.coverageHelp}</p>
      {rows.length === 0 && <p className="text-sm text-muted-foreground">{m.coverageEmpty}</p>}
      {rows.length > 0 && (
        <div className="overflow-x-auto rounded-lg border" role="table" aria-label={m.coverage}>
          <div
            role="row"
            className="grid min-w-[56rem] grid-cols-[1.6fr_1fr_11rem_11rem_7rem_auto] gap-2 bg-muted px-3 py-2 text-xs font-semibold text-muted-foreground"
          >
            <span role="columnheader">{m.matter}</span>
            <span role="columnheader">{m.itemKind}</span>
            <span role="columnheader">{m.fromMonth}</span>
            <span role="columnheader">{m.toMonth}</span>
            <span role="columnheader" title={m.matterDiscountHelp}>
              {m.matterDiscount}
            </span>
            <span role="columnheader" className="sr-only">
              {m.remove}
            </span>
          </div>
          {rows.map((row, i) => {
            const inForce = arrangement.coverage.find((c) => c.id === row.key)?.inForce;
            const error =
              errors[`coverage[${i}].fromMonth`] ??
              errors[`coverage[${i}].toMonth`] ??
              errors[`coverage[${i}].matterId`] ??
              errors[`coverage[${i}].itemKind`] ??
              errors[`coverage[${i}].matterDiscountPercent`];
            return (
              <div
                key={row.key}
                role="row"
                className="grid min-w-[56rem] grid-cols-[1.6fr_1fr_11rem_11rem_7rem_auto] items-center gap-2 border-t px-3 py-2"
              >
                <span role="cell" className="flex items-center gap-2">
                  <Select
                    aria-label={`${m.matter} ${i + 1}`}
                    value={row.matterId}
                    disabled={!canEdit}
                    onChange={(e) => set(i, { matterId: e.target.value })}
                  >
                    <option value="">{m.chooseMatter}</option>
                    {[...matterOptions].map(([id, label]) => (
                      <option key={id} value={id}>
                        {label}
                      </option>
                    ))}
                  </Select>
                  {inForce && <Badge tone="success">{m.inForce}</Badge>}
                </span>
                <span role="cell">
                  <Select
                    aria-label={`${m.itemKind} ${i + 1}`}
                    value={row.itemKind}
                    disabled={!canEdit}
                    onChange={(e) => set(i, { itemKind: e.target.value as ItemKind })}
                  >
                    {ITEM_KINDS.map((k) => (
                      <option key={k} value={k}>
                        {m[`kind.${k}`]}
                      </option>
                    ))}
                  </Select>
                </span>
                <span role="cell">
                  <MonthInput
                    aria-label={`${m.fromMonth} ${i + 1}`}
                    value={row.from}
                    disabled={!canEdit}
                    onChange={(e) => set(i, { from: e.target.value })}
                  />
                </span>
                <span role="cell">
                  <MonthInput
                    aria-label={`${m.toMonth} ${i + 1}`}
                    placeholder={m.openEnded}
                    value={row.to}
                    disabled={!canEdit}
                    onChange={(e) => set(i, { to: e.target.value })}
                  />
                </span>
                <span role="cell" data-tour={i === 0 ? "coverage-matter-discount" : undefined}>
                  {row.itemKind === "Fees" && (
                    <Input
                      inputMode="decimal"
                      aria-label={`${m.matterDiscount} ${i + 1}`}
                      placeholder={m.standardDiscountShort}
                      value={row.discount}
                      disabled={!canEdit}
                      aria-invalid={!!errors[`coverage[${i}].matterDiscountPercent`]}
                      onChange={(e) => set(i, { discount: e.target.value })}
                    />
                  )}
                </span>
                <span role="cell">
                  {canEdit && (
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={`${m.remove} ${i + 1}`}
                      onClick={() => setRows(rows.filter((_, j) => j !== i))}
                    >
                      <Icon name="delete" size="sm" />
                    </Button>
                  )}
                </span>
                {error && (
                  <p role="alert" className="col-span-6 text-xs text-destructive">
                    {error}
                  </p>
                )}
              </div>
            );
          })}
        </div>
      )}
      {dirty && canEdit && <p className="text-sm text-warning">{m.unsavedCoverageHint}</p>}
      {failure && (
        <p role="alert" className="text-sm text-destructive">
          {failure}
        </p>
      )}
      {canEdit && (
        <div className="flex flex-wrap items-end gap-2">
          <Button
            type="button"
            variant="outline"
            onClick={() =>
              setRows([
                ...rows,
                {
                  key: `new-${next++}`,
                  matterId: "",
                  itemKind: "Fees",
                  discount: "",
                  from: firmMonth(),
                  to: "",
                },
              ])
            }
          >
            <Icon name="add" /> {m.addCoverage}
          </Button>
          <Field id="coverage-reason" label={m.reason} help={m.coverageReasonHelp} className="min-w-64 flex-1">
            <Input value={reason} maxLength={2000} onChange={(e) => setReason(e.target.value)} />
          </Field>
          <Button type="button" disabled={busy} onClick={() => void save()}>
            <Icon name="save" /> {m.saveCoverage}
          </Button>
        </div>
      )}
    </section>
  );
}
