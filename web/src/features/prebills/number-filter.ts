/**
 * The Pre-bills list's *Número* filter (docs/specs/prebill-emission.md §3.13): what the User types, "98" or a range "90-120" (a dash, an
 * en dash or "a"), as the list's `f` condition on the number (`number:eq:98`, `number:between:90,120`). Null: not a number or a range;
 * an empty text is no filter.
 */
export function numberCondition(text: string): string | null | undefined {
  const t = text.trim();
  if (!t) return undefined;
  const one = /^\d{1,10}$/.exec(t);
  if (one) return `number:eq:${Number(t)}`;
  const range = /^(\d{1,10})\s*(?:-|–|a|to)\s*(\d{1,10})$/i.exec(t);
  if (!range) return null;
  const [from, to] = [Number(range[1]), Number(range[2])].sort((a, b) => a - b);
  return from === to ? `number:eq:${from}` : `number:between:${from},${to}`;
}
