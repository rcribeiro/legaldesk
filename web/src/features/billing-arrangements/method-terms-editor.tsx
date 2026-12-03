import type { ReactNode } from "react";

import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";
import { CurrencyPicker } from "@/components/currency/currency-picker";

import type { BillingMethod, CapState, ExcessTerms, MinimumPending, MinimumTerms } from "./api";
import { CAP_METHODS, type MethodTermsRow } from "./method-terms-rows";
import { billingMessages } from "./messages";

/**
 * The terms of the mixed, minimum-fee and capped methods (billing-methods-m3.md §3.8), saved with the arrangement. The running
 * cap amounts are read-only: pre-bills move them.
 */
export function MethodTermsEditor({
  method,
  value,
  onChange,
  capState,
  currency,
  errors,
  disabled,
  amountsHidden,
  pending,
  onConfirmPeriods,
}: {
  method: BillingMethod | undefined;
  value: MethodTermsRow;
  onChange: (value: MethodTermsRow) => void;
  capState: CapState | null;
  currency: string;
  errors: Record<string, string>;
  disabled?: boolean;
  /** Without billing.view-amounts: amounts aren't shown, and saving keeps them. */
  amountsHidden?: boolean;
  /** The minimum's ended periods not billed yet (saved arrangement only). */
  pending?: MinimumPending | null;
  /** Confirms billing them all through the last one; absent without billing-arrangements.edit. */
  onConfirmPeriods?: (through: string) => void;
}) {
  const { m, money, format, date } = useI18n(billingMessages);
  const set = (patch: Partial<MethodTermsRow>) => onChange({ ...value, ...patch });
  const field = (path: string, label: string, input: ReactNode, help?: string) => (
    <label className="flex flex-col gap-1 text-xs">
      {label}
      {input}
      {help && <span className="text-muted-foreground">{help}</span>}
      {errors[path] && (
        <span role="alert" className="text-destructive">
          {errors[path]}
        </span>
      )}
    </label>
  );
  const capCurrency = /^[A-Z]{3}$/.test(value.capCurrency) ? value.capCurrency : currency;

  // The ended periods not billed yet: more than three bill only once confirmed (billing-methods-m3.md §3.2-3.3).
  const pendingBlock = pending && pending.count > 3 && pending.lastFrom && pending.firstFrom && pending.lastTo && (
    <div role="status" className="flex flex-wrap items-center gap-3 rounded-md border border-border p-3 text-xs">
      <span>
        {format(m.minimumPeriodsPending, {
          count: String(pending.count),
          from: date(pending.firstFrom),
          to: date(pending.lastTo),
        })}{" "}
        {pending.confirmedThrough && pending.confirmedThrough >= pending.lastFrom
          ? m.minimumPeriodsConfirmedNote
          : m.minimumPeriodsNeedConfirm}
      </span>
      {onConfirmPeriods && !(pending.confirmedThrough && pending.confirmedThrough >= pending.lastFrom) && (
        <Button type="button" size="sm" variant="outline" onClick={() => onConfirmPeriods(pending.lastFrom!)}>
          {format(m.minimumPeriodsConfirm, { count: String(pending.count) })}
        </Button>
      )}
    </div>
  );

  if (method === "Mixed") {
    return (
      <fieldset className="flex flex-col gap-3" data-tour="arrangement-method-terms" disabled={disabled}>
        <legend className="mb-1 text-sm font-semibold">{m.excessTerms}</legend>
        <p className="text-xs text-muted-foreground">{m.excessTermsHelp}</p>
        {pendingBlock}
        <div className="grid gap-3 md:grid-cols-3">
          {field(
            "excess.frequencyMonths",
            m.excessFrequency,
            <Input
              inputMode="numeric"
              value={value.excessFrequencyMonths}
              onChange={(e) => set({ excessFrequencyMonths: e.target.value })}
            />,
          )}
          {field(
            "excess.allowanceKind",
            m.allowanceKind,
            <Select
              value={value.allowanceKind ?? ""}
              onChange={(e) => set({ allowanceKind: (e.target.value || null) as ExcessTerms["allowanceKind"] })}
            >
              <option value="">{m.choose}</option>
              <option value="Value">{m["allowanceKind.Value"]}</option>
              <option value="Hours">{m["allowanceKind.Hours"]}</option>
            </Select>,
          )}
          {value.allowanceKind === "Value" &&
            field(
              "excess.allowanceValue",
              m.allowanceValue,
              <Input
                inputMode="decimal"
                value={amountsHidden ? "" : value.allowanceValue}
                disabled={amountsHidden}
                placeholder={amountsHidden ? m.amountHidden : undefined}
                onChange={(e) => set({ allowanceValue: e.target.value })}
              />,
            )}
          {value.allowanceKind === "Hours" &&
            field(
              "excess.allowanceHours",
              m.allowanceHours,
              <Input
                inputMode="decimal"
                value={value.allowanceHours}
                onChange={(e) => set({ allowanceHours: e.target.value })}
              />,
            )}
        </div>
      </fieldset>
    );
  }

  if (method === "MinimumValue") {
    return (
      <fieldset className="flex flex-col gap-3" data-tour="arrangement-method-terms" disabled={disabled}>
        <legend className="mb-1 text-sm font-semibold">{m.minimumTerms}</legend>
        <p className="text-xs text-muted-foreground">{m.minimumTermsHelp}</p>
        {pendingBlock}
        <div className="grid gap-3 md:grid-cols-3">
          {field(
            "minimum.variant",
            m.minimumVariant,
            <Select
              value={value.minimumVariant ?? ""}
              onChange={(e) => set({ minimumVariant: (e.target.value || null) as MinimumTerms["variant"] })}
            >
              <option value="">{m.choose}</option>
              <option value="Plain">{m["minimumVariant.Plain"]}</option>
              <option value="MinimumDiscount">{m["minimumVariant.MinimumDiscount"]}</option>
              <option value="HourAllowance">{m["minimumVariant.HourAllowance"]}</option>
            </Select>,
          )}
          {value.minimumVariant === "MinimumDiscount" &&
            field(
              "minimum.discountPercent",
              m.minimumDiscountPercent,
              <Input
                inputMode="decimal"
                value={value.minimumDiscountPercent}
                onChange={(e) => set({ minimumDiscountPercent: e.target.value })}
              />,
            )}
          {value.minimumVariant === "HourAllowance" &&
            field(
              "minimum.allowanceHours",
              m.allowanceHours,
              <Input
                inputMode="decimal"
                value={value.minimumAllowanceHours}
                onChange={(e) => set({ minimumAllowanceHours: e.target.value })}
              />,
            )}
        </div>
      </fieldset>
    );
  }

  if (!method || !CAP_METHODS.includes(method)) return null;
  return (
    <fieldset className="flex flex-col gap-3" data-tour="arrangement-method-terms" disabled={disabled}>
      <legend className="mb-1 text-sm font-semibold">{m.caps}</legend>
      <p className="text-xs text-muted-foreground">{m.capsHelp}</p>
      <div className="grid gap-3 md:grid-cols-4">
        {field(
          "caps.currency",
          m.currency,
          <CurrencyPicker
            optional
            aria-label={m.currency}
            value={value.capCurrency}
            placeholder={currency}
            onChange={(capCurrency) => set({ capCurrency })}
            disabled={disabled}
          />,
        )}
        {field(
          "caps.overallAmount",
          m.overallCap,
          <Input
            inputMode="decimal"
            value={amountsHidden ? "" : value.overallAmount}
            disabled={amountsHidden}
            placeholder={amountsHidden ? m.amountHidden : undefined}
            onChange={(e) => set({ overallAmount: e.target.value })}
          />,
        )}
        {field(
          "caps.openingConsumed",
          m.openingConsumed,
          <Input
            inputMode="decimal"
            value={amountsHidden ? "" : value.openingConsumed}
            disabled={amountsHidden}
            placeholder={amountsHidden ? m.amountHidden : undefined}
            onChange={(e) => set({ openingConsumed: e.target.value })}
          />,
          m.openingConsumedHelp,
        )}
        {field(
          "caps.invoiceAmount",
          m.invoiceCap,
          <Input
            inputMode="decimal"
            value={amountsHidden ? "" : value.invoiceAmount}
            disabled={amountsHidden}
            placeholder={amountsHidden ? m.amountHidden : undefined}
            onChange={(e) => set({ invoiceAmount: e.target.value })}
          />,
        )}
      </div>
      {capState && (
        <dl className="grid gap-2 text-xs md:grid-cols-3">
          <div>
            <dt className="text-muted-foreground">{m.capRemaining}</dt>
            <dd>
              {capState.remainingUnknown
                ? m.capRemainingUnknown
                : capState.remaining === null
                  ? "—"
                  : money(capState.remaining, capCurrency)}
            </dd>
          </div>
          <div>
            <dt className="text-muted-foreground">{m.capReserved}</dt>
            <dd>{money(capState.reserved, capCurrency)}</dd>
          </div>
          <div>
            <dt className="text-muted-foreground">{m.carriedBalance}</dt>
            <dd>{money(capState.carriedBalance, capCurrency)}</dd>
          </div>
        </dl>
      )}
    </fieldset>
  );
}
