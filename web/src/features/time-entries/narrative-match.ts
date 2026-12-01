const fold = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLocaleLowerCase();

/**
 * The suggestions that complete what was typed: those starting with it, ignoring case and accents, newest first; with nothing
 * typed, all of them. A suggestion equal to the text is no suggestion. Pure, so `node --test` runs it.
 */
export function matching(items: string[], typed: string): string[] {
  const start = fold(typed.trimStart());
  return items.filter((s) => fold(s).startsWith(start) && s !== typed);
}
