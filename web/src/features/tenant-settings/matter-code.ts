/**
 * The Matter Code a format writes (ADR-0049), the same rule as MatterCodeFormat on the server, for the settings screen's
 * live example: {client}, {number} or {number:N} (zero-padded to N), separators / - . _ and letters. Null when the pattern
 * isn't valid.
 */
export function formatMatterCode(pattern: string, client: string, number: string): string | null {
  if (!pattern || pattern.length > 40) return null;
  let out = "";
  let numbers = 0;
  for (let i = 0; i < pattern.length; i++) {
    const c = pattern[i]!;
    if (c === "{") {
      const end = pattern.indexOf("}", i);
      if (end < 0) return null;
      const name = pattern.slice(i + 1, end);
      const pad = /^number:([1-9])$/.exec(name);
      if (name === "client") out += client;
      else if (name === "number" || pad) {
        numbers++;
        const width = pad ? Number(pad[1]) : 0;
        out += /^\d+$/.test(number) && number.length < width ? number.padStart(width, "0") : number;
      } else return null;
      i = end;
    } else if (/[A-Za-z/._-]/.test(c)) out += c;
    else return null;
  }
  return numbers === 1 ? out : null;
}
