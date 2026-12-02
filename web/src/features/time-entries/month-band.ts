/** The share of the Hours Target recorded, in LegalDesk 12's four bands (pendencias.js:700-731): under 26, 76, 100%, or over. */
export function band(minutes: number, expected: number): "low" | "partial" | "full" | "over" | null {
  if (expected <= 0) return null;
  const share = (minutes / expected) * 100;
  return share < 26 ? "low" : share < 76 ? "partial" : share <= 100 ? "full" : "over";
}
