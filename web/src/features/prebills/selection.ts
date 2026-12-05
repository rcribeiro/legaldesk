import { CHANGED, type PrebillLine } from "./api.ts";

/** Scale of a line value as the server keeps it (`numeric(24,10)`): sums are exact in units of 10⁻¹⁰. */
const SCALE = 10;

/** A decimal number as an integer of 10⁻¹⁰ units (the API sends at most 10 decimals). */
function units(value: number): bigint {
  const [whole, fraction = ""] = value.toFixed(SCALE).split(".");
  const sign = whole!.startsWith("-") ? -1n : 1n;
  return sign * (BigInt(whole!.replace("-", "")) * 10n ** BigInt(SCALE) + BigInt(fraction.padEnd(SCALE, "0")));
}

/** Back from 10⁻¹⁰ units to a number, for display only (the sum itself was exact). */
function fromUnits(total: bigint): number {
  const negative = total < 0n;
  const abs = negative ? -total : total;
  const base = 10n ** BigInt(SCALE);
  const text = `${abs / base}.${(abs % base).toString().padStart(SCALE, "0")}`;
  return Number(negative ? `-${text}` : text);
}

/**
 * What the selection bar says about the checked lines (docs/specs/prebill-review-ux-v2.md §2.3): how many, and the Billable Time and
 * value of those that count in the totals (a non-billable line is out of them, as in the totals row). Minutes are whole numbers and the
 * values are added as exact decimals; `value` is null without amounts (or with no line valued).
 */
export function selectionSummary(lines: readonly PrebillLine[]): {
  count: number;
  minutes: number;
  value: number | null;
} {
  let minutes = 0;
  let total = 0n;
  let valued = false;
  for (const line of lines) {
    if (line.state !== "Billable") continue;
    minutes += line.minutes ?? 0;
    if (line.value !== null) {
      total += units(line.value);
      valued = true;
    }
  }
  return { count: lines.length, minutes, value: valued ? fromUnits(total) : null };
}

/**
 * How to undo *Zerar* on these lines (each as it was before): a line whose Billable Time was its original gets it back with the
 * per-field "back to original" (so it follows the Worked Time again when it did); a line already edited gets its earlier time set
 * again, one request per distinct time.
 */
export function zeroUndoPlan(before: readonly PrebillLine[]): {
  restore: PrebillLine[];
  set: { minutes: number; lines: PrebillLine[] }[];
} {
  const restore: PrebillLine[] = [];
  const byMinutes = new Map<number, PrebillLine[]>();
  for (const line of before) {
    const changed = ((line.changedFields ?? 0) & CHANGED.billableMinutes) !== 0;
    if (!changed || line.minutes === null) {
      restore.push(line);
      continue;
    }
    byMinutes.set(line.minutes, [...(byMinutes.get(line.minutes) ?? []), line]);
  }
  return { restore, set: [...byMinutes].map(([minutes, lines]) => ({ minutes, lines })) };
}
