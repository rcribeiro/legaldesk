import { useEffect, useState } from "react";

import { onFields } from "@/api/failure-text";
import { useApiClient } from "@/api/http";
import { useProblems } from "@/api/use-problems";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { fromMonthInput, ITEM_KINDS, toMonthInput, type Arrangement, type ItemKind } from "./api";
import { billingMessages } from "./messages";
import { firmMonth } from "./firm-month";

type Row = { key: string; matterId: string; itemKind: ItemKind; from: string; to: string };

let next = 0;
const rowsOf = (a: Arrangement): Row[] =>
  a.coverage.map((c) => ({
    key: c.id,
    matterId: c.matterId,
    itemKind: c.itemKind,
    from: toMonthInput(c.fromMonth),
    to: toMonthInput(c.toMonth),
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
  /** Rows changed and not saved yet: the arrangement's own Save warns before they are lost (I-10). */
  onDirtyChange?: (dirty: boolean) => void;
}) {
  const api = useApiClient();
  const { m } = useI18n(billingMessages);
  const { describe: message, failure: failureOf } = useProblems();
  const [rows, setRows] = useState<Row[]>(() => rowsOf(arrangement));
  const [reason, setReason] = useState("");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const matters = useApi<{ items: { id: string; code: string; title: string }[] }>(
    `/api/matters?clientId=${arrangement.client.id}&pageSize=100&sort=number`,
  );
  const set = (i: number, patch: Partial<Row>) => setRows(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  // Matters are written by their Matter Code (63/2), as everywhere else (I-11).
  const known = new Map(
    arrangement.coverage.map((c) => [c.matterId, `${c.matterCode ?? c.matterNumber} · ${c.matterTitle}`]),
  );
  const options = matters.status === "ok" ? matters.data.items.map((x) => [x.id, `${x.code} · ${x.title}`]) : [];
  const comparable = (list: Row[]) => JSON.stringify(list.map((r) => [r.matterId, r.itemKind, r.from, r.to]));
  const dirty = comparable(rows) !== comparable(rowsOf(arrangement));
  useEffect(() => onDirtyChange?.(dirty), [dirty, onDirtyChange]);
  const matterOptions = new Map([...known, ...options] as [string, string][]);

  async function save() {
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
        })),
      })
      .finally(() => setBusy(false));
    if (!result.ok) {
      // A row's problem shows under that row only; the banner names what no row shows (I-03).
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setFailure(failureOf(result, onFields("coverage[")));
      return;
    }
    setErrors({});
    setReason("");
    setRows(rowsOf(result.data));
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
            className="grid min-w-[48rem] grid-cols-[1.6fr_1fr_11rem_11rem_auto] gap-2 bg-muted px-3 py-2 text-xs font-semibold text-muted-foreground"
          >
            <span role="columnheader">{m.matter}</span>
            <span role="columnheader">{m.itemKind}</span>
            <span role="columnheader">{m.fromMonth}</span>
            <span role="columnheader">{m.toMonth}</span>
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
              errors[`coverage[${i}].itemKind`];
            return (
              <div
                key={row.key}
                role="row"
                className="grid min-w-[48rem] grid-cols-[1.6fr_1fr_11rem_11rem_auto] items-center gap-2 border-t px-3 py-2"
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
                  <Input
                    type="month"
                    aria-label={`${m.fromMonth} ${i + 1}`}
                    value={row.from}
                    disabled={!canEdit}
                    onChange={(e) => set(i, { from: e.target.value })}
                  />
                </span>
                <span role="cell">
                  <Input
                    type="month"
                    aria-label={`${m.toMonth} ${i + 1}`}
                    placeholder={m.openEnded}
                    value={row.to}
                    disabled={!canEdit}
                    onChange={(e) => set(i, { to: e.target.value })}
                  />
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
                  <p role="alert" className="col-span-5 text-xs text-destructive">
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
                  from: firmMonth(),
                  to: "",
                },
              ])
            }
          >
            <Icon name="add" /> {m.addCoverage}
          </Button>
          <Field id="coverage-reason" label={m.reason} className="min-w-64 flex-1">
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
