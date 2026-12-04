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

// CLDR's regions whose week starts on Sunday or Saturday (the rest start on Monday), for browsers without Intl week info.
const SUNDAY_FIRST = new Set(
  "AG AS BD BR BS BT BW BZ CA CN CO DM DO ET GT GU HK HN ID IL IN JM JP KE KH KR LA MH MM MO MT MX MZ NI NP PA PE PH PK PR PT PY SA SG SV TH TT TW UM US VE VI WS YE ZA ZW".split(
    " ",
  ),
);
const SATURDAY_FIRST = new Set("AE AF BH DJ DZ EG IQ IR JO KW LY OM QA SD SY".split(" "));

/**
 * The first day of the week (0 Sunday … 6 Saturday) where an Intl locale is spoken: Sunday in en-US and pt-BR, Monday in en-GB
 * and es-AR. The same locale as {@link dateOrder}, so a calendar's week and its typed dates always agree.
 */
export function weekStart(intlLocale: string): number {
  try {
    const locale = new Intl.Locale(intlLocale) as Intl.Locale & {
      getWeekInfo?: () => { firstDay: number };
      weekInfo?: { firstDay: number };
    };
    const info = locale.getWeekInfo?.() ?? locale.weekInfo;
    if (info) return info.firstDay % 7;
    const region = locale.maximize().region ?? "";
    return SUNDAY_FIRST.has(region) ? 0 : SATURDAY_FIRST.has(region) ? 6 : 1;
  } catch {
    return 0;
  }
}

/** An ISO date brought inside [min, max] (either may be missing). */
export function clampDate(iso: string, min?: string, max?: string): string {
  if (min && iso < min) return min;
  if (max && iso > max) return max;
  return iso;
}

/**
 * Where a key moves a calendar's focused day (the WAI-ARIA date picker grid): arrows a day or a week, Page Up/Down a month,
 * Home/End the first and last day of the week. Kept inside [min, max], so the focus never lands on a day that can't be chosen.
 * Null for any other key.
 */
export function calendarMove(focus: string, key: string, firstDay: number, min?: string, max?: string): string | null {
  const [y, m, d] = focus.split("-").map(Number) as [number, number, number];
  const weekday = (new Date(Date.UTC(y, m - 1, d)).getUTCDay() - firstDay + 7) % 7;
  const by: Record<string, { days?: number; months?: number }> = {
    ArrowLeft: { days: -1 },
    ArrowRight: { days: 1 },
    ArrowUp: { days: -7 },
    ArrowDown: { days: 7 },
    PageUp: { months: -1 },
    PageDown: { months: 1 },
    Home: { days: -weekday },
    End: { days: 6 - weekday },
  };
  const step = by[key];
  return step ? clampDate(shiftDate(focus, step), min, max) : null;
}

/** The calendar's title ("Novembro de 2026"): the month's first letter in capitals, not every word (CSS `capitalize` made "De"). */
export function monthTitle(intl: string, year: number, month: number): string {
  const text = new Intl.DateTimeFormat(intl, { month: "long", year: "numeric", timeZone: "UTC" }).format(
    new Date(Date.UTC(year, month - 1, 1)),
  );
  return capitalizeFirst(text, intl);
}

/** Only the first letter in capitals ("dezembro de 2026" becomes "Dezembro de 2026"); CSS `capitalize` would also change "de". */
export function capitalizeFirst(text: string, intl: string): string {
  return text.charAt(0).toLocaleUpperCase(intl) + text.slice(1);
}
