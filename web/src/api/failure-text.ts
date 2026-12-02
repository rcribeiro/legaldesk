import type { ApiProblem } from "./http.ts";

/**
 * The banner text for a failed request (I-02): a stale version says so; problems on fields the page shows next to the field
 * only say "some fields need attention"; any other problem with a known code shows its own message (in the User's language,
 * through `describe`), so a refusal the page has no field for is never reduced to the generic text. Pure, so `node --test`
 * runs it.
 */
export function failureText(
  failure: { status: number; message: string; problems: ApiProblem[] },
  describe: (problem: ApiProblem) => string,
  words: { conflict: string; attention: string },
  shown: (path: string) => boolean = () => false,
): string {
  if (failure.status === 409) return words.conflict;
  if (failure.problems.length === 0) return failure.message;
  const elsewhere = [...new Set(failure.problems.filter((p) => !shown(p.path)).map(describe))];
  if (elsewhere.length === 0) return words.attention;
  return failure.problems.length > elsewhere.length && failure.problems.some((p) => shown(p.path))
    ? `${words.attention} ${elsewhere.join(" ")}`
    : elsewhere.join(" ");
}

/** A `shown` predicate for the field paths a page shows errors next to (exact paths, or prefixes ending in `[` or `.`). */
export const onFields =
  (...paths: string[]) =>
  (path: string) =>
    paths.some((p) => (p.endsWith("[") || p.endsWith(".") ? path.startsWith(p) : path === p));
