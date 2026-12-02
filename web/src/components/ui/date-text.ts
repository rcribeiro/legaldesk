/**
 * Dates typed as text (see `DateInput`), in the order of the User's language: day first ("dmy", 03/04/2026 is 3 April) or
 * month first ("mdy", 03/04/2026 is March 4). Pure, so `node --test` runs it.
 */
export type DateOrder = "dmy" | "mdy";

/** The order an Intl locale writes a short date in: en-US is month first; pt-BR, es-AR and en-GB are day first. */
export function dateOrder(intlLocale: string): DateOrder {
  const parts = new Intl.DateTimeFormat(intlLocale, { timeZone: "UTC" }).formatToParts(
    new Date(Date.UTC(2026, 11, 31)),
  );
  const day = parts.findIndex((p) => p.type === "day");
  const month = parts.findIndex((p) => p.type === "month");
  return month >= 0 && month < day ? "mdy" : "dmy";
}

/**
 * The ISO date (yyyy-MM-dd) of a typed date, or null when it is not a whole, real date. Read: "03/04/2026" (also with ".", "-"
 * or spaces between, and "3/4/2026"), "03042026" (a phone keypad has no "/"), and the ISO "2026-04-03" whatever the order. The
 * year has four digits, so a date half typed is not mistaken for another.
 */
export function parseDate(text: string, order: DateOrder): string | null {
  const t = text.trim();
  const iso = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(t);
  const typed = /^(\d{1,2})\s*[/.\- ]\s*(\d{1,2})\s*[/.\- ]\s*(\d{4})$/.exec(t) ?? /^(\d{2})(\d{2})(\d{4})$/.exec(t);
  let year: number, month: number, day: number;
  if (iso) [year, month, day] = [Number(iso[1]), Number(iso[2]), Number(iso[3])];
  else if (typed) {
    const [first, second] = [Number(typed[1]), Number(typed[2])];
    [day, month] = order === "dmy" ? [first, second] : [second, first];
    year = Number(typed[3]);
  } else return null;
  if (year < 1900 || month < 1 || month > 12 || day < 1 || day > daysIn(year, month)) return null;
  return `${year}-${pad(month)}-${pad(day)}`;
}

/** An ISO date (yyyy-MM-dd) as typed in the order, e.g. "03/04/2026"; anything else as is. */
export function dateText(iso: string, order: DateOrder): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
  if (!m) return iso;
  return order === "dmy" ? `${m[3]}/${m[2]}/${m[1]}` : `${m[2]}/${m[3]}/${m[1]}`;
}

/** The days of a month (February of a leap year has 29). */
export function daysIn(year: number, month: number): number {
  return new Date(Date.UTC(year, month, 0)).getUTCDate();
}

/** An ISO date moved by whole days or months (a month move keeps the day, or the month's last when it has fewer). */
export function shiftDate(iso: string, by: { days?: number; months?: number }): string {
  const [y, m, d] = iso.split("-").map(Number) as [number, number, number];
  if (by.months) {
    const total = y * 12 + (m - 1) + by.months;
    const year = Math.floor(total / 12);
    const month = (total % 12) + 1;
    return `${year}-${pad(month)}-${pad(Math.min(d, daysIn(year, month)))}`;
  }
  const date = new Date(Date.UTC(y, m - 1, d + (by.days ?? 0)));
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value built at UTC midnight, read back in UTC
  return date.toISOString().slice(0, 10);
}

function pad(n: number): string {
  return String(n).padStart(2, "0");
}
