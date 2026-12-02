/**
 * Time worked as the User types it, and as LegalDesk shows it (h:mm and Decimal Hours). Pure functions, so they run in
 * `node --test`. The server is authoritative: it rounds up to the Tenant's Billing Increment and checks the limits on save.
 * `roundUp`, `billableMinutes`, `toDecimalHours` and `fromDecimalHours` mirror `Durations` (TimeExpense.Contracts, ADR-0044) and run the same
 * cases (tests/conformance/durations.json). Integer arithmetic only: no floating point touches a duration.
 */

/** A day has at most 24 hours (1440 minutes) for one Professional. */
export const MAX_MINUTES = 24 * 60;

/**
 * Minutes from what the User typed, or null when it is empty, not understood, zero or negative. Accepted:
 * - "1:30", "01:30", "0:45", "24:00": hours and minutes (minutes below 60);
 * - "1,5", "1.5", "0,25": fractional hours, with a comma or a point;
 * - "1h30", "1h", "1h30m": hours with "h", optionally followed by minutes;
 * - "90m", "90min", "45m": minutes;
 * - "2", "08": a bare whole number means hours, as LegalDesk 12's HM field does ("08" is 8 hours, not 8 minutes).
 * Spaces are ignored and letters may be in any case. Limits (at most 24 hours) are checked by the caller.
 */
export function parseDuration(text: string): number | null {
  const value = text.replace(/\s+/g, "").toLowerCase();
  if (!value) return null;
  let minutes: number | null = null;
  let match: RegExpExecArray | null;
  if ((match = /^(\d{1,3}):(\d{2})$/.exec(value))) {
    const m = Number(match[2]);
    if (m < 60) minutes = Number(match[1]) * 60 + m;
  } else if ((match = /^(\d*)[.,](\d+)h?$/.exec(value))) {
    minutes = fromDecimalHours(`${match[1] || "0"}.${match[2]}`);
  } else if ((match = /^(\d{1,3})h(?:(\d{1,2})(?:m|min)?)?$/.exec(value))) {
    const m = match[2] ? Number(match[2]) : 0;
    if (m < 60) minutes = Number(match[1]) * 60 + m;
  } else if ((match = /^(\d{1,5})(?:m|min)$/.exec(value))) {
    minutes = Number(match[1]);
  } else if ((match = /^(\d{1,3})$/.exec(value))) {
    minutes = Number(match[1]) * 60;
  }
  return minutes !== null && minutes > 0 ? minutes : null;
}

/**
 * When fractional hours with two digits look like minutes ("1,05", "2.30"), the h:mm the User may have meant ("1:05"),
 * so the form can point out that a comma means a fraction of an hour. Null otherwise.
 */
export function decimalAsClock(text: string): string | null {
  const match = /^(\d+)[.,](\d{2})h?$/.exec(text.replace(/\s+/g, "").toLowerCase());
  return match && Number(match[2]) < 60 ? `${Number(match[1])}:${match[2]}` : null;
}

/**
 * Rounds whole minutes up to the next multiple of the Billing Increment (61 → 70 with 10, 7 → 12 with 6). Zero or less is
 * returned as it is (the caller refuses it).
 */
export function roundUp(minutes: number, increment: number): number {
  if (!Number.isInteger(increment) || increment < 1)
    throw new RangeError(`The billing increment must be a whole number of minutes from 1, not ${increment}.`);
  if (minutes <= 0) return minutes;
  const step = increment;
  const remainder = minutes % step;
  return remainder === 0 ? minutes : minutes - remainder + step;
}

/**
 * Billable Time (glossary) from the minutes a reviewer typed: rounded up to the Billing Increment like worked time, 0 kept
 * (bill nothing), more than the worked time allowed (ADR-0053 §1); null when negative or over 24 hours after rounding.
 * Mirrors `Durations.BillableMinutes`.
 */
export function billableMinutes(minutes: number, increment: number): number | null {
  if (!Number.isInteger(minutes)) return null;
  const rounded = roundUp(minutes, increment);
  return rounded >= 0 && rounded <= MAX_MINUTES ? rounded : null;
}

