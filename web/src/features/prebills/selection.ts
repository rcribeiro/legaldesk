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

/** 10⁻¹⁰ units in a cent: the summary's value is rounded to cents here, as the server's `Money.Round` does. */
const CENT = 10n ** BigInt(SCALE - 2);

/**
 * Rounds to cents half away from zero (`MidpointRounding.AwayFromZero`, the server's one rounding rule for money), on the exact sum,
 * so the display never rounds a binary double: 0,005 + 0,010 is R$ 0,02, as the totals row says.
 */
function toCents(total: bigint): bigint {
  const negative = total < 0n;
  const abs = negative ? -total : total;
  const cents = (abs + CENT / 2n) / CENT;
  return (negative ? -cents : cents) * CENT;
}

/**
 * What the selection bar says about the checked lines (docs/specs/prebill-review-ux-v2.md §2.3): how many, and the Billable Time and
 * value of those that count in the totals (a non-billable line is out of them, as in the totals row). Minutes are whole numbers; the
 * values are added as exact decimals and rounded once to cents. Exact for the values the API sends as JSON numbers, which hold up to
 * 15 significant digits (R$ 99.999.999.999,9999 and smaller), far above any line. `value` is null without amounts (or none valued).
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
  return { count: lines.length, minutes, value: valued ? fromUnits(toCents(total)) : null };
}

/**
 * The sum of exact decimal values (each at most 10 decimals, as the API sends them), rounded once to cents half away from zero:
 * the parts of a Descrição totals walk (each part's unrounded `walk.value`) added as the server would add the whole.
 */
export function exactCents(values: readonly number[]): number {
  let total = 0n;
  for (const v of values) total += units(v);
  return fromUnits(toCents(total));
}

/** A line as *Zerar* left it, and as it was before: what Desfazer works from. */
export type ZeroedLine = { before: PrebillLine; after: PrebillLine };

/**
 * Which zeroed lines Desfazer may still put back: those whose entry is as *Zerar* left it (same version, Billable Time still the
 * answer's). A line changed since, by the User or by another reviewer whose save the grid has read, is left as it is and counted.
 * The requests then carry the versions of *Zerar*'s answer, so a change the grid hasn't read is refused by the server too.
 */
export function zeroUndoTargets(
  zeroed: readonly ZeroedLine[],
  current: (id: string) => PrebillLine | undefined,
): { lines: ZeroedLine[]; changed: number } {
  const lines: ZeroedLine[] = [];
  for (const z of zeroed) {
    const now = current(z.after.id) ?? z.after;
    if (now.entryVersion === z.after.entryVersion && now.minutes === z.after.minutes) lines.push(z);
  }
  return { lines, changed: zeroed.length - lines.length };
}

/**
 * How to undo *Zerar* on these lines: a line whose Billable Time was its original gets it back with the per-field "back to original"
 * (so it follows the Worked Time again when it did); a line already edited gets its earlier time set again, one request per distinct
 * time. Each request sends the lines as *Zerar* left them (`after`).
 */
export function zeroUndoPlan(zeroed: readonly ZeroedLine[]): {
  restore: PrebillLine[];
  set: { minutes: number; lines: PrebillLine[] }[];
} {
  const restore: PrebillLine[] = [];
  const byMinutes = new Map<number, PrebillLine[]>();
  for (const { before, after } of zeroed) {
    const changed = ((before.changedFields ?? 0) & CHANGED.billableMinutes) !== 0;
    if (!changed || before.minutes === null) {
      restore.push(after);
      continue;
    }
    byMinutes.set(before.minutes, [...(byMinutes.get(before.minutes) ?? []), after]);
  }
  return { restore, set: [...byMinutes].map(([minutes, lines]) => ({ minutes, lines })) };
}
