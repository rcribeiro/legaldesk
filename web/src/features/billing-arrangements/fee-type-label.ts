/**
 * A fee type as the arrangement's picker lists it: its name and, when the name doesn't already say it, its billing method
 * ("Mensalidade (Fixo – parcelado)", but "Hora", not "Hora (Hora)"). Case and accents are ignored. Pure, so `node --test` runs it.
 */
export function feeTypeOptionLabel(name: string, method: string): string {
  const key = (s: string) => s.normalize("NFD").replace(/\p{M}/gu, "").toLocaleLowerCase().trim();
  return key(name) === key(method) ? name : `${name} (${method})`;
}
