import { Checkbox, Field, Input } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";

import { STOP_KINDS, STOP_LABEL, type StopKind, type StopRows } from "./billing-stopped-rows";
import { billingMessages } from "./messages";

/**
 * Billing Stopped per Item Kind (docs/specs/billing-arrangements.md §4.4; SISJURI "Encerrar cobrança"): a stopped kind isn't billed and
 * its entries stay Unbilled; a reason is required.
 */
export function BillingStoppedEditor({
  value,
  onChange,
  errors,
  disabled,
  fromPreload,
}: {
  value: StopRows;
  onChange: (rows: StopRows) => void;
  errors: Record<string, string>;
  disabled: boolean;
  fromPreload: boolean;
}) {
  const { m } = useI18n(billingMessages);
  const label = (kind: StopKind) => m[STOP_LABEL[kind]];
  return (
    <fieldset className="flex flex-col gap-3 rounded-lg border p-4" data-tour="arrangement-billing-stopped">
      <legend className="px-1 text-sm font-semibold">{m.billingStopped}</legend>
      <p className="text-xs text-muted-foreground">{m.billingStoppedHelp}</p>
      {fromPreload && <p className="text-xs text-muted-foreground">{m.billingStoppedFromPreload}</p>}
      {STOP_KINDS.map((kind) => (
        <div key={kind} className="flex flex-wrap items-end gap-3" data-field={`billing-stopped-${kind}-on`}>
          <label className="flex min-w-48 items-center gap-2 text-sm">
            <Checkbox
              checked={value[kind].on}
              disabled={disabled}
              onChange={(e) => onChange({ ...value, [kind]: { ...value[kind], on: e.target.checked } })}
            />
            {label(kind)}
          </label>
          {value[kind].on && (
            <Field
              id={`billing-stopped-${kind}`}
              label={`${m.stopReason} (${label(kind)})`}
              help={m.stopReasonHelp}
              error={errors[`billingStopped.${kind}`]}
              className="min-w-64 flex-1"
            >
              <Input
                value={value[kind].reason}
                maxLength={200}
                disabled={disabled}
                onChange={(e) => onChange({ ...value, [kind]: { ...value[kind], reason: e.target.value } })}
              />
            </Field>
          )}
        </div>
      ))}
    </fieldset>
  );
}
