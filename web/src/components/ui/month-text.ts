/**
 * Months typed as text (see `MonthInput`): "12/2026", "1/2027", "122026" (a phone keypad has no "/") or the ISO "2026-12"
 * read as the ISO month; anything else
 * is not a month. Pure, so `node --test` runs it.
 */
export function parseMonth(text: string): string | null {
  const t = text.trim();
  const iso = /^(\d{4})-(\d{1,2})$/.exec(t);
  const typed = /^(\d{1,2})\s*[/.\- ]?\s*(\d{4})$/.exec(t);
  const [year, month] = iso ? [iso[1]!, iso[2]!] : typed ? [typed[2]!, typed[1]!] : [null, null];
  if (year === null || month === null) return null;
  const n = Number(month);
  if (n < 1 || n > 12 || Number(year) < 1900) return null;
  return `${year}-${String(n).padStart(2, "0")}`;
}

/** An ISO month (yyyy-MM) as typed: "12/2026"; anything else as is. */
export function monthText(iso: string): string {
  const m = /^(\d{4})-(\d{2})$/.exec(iso);
  return m ? `${m[2]}/${m[1]}` : iso;
}