/**
 * Productive Time (glossary) from the minutes a reviewer typed on an entry of `worked` minutes: rounded up to the Billing
 * Increment, 0 kept, never above the worked time (capped at it when only the rounding passes it); null when negative or above
 * it. Mirrors `Durations.ProductiveMinutes`.
 */
export function productiveMinutes(minutes: number, increment: number, worked: number): number | null {
  if (!Number.isInteger(minutes) || minutes < 0 || minutes > worked) return null;
  return Math.min(roundUp(minutes, increment), worked);
}

/**
 * Decimal Hours (glossary) of a number of minutes, as a canonical string with a point and two decimals: minutes / 60,
 * rounded to hundredths, halves away from zero (10 → "0.17", 90 → "1.50"). Convert a total, never sum converted values.
 */
export function toDecimalHours(minutes: number): string {
  const scaled = BigInt(Math.abs(Math.trunc(minutes))) * 100n; // hundredths of an hour, times 60
  const hundredths = scaled / 60n + ((scaled % 60n) * 2n >= 60n ? 1n : 0n);
  const sign = minutes < 0 && hundredths > 0n ? "-" : ""; // never "-0.00"
  const text = hundredths.toString().padStart(3, "0");
  return `${sign}${text.slice(0, -2)}.${text.slice(-2)}`;
}

/**
 * Whole minutes in a decimal number of hours written with a point ("1.5", "-0.0125"), to the nearest minute, halves away
 * from zero; null when it isn't such a number.
 */
export function fromDecimalHours(hours: string): number | null {
  const match = /^(-?)(\d*)(?:\.(\d*))?$/.exec(hours.trim());
  if (!match || (!match[2] && !match[3])) return null;
  const fraction = match[3] ?? "";
  const scale = 10n ** BigInt(fraction.length);
  const scaled = (BigInt(match[2] || "0") * scale + BigInt(fraction || "0")) * 60n; // minutes, times scale
  const whole = scaled / scale + ((scaled % scale) * 2n >= scale ? 1n : 0n);
  return Number(match[1] ? -whole : whole);
}

/** Decimal Hours shown in the User's language: the canonical string with the locale's decimal separator ("1,50" in pt-BR). */
export function formatDecimalHours(minutes: number, locale: string): string {
  const separator = new Intl.NumberFormat(locale).formatToParts(1.5).find((p) => p.type === "decimal")?.value ?? ".";
  const [whole = "0", hundredths = "00"] = toDecimalHours(minutes).split(".");
  const grouped = new Intl.NumberFormat(locale).format(BigInt(whole.replace("-", "")));
  return `${whole.startsWith("-") ? "-" : ""}${grouped}${separator}${hundredths}`;
}

/** Minutes as h:mm, e.g. 90 → "1:30", 5 → "0:05", 600 → "10:00". */
export function formatDuration(minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

/** Adds days to an ISO date (yyyy-MM-dd), in UTC so no time zone shifts the day. */
export function addDays(iso: string, days: number): string {
  const date = new Date(`${iso}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
  return date.toISOString().slice(0, 10);
}

/** The Monday that starts the week of an ISO date (weeks start on Monday, as in Brazil's ISO 8601 usage). */
export function weekStart(iso: string): string {
  const day = new Date(`${iso}T00:00:00Z`).getUTCDay(); // 0 = Sunday
  return addDays(iso, day === 0 ? -6 : 1 - day);
}

/**
 * The minutes a form saves: the stored minutes as they are while the typed time still shows them (so editing another field of
 * a migrated 65-minute entry, or one saved under another increment, never changes its time, ADR-0034 §3), or the newly typed
 * time rounded up to the Billing Increment. Null when the typed time isn't understood.
 */
export function minutesToSave(typed: string, stored: number | null, increment: number): number | null {
  if (stored !== null && typed.trim() === formatDuration(stored)) return stored;
  const parsed = parseDuration(typed);
  return parsed === null ? null : roundUp(parsed, increment);
}
