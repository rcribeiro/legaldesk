import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { MonthInput } from "@/components/ui/month-input";
import { useI18n } from "@/i18n/i18n";

import { ITEM_KINDS, type ItemKind } from "./api";
import { parseDecimalInput } from "./decimal-input";
import type { DiscountRow, MatterOption, PresentationRow } from "./discount-rows";
import { billingMessages } from "./messages";

/**
 * An arrangement's discounts (spec §3), in print order: label, percentage or fixed amount, Item Kinds, Matters, base,
 * validity, itemised. The first, a percentage on fees for every Matter, is the standard discount.
 */
export function DiscountsEditor({
  rows,
  onChange,
  matters,
  errors,
  disabled,
  currency,
}: {
  rows: DiscountRow[];
  onChange: (rows: DiscountRow[]) => void;
  matters: MatterOption[];
  currency: string;
  errors: Record<string, string>;
  disabled?: boolean;
}) {
  const { m } = useI18n(billingMessages);
  const set = (i: number, patch: Partial<DiscountRow>) =>
    onChange(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const move = (i: number, by: number) => {
    const next = [...rows];
    const [row] = next.splice(i, 1);
    next.splice(i + by, 0, row!);
    onChange(next);
  };
  const isStandard = (r: DiscountRow, i: number) =>
    i === 0 && r.kind === "Percentage" && r.appliesTo.includes("Fees") && r.allMatters;
  const error = (i: number) =>
    ["label", "value", "kind", "appliesTo", "matterIds", "toMonth"]
      .map((f) => errors[`discounts[${i}].${f}`])
      .find(Boolean);

  return (
    <fieldset className="flex flex-col gap-3" data-tour="arrangement-discounts" disabled={disabled}>
      <legend className="mb-1 text-sm font-semibold">{m.discounts}</legend>
      <p className="text-xs text-muted-foreground">{m.discountsHelp}</p>
      {rows.length === 0 && <p className="text-sm text-muted-foreground">{m.noDiscounts}</p>}
      {rows.map((r, i) => (
        <div
          key={r.key}
          className="flex flex-col gap-2 rounded-md border p-3"
          aria-label={`${m.discount} ${i + 1}`}
          role="group"
        >
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-xs font-semibold">
              {i + 1}. {isStandard(r, i) && <span className="rounded-sm bg-muted px-1">{m.standardDiscount}</span>}
            </span>
            <span className="ml-auto flex">
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-label={`${m.moveUp}: ${r.label}`}
                disabled={i === 0}
                onClick={() => move(i, -1)}
              >
                <Icon name="arrow_upward" size="sm" />
              </Button>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-label={`${m.moveDown}: ${r.label}`}
                disabled={i === rows.length - 1}
                onClick={() => move(i, 1)}
              >
                <Icon name="arrow_downward" size="sm" />
              </Button>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-label={`${m.remove}: ${r.label}`}
                onClick={() => onChange(rows.filter((_, j) => j !== i))}
              >
                <Icon name="delete" size="sm" />
              </Button>
            </span>
          </div>
          <div className="grid gap-2 md:grid-cols-[2fr_1fr_1fr_1fr]">
            <label className="flex flex-col gap-1 text-xs">
              {m.discountLabel}
              <Input maxLength={100} value={r.label} onChange={(e) => set(i, { label: e.target.value })} />
            </label>
            <label className="flex flex-col gap-1 text-xs">
              {m.discountKind}
              <Select value={r.kind} onChange={(e) => set(i, { kind: e.target.value as DiscountRow["kind"] })}>
                <option value="Percentage">{m["discountKind.Percentage"]}</option>
                <option value="FixedAmount">{m["discountKind.FixedAmount"]}</option>
              </Select>
            </label>
            <label className="flex flex-col gap-1 text-xs">
              {r.kind === "Percentage" ? m.discountPercent : m.discountAmount}
              <Input
                inputMode="decimal"
                value={r.value}
                aria-invalid={!!errors[`discounts[${i}].value`]}
                aria-describedby={`discount-value-read-${i}`}
                onChange={(e) => set(i, { value: e.target.value })}
              />
              <ReadBack
                id={`discount-value-read-${i}`}
                text={r.value}
                percent={r.kind === "Percentage"}
                currency={currency}
              />
            </label>
            <label className="flex flex-col gap-1 text-xs">
              {m.discountBase}
              <Select value={r.base} onChange={(e) => set(i, { base: e.target.value as DiscountRow["base"] })}>
                <option value="Gross">{m["discountBase.Gross"]}</option>
                <option value="AfterAbove">{m["discountBase.AfterAbove"]}</option>
              </Select>
            </label>
          </div>
          <div className="flex flex-wrap gap-4 text-xs">
            <span className="font-medium">{m.discountAppliesTo}:</span>
            {ITEM_KINDS.map((k: ItemKind) => (
              <label key={k} className="flex items-center gap-1">
                <input
                  type="checkbox"
                  checked={r.appliesTo.includes(k)}
                  onChange={(e) =>
                    set(i, { appliesTo: e.target.checked ? [...r.appliesTo, k] : r.appliesTo.filter((x) => x !== k) })
                  }
                />
                {m[`kind.${k}`]}
              </label>
            ))}
          </div>
          <div className="flex flex-wrap items-center gap-4 text-xs">
            <label className="flex items-center gap-1">
              <input
                type="checkbox"
                checked={r.allMatters}
                onChange={(e) => set(i, { allMatters: e.target.checked })}
              />
              {m.discountAllMatters}
            </label>
            {!r.allMatters &&
              matters.map((mt) => (
                <label key={mt.id} className="flex items-center gap-1">
                  <input
                    type="checkbox"
                    checked={r.matterIds.includes(mt.id)}
                    onChange={(e) =>
                      set(i, {
                        matterIds: e.target.checked ? [...r.matterIds, mt.id] : r.matterIds.filter((x) => x !== mt.id),
                      })
                    }
                  />
                  {mt.label}
                </label>
              ))}
          </div>
          <div className="flex flex-wrap items-end gap-3 text-xs">
            <label className="flex flex-col gap-1">
              {m.discountFrom}
              <MonthInput value={r.fromMonth} onChange={(e) => set(i, { fromMonth: e.target.value })} />
            </label>
            <label className="flex flex-col gap-1">
              {m.discountUntil}
              <MonthInput value={r.toMonth} onChange={(e) => set(i, { toMonth: e.target.value })} />
            </label>
            <label className="flex items-center gap-1 pb-2">
              <input type="checkbox" checked={r.itemise} onChange={(e) => set(i, { itemise: e.target.checked })} />
              {m.discountItemise}
            </label>
          </div>
          {error(i) && (
            <p role="alert" className="text-xs text-destructive">
              {error(i)}
            </p>
          )}
        </div>
      ))}
      {!disabled && (
        <Button
          type="button"
          variant="outline"
          className="self-start"
          onClick={() =>
            onChange([
              ...rows,
              {
                key: crypto.randomUUID(),
                id: null,
                label: "",
                kind: "Percentage",
                value: "",
                appliesTo: ["Fees"],
                allMatters: true,
                matterIds: [],
                base: "Gross",
                fromMonth: "",
                toMonth: "",
                itemise: true,
              },
            ])
          }
        >
          <Icon name="add" /> {m.addDiscount}
        </Button>
      )}
    </fieldset>
  );
}

/** How the invoice heads the arrangement's matters (spec §5). */
export function PresentationEditor({
  value,
  onChange,
  matters,
  errors,
  disabled,
}: {
  value: PresentationRow;
  onChange: (value: PresentationRow) => void;
  matters: MatterOption[];
  errors: Record<string, string>;
  disabled?: boolean;
}) {
  const { m } = useI18n(billingMessages);
  const asOne = value.mode === "AsOneMatter";
  return (
    <fieldset className="flex flex-col gap-2" data-tour="arrangement-presentation" disabled={disabled}>
      <legend className="mb-1 text-sm font-semibold">{m.presentation}</legend>
      <p className="text-xs text-muted-foreground">{m.presentationHelp}</p>
      <div className="flex flex-wrap gap-4 text-sm">
        {(["EachMatter", "AsOneMatter"] as const).map((mode) => (
          <label key={mode} className="flex items-center gap-1">
            <input
              type="radio"
              name="presentation"
              checked={value.mode === mode}
              onChange={() => onChange({ ...value, mode })}
            />
            {m[`presentation.${mode}`]}
          </label>
        ))}
      </div>
      {asOne && (
        <div className="grid gap-2 md:grid-cols-2">
          <label className="flex flex-col gap-1 text-xs">
            {m.presentedAsMatter}
            <Select
              value={value.matterId}
              onChange={(e) => onChange({ ...value, matterId: e.target.value })}
              aria-invalid={!!errors.presentedAsMatterId}
            >
              <option value="">{m.presentedAsTitleInstead}</option>
              {matters.map((mt) => (
                <option key={mt.id} value={mt.id}>
                  {mt.label}
                </option>
              ))}
            </Select>
          </label>
          {!value.matterId && (
            <label className="flex flex-col gap-1 text-xs">
              {m.presentedAsTitle}
              <Input
                maxLength={200}
                value={value.title}
                aria-invalid={!!errors.presentedAsTitle}
                onChange={(e) => onChange({ ...value, title: e.target.value })}
              />
            </label>
          )}
          <label className="flex items-center gap-1 text-xs md:col-span-2">
            <input
              type="checkbox"
              checked={value.showLineMatter}
              onChange={(e) => onChange({ ...value, showLineMatter: e.target.checked })}
            />
            {m.showLineMatter}
          </label>
        </div>
      )}
      {(errors.presentedAsTitle || errors.presentedAsMatterId) && (
        <p role="alert" className="text-xs text-destructive">
          {errors.presentedAsTitle ?? errors.presentedAsMatterId}
        </p>
      )}
    </fieldset>
  );
}

/** Shows how a typed value was read ("= R$ 300,00", "= 10,00%"), or that it isn't a number in the User's language. */
function ReadBack({ id, text, percent, currency }: { id: string; text: string; percent: boolean; currency: string }) {
  const { m, money, number, locale } = useI18n(billingMessages);
  const value = parseDecimalInput(text, locale);
  if (value === null) return null;
  const shown = percent ? `${number(value)}%` : money(value, /^[A-Z]{3}$/.test(currency) ? currency : "BRL");
  return (
    <span
      id={id}
      className={`text-xs ${Number.isNaN(value) ? "text-destructive" : "text-muted-foreground"}`}
      aria-live="polite"
    >
      {Number.isNaN(value) ? m.invalidNumber : `= ${shown}`}
    </span>
  );
}
