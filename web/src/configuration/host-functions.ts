/**
 * Functions the platform adds to CEL (ADR-0023). Twin of
 * src/Platform/Configuration/Infrastructure/Expressions/HostFunctions.cs: same names, same semantics, covered by
 * tests/conformance/expressions.json. Add both and a case, or neither.
 */

/** Rounds the shortest decimal form of `value` (so 1.005 is 1.005, not 1.00499…) to `places`. */
function roundDecimal(value: number, places: number, mode: "halfUp" | "halfEven"): number {
  if (places < 0 || places > 10) throw new RangeError("Rounding places must be between 0 and 10.");
  const [int, frac = ""] = Math.abs(value).toString().split(".");
  if (value.toString().includes("e")) return Number(value.toFixed(places));
  if (frac.length <= places) return value;
  const kept = BigInt(int + frac.slice(0, places));
  const rest = frac.slice(places);
  const first = Number(rest[0]);
  const exactlyHalf = first === 5 && /^0*$/.test(rest.slice(1));
  const up = exactlyHalf ? mode === "halfUp" || kept % 2n === 1n : first >= 5;
  const digits = (up ? kept + 1n : kept).toString().padStart(places + 1, "0");
  const result = Number(places === 0 ? digits : `${digits.slice(0, -places)}.${digits.slice(-places)}`);
  return value < 0 ? -result : result;
}

/** Rounds half away from zero (1.005 → 1.01). */
export const roundHalfUp = (value: number, places: number) => roundDecimal(value, places, "halfUp");

/** Rounds per ABNT NBR 5891, half to even (2.345 → 2.34). */
export const roundAbnt = (value: number, places: number) => roundDecimal(value, places, "halfEven");

const ISO = /^\d{4}-\d{2}-\d{2}$/;

function parseDate(iso: string): Date {
  if (!ISO.test(iso)) throw new RangeError(`Not an ISO date (yyyy-MM-dd): ${iso}`);
  return new Date(`${iso}T12:00:00Z`);
}

// eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
const iso = (date: Date) => date.toISOString().slice(0, 10);

/** Adds business days, skipping Saturdays, Sundays and the given ISO holidays. */
export function addBusinessDays(isoDate: string, days: number, holidays: readonly string[]): string {
  if (days < 0 || days > 3660) throw new RangeError("Business days must be between 0 and 3660.");
  const skip = new Set(holidays.map((h) => iso(parseDate(h))));
  const date = parseDate(isoDate);
  let left = days;
  while (left > 0) {
    date.setUTCDate(date.getUTCDate() + 1);
    const day = date.getUTCDay();
    if (day !== 0 && day !== 6 && !skip.has(iso(date))) left--;
  }
  return iso(date);
}

/** Whole months from the first ISO date to the second (negative if the second is earlier). */
export function monthsBetween(from: string, to: string): number {
  const a = parseDate(from);
  const b = parseDate(to);
  const months = (b.getUTCFullYear() - a.getUTCFullYear()) * 12 + (b.getUTCMonth() - a.getUTCMonth());
  return months - (b.getUTCDate() < a.getUTCDate() ? 1 : 0);
}

/** Calendar days from the first ISO date to the second (negative if the second is earlier). */
export const daysBetween = (from: string, to: string) =>
  Math.round((parseDate(to).getTime() - parseDate(from).getTime()) / 86_400_000);

/** CEL strings extension: characters [start, end). */
export function substring(text: string, start: number, end: number): string {
  if (start < 0 || end > text.length || start > end) throw new RangeError("substring: index out of range");
  return text.slice(start, end);
}

export const lowerAscii = (text: string) => text.toLowerCase();
export const upperAscii = (text: string) => text.toUpperCase();
