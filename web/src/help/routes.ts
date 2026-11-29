/**
 * Route patterns as App.tsx declares them ("/professionals/:id"), and which one a URL belongs to. Pure, so the Feature
 * Guide check (scripts/check-feature-guides.mjs) and `node --test` use the same rules as the browser.
 */

/** Whether a path matches a pattern: same number of segments; ":name" matches any one segment. */
export function matchesRoute(pattern: string, path: string): boolean {
  const p = segments(pattern);
  const s = segments(path);
  return p.length === s.length && p.every((part, i) => part.startsWith(":") || part === s[i]);
}

/**
 * The pattern React Router would pick for a path: among the matching ones, the one with the most fixed segments
 * ("/professionals/categories" wins over "/professionals/:id").
 */
export function bestRoute(patterns: readonly string[], path: string): string | undefined {
  let best: string | undefined;
  let bestScore = -1;
  for (const pattern of patterns) {
    if (!matchesRoute(pattern, path)) continue;
    const score = segments(pattern).filter((part) => !part.startsWith(":")).length;
    if (score > bestScore) {
      best = pattern;
      bestScore = score;
    }
  }
  return best;
}

function segments(path: string): string[] {
  return path.split(/[?#]/)[0]!.split("/").filter(Boolean);
}
