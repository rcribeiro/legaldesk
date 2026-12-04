import { useMemo, useState } from "react";

import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import {
  addIsoDays,
  calendarOf,
  dueDate,
  parseMonthDays,
  validTerms,
  WEEKDAYS,
  type PaymentTerms,
  type Weekday,
} from "./payment-terms";
import { firmToday } from "./firm-month";
import { usePaymentTermsArrangement, usePaymentTermsOffice } from "./payment-terms-calendar";
import { paymentTermsMessages } from "./payment-terms-messages";

type Mode = "none" | "monthDays" | "weekdays";
const modeOf = (t: PaymentTerms): Mode => (t.monthDays.length ? "monthDays" : t.weekdays.length ? "weekdays" : "none");

/**
 * Today in Brasília as yyyy-MM-dd (the firm's day), the business days of the next four months on the billing office's calendar of the
 * arrangement being edited (the firm's calendar without one), and whether a due date found on a non-business day moves (Tenant
 * Setting billing.dueDateNextBusinessDay), for the example.
 */
function useExampleCalendar() {
  const arrangementId = usePaymentTermsArrangement();
  const today = useMemo(() => firmToday(), []);
  const until = useMemo(() => addIsoDays(today, 120), [today]);
  const rules = useApi<{ moveToBusinessDay: boolean; officeId: string | null }>(
    `/api/payment-terms/rules${arrangementId ? `?arrangementId=${arrangementId}` : ""}`,
  );
  // A Payor with its own billing office counts on that office's calendar (even before the arrangement is saved).
  const payorOffice = usePaymentTermsOffice();
  const officeId = payorOffice ?? (rules.status === "ok" ? rules.data.officeId : undefined);
  const days = useApi<{ holidays: { date: string }[] }>(
    officeId === undefined
      ? null
      : `/api/business-days?from=${today}&to=${until}${officeId ? `&officeId=${officeId}` : ""}`,
  );
  return {
    today,
    isBusinessDay: days.status === "ok" ? calendarOf(days.data.holidays.map((h) => h.date)) : null,
    move: rules.status === "ok" ? rules.data.moveToBusinessDay : true,
  };
}

/**
 * Edits Payment Terms (docs/specs/invoices.md §3.5): days after the invoice date (calendar or business), then days of the month or
 * weekdays, with a live example of the due date of an invoice issued today, computed by the same rule as the server
 * (payment-terms.ts, tests/conformance/due-dates.json) on the billing office's calendar.
 */
export function PaymentTermsEditor({
  id,
  value,
  onChange,
}: {
  id: string;
  value: PaymentTerms;
  onChange: (terms: PaymentTerms) => void;
}) {
  const { m, format, date } = useI18n(paymentTermsMessages);
  const [mode, setMode] = useState<Mode>(modeOf(value));
  const [daysText, setDaysText] = useState(value.monthDays.join(", "));
  const { today, isBusinessDay, move } = useExampleCalendar();
  const example = isBusinessDay && validTerms(value) ? dueDate(today, value, 0, isBusinessDay, move) : null;

  const toggleWeekday = (w: Weekday) => {
    const next = value.weekdays.includes(w) ? value.weekdays.filter((x) => x !== w) : [...value.weekdays, w];
    onChange({ ...value, weekdays: WEEKDAYS.filter((x) => next.includes(x)) });
  };

  return (
    <div className="flex flex-col gap-3" data-tour={`${id}-editor`}>
      <div className="flex flex-wrap items-end gap-3">
        <Field id={`${id}-days`} label={m.daysAfterIssue} help={m.daysAfterIssueHelp} className="w-44">
          <Input
            inputMode="numeric"
            value={String(value.daysAfterIssue)}
            onChange={(e) =>
              onChange({ ...value, daysAfterIssue: /^\d{1,3}$/.test(e.target.value) ? Number(e.target.value) : -1 })
            }
          />
        </Field>
        <label className="flex h-[34px] items-center gap-2 text-sm">
          <Checkbox
            checked={value.businessDays}
            onChange={(e) => onChange({ ...value, businessDays: e.target.checked })}
          />
          {m.businessDays}
        </label>
        <Field id={`${id}-then`} label={m.then} className="w-56">
          <Select
            value={mode}
            onChange={(e) => {
              const next = e.target.value as Mode;
              setMode(next);
              onChange({
                ...value,
                monthDays: next === "monthDays" ? (parseMonthDays(daysText) ?? []) : [],
                monthDaysBusiness: next === "monthDays" && value.monthDaysBusiness,
                weekdays: next === "weekdays" ? value.weekdays : [],
                lastWeekOfMonth: next === "weekdays" && value.lastWeekOfMonth,
              });
            }}
          >
            <option value="none">{m["then.none"]}</option>
            <option value="monthDays">{m["then.monthDays"]}</option>
            <option value="weekdays">{m["then.weekdays"]}</option>
          </Select>
        </Field>
      </div>
      {mode === "monthDays" && (
        <div className="flex flex-wrap items-end gap-3">
          <Field
            id={`${id}-month-days`}
            label={m.monthDays}
            help={m.monthDaysHelp}
            error={parseMonthDays(daysText) === null ? m.invalid : undefined}
            className="w-80"
          >
            <Input
              value={daysText}
              placeholder="15, 30"
              onChange={(e) => {
                setDaysText(e.target.value);
                onChange({ ...value, monthDays: parseMonthDays(e.target.value) ?? value.monthDays });
              }}
            />
          </Field>
          <label className="flex h-[34px] items-center gap-2 text-sm">
            <Checkbox
              checked={value.monthDaysBusiness}
              onChange={(e) => onChange({ ...value, monthDaysBusiness: e.target.checked })}
            />
            {m.monthDaysBusiness}
          </label>
        </div>
      )}
      {mode === "weekdays" && (
        <fieldset className="flex flex-wrap items-center gap-3">
          <legend className="mb-1 text-xs font-semibold tracking-[0.06em]">{m.weekdays}</legend>
          {WEEKDAYS.map((w) => (
            <label key={w} className="flex items-center gap-1 text-sm">
              <Checkbox checked={value.weekdays.includes(w)} onChange={() => toggleWeekday(w)} />
              {m[`weekday.${w}`]}
            </label>
          ))}
          <label className="flex items-center gap-2 text-sm" title={m.lastWeekOfMonthHelp}>
            <Checkbox
              checked={value.lastWeekOfMonth}
              onChange={(e) => onChange({ ...value, lastWeekOfMonth: e.target.checked })}
            />
            {m.lastWeekOfMonth}
          </label>
          <p className="w-full text-xs text-muted-foreground">{m.lastWeekOfMonthHelp}</p>
        </fieldset>
      )}
      {example && (
        <p className="text-sm text-muted-foreground" role="status">
          {format(m.example, { issue: date(today), due: date(example) })}
        </p>
      )}
    </div>
  );
}
