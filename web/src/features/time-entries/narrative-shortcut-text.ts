/** Folding for matching an abbreviation: case and accents don't matter (the server's key does the same). */
export const foldWord = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLocaleLowerCase();

/** The word right before the caret (letters, digits, dots and dashes), with where it starts; null when there is none. */
export function wordBefore(text: string, caret: number): { word: string; start: number } | null {
  const before = text.slice(0, caret);
  const match = /[\p{L}\p{N}.\-_]+$/u.exec(before);
  return match ? { word: match[0], start: caret - match[0].length } : null;
}

/** The text with the word before the caret replaced, and where the caret goes (the end of the replacement). */
export function replaceWordBefore(
  text: string,
  caret: number,
  replacement: string,
): { text: string; caret: number } | null {
  const found = wordBefore(text, caret);
  if (!found) return null;
  const next = text.slice(0, found.start) + replacement + text.slice(caret);
  return { text: next, caret: found.start + replacement.length };
}
