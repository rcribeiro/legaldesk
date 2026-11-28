import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { ClientPicker } from "./client-picker";
import { matterMessages } from "./messages";

export type PayorRow = { personId: string; personName: string; share: number | null };

/** A Matter's Payors and their shares, which must add up to 100% (ADR-0024). Empty means the Client pays 100%. */
export function PayorsEditor({
  rows,
  onChange,
  errors,
}: {
  rows: PayorRow[];
  onChange: (rows: PayorRow[]) => void;
  errors: Record<string, string>;
}) {
  const { m, number } = useI18n(matterMessages);
  const total = rows.reduce((sum, r) => sum + (r.share ?? 0), 0);

  return (
    <fieldset className="flex flex-col gap-3" data-section="payors" data-tour="matter-payors">
      <legend className="mb-1 text-sm font-semibold">{m.payors}</legend>
      {rows.length === 0 && <p className="text-xs text-muted-foreground">{m.payorsHelp}</p>}
      {rows.map((row, i) => (
        <div key={row.personId} className="flex flex-wrap items-end gap-2">
          <span className="min-w-48 flex-1 text-sm">{row.personName}</span>
          <label className="flex flex-col gap-1 text-xs font-semibold">
            {m.share}
            <Input
              className="w-28"
              type="number"
              inputMode="decimal"
              step="0.01"
              min="0.01"
              max="100"
              aria-invalid={!!errors[`payors[${i}].share`]}
              value={row.share ?? ""}
              onChange={(e) =>
                onChange(
                  rows.map((r, j) =>
                    j === i ? { ...r, share: e.target.value === "" ? null : Number(e.target.value) } : r,
                  ),
                )
              }
            />
          </label>
          <Button type="button" variant="ghost" size="sm" onClick={() => onChange(rows.filter((_, j) => j !== i))}>
            <Icon name="delete" size="sm" /> {m.remove}
          </Button>
          {(errors[`payors[${i}].share`] || errors[`payors[${i}].personId`]) && (
            <p role="alert" className="basis-full text-xs text-destructive">
              {errors[`payors[${i}].share`] ?? errors[`payors[${i}].personId`]}
            </p>
          )}
        </div>
      ))}
      {rows.length > 0 && (
        <p
          className={`text-sm ${Math.abs(total - 100) < 0.005 ? "text-muted-foreground" : "text-destructive"}`}
          data-testid="payors-total"
        >
          {m.total}: {number(total)}%
        </p>
      )}
      {errors.payors && (
        <p role="alert" className="text-xs text-destructive">
          {errors.payors}
        </p>
      )}
      <div className="max-w-md">
        <ClientPicker
          id="matter-add-payor"
          label={m.addPayor}
          onPick={(c) => {
            if (rows.some((r) => r.personId === c.personId)) return;
            onChange([...rows, { personId: c.personId, personName: c.name, share: rows.length === 0 ? 100 : null }]);
          }}
        />
      </div>
    </fieldset>
  );
}
