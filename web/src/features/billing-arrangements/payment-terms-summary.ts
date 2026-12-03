import { useI18n } from "@/i18n/i18n";

import type { PaymentTerms } from "./payment-terms";
import { paymentTermsMessages } from "./payment-terms-messages";

/** A short text for the terms ("10 dias após a emissão; dia 15, 30 do mês"), in the User's language. */
export function usePaymentTermsSummary() {
  const { m, format } = useI18n(paymentTermsMessages);
  return (t: PaymentTerms | null, firmDays: number) => {
    if (!t) return format(m.noneShort, { days: firmDays });
    const parts = [format(t.businessDays ? m.summaryBusinessDays : m.summaryDays, { days: t.daysAfterIssue })];
    if (t.monthDays.length) parts.push(format(m.summaryMonthDays, { days: t.monthDays.join(", ") }));
    if (t.weekdays.length) {
      const names = t.weekdays.map((w) => m[`weekday.${w}`]).join(", ");
      parts.push(format(t.lastWeekOfMonth ? m.summaryLast : m.summaryWeekdays, { days: names }));
    }
    return parts.join("; ");
  };
}
