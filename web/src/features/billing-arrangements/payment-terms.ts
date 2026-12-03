/**
 * Payment Terms (glossary; docs/specs/invoices.md §3.5) in the browser: the due date an Invoice issued on a date would get, for
 * the example the Payment Terms editor shows. The same rule as the server's PaymentTerms.DueDate, checked by the same cases
 * (tests/conformance/due-dates.json). Dates are ISO strings (yyyy-MM-dd), computed in UTC so no time zone moves a day.
 */
export const WEEKDAYS = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"] as const;
export type Weekday = (typeof WEEKDAYS)[number];

export type PaymentTerms = {
  daysAfterIssue: number;
  businessDays: boolean;
  monthDays: number[];
  monthDaysBusiness: boolean;
  weekdays: Weekday[];
  lastWeekOfMonth: boolean;
};

export const EMPTY_TERMS: PaymentTerms = {
  daysAfterIssue: 0,
  businessDays: false,
  monthDays: [],
  monthDaysBusiness: false,
  weekdays: [],
  lastWeekOfMonth: false,
};

const parse = (iso: string) => new Date(`${iso}T00:00:00Z`);
// eslint-disable-next-line no-restricted-syntax -- arithmetic on date-only values kept at UTC midnight, never an instant
const iso = (d: Date) => d.toISOString().slice(0, 10);
const add = (d: Date, days: number) => new Date(d.getTime() + days * 86_400_000);
const daysInMonth = (year: number, month: number) => new Date(Date.UTC(year, month + 1, 0)).getUTCDate();
const weekday = (d: Date) => WEEKDAYS[d.getUTCDay()]!;

/**
 * The due date of an Invoice issued on `issue`; `terms` null is the old rule (`defaultDays`, then the next business day). A date
 * found by a month day or weekday moves to the next business day when `moveToBusinessDay` (Tenant Setting
 * billing.dueDateNextBusinessDay).
 */
export function dueDate(
  issue: string,
  terms: PaymentTerms | null,
  defaultDays: number,
  isBusinessDay: (iso: string) => boolean,
  moveToBusinessDay: boolean,
): string {
  const business = (d: Date) => isBusinessDay(iso(d));
  const nextBusiness = (d: Date) => {
    while (!business(d)) d = add(d, 1);
    return d;
  };
  const previousBusiness = (d: Date) => {
    while (!business(d)) d = add(d, -1);
    return d;
  };

  const start = parse(issue);
  if (!terms) return iso(nextBusiness(add(start, defaultDays)));

  let reference = start;
  if (terms.businessDays) {
    for (let left = terms.daysAfterIssue; left > 0;) {
      reference = add(reference, 1);
      if (business(reference)) left--;
    }
  } else {
    reference = add(start, terms.daysAfterIssue);
  }

  const year = reference.getUTCFullYear();
  const month = reference.getUTCMonth();
  let result = reference;
  let found = false;
  if (terms.monthDays.length > 0) {
    for (const day of [...terms.monthDays].sort((a, b) => a - b)) {
      let candidate = new Date(Date.UTC(year, month, Math.min(day, daysInMonth(year, month))));
      if (terms.monthDaysBusiness) {
        const next = nextBusiness(candidate);
        candidate = next.getUTCMonth() === month ? next : previousBusiness(candidate);
      }
      if (candidate >= reference && candidate.getUTCMonth() === month) {
        result = candidate;
        found = true;
        break;
      }
    }
    if (!found) {
      const next = new Date(Date.UTC(year, month + 1, 1));
      const day = Math.min(Math.min(...terms.monthDays), daysInMonth(next.getUTCFullYear(), next.getUTCMonth()));
      result = new Date(Date.UTC(next.getUTCFullYear(), next.getUTCMonth(), day));
    }
  } else if (terms.weekdays.length > 0) {
    found = true;
    if (terms.lastWeekOfMonth) {
      for (let m = 0; ; m++) {
        let d = new Date(Date.UTC(year, month + m + 1, 0));
        while (!terms.weekdays.includes(weekday(d))) d = add(d, -1);
        if (d >= reference) {
          result = d;
          break;
        }
      }
    } else {
      let d = reference;
      while (!terms.weekdays.includes(weekday(d))) d = add(d, 1);
      result = d;
    }
  }

  return iso(found && !moveToBusinessDay ? result : nextBusiness(result));
}

/**
 * The days after issue when there are no Payment Terms (SISJURI's old rule): the Client's national or foreign-currency days by the
 * Invoice's currency, else the Tenant's. The same rule as the server's PaymentTerms.DefaultDays.
 */
export function defaultDays(
  foreignCurrency: boolean,
  clientNational: number | null,
  clientForeign: number | null,
  tenantNational: number,
  tenantForeign: number,
): number {
  return foreignCurrency ? (clientForeign ?? tenantForeign) : (clientNational ?? tenantNational);
}

/** Weekends and the given holidays: the calendar the editor's example uses (the Tenant's, from /api/business-days). */
export function calendarOf(holidays: readonly string[]) {
  const off = new Set(holidays);
  return (day: string) => {
    const w = parse(day).getUTCDay();
    return w !== 0 && w !== 6 && !off.has(day);
  };
}

/** Days typed as "15, 30": the numbers, or null when one isn't a day of the month. */
export function parseMonthDays(text: string): number[] | null {
  const parts = text
    .split(/[,;\s]+/)
    .map((p) => p.trim())
    .filter(Boolean);
  if (parts.some((p) => !/^\d{1,2}$/.test(p) || Number(p) < 1 || Number(p) > 31)) return null;
  return [...new Set(parts.map(Number))].sort((a, b) => a - b);
}

/** Whether the terms are what the server accepts (it checks again). */
export function validTerms(t: PaymentTerms) {
  return (
    Number.isInteger(t.daysAfterIssue) &&
    t.daysAfterIssue >= 0 &&
    t.daysAfterIssue <= 365 &&
    !(t.monthDays.length && t.weekdays.length)
  );
}

/** The day `days` after an ISO date, as an ISO date. */
export function addIsoDays(day: string, days: number) {
  return iso(add(parse(day), days));
}
