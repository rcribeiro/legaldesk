import assert from "node:assert/strict";
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { test } from "node:test";

/**
 * Every problem code the API returns has words in the User's language: in `problemMessages`, or handled by name on the page
 * that sends it. Codes the screens never show are listed with the reason.
 */
const NOT_SHOWN: Record<string, string> = {
  // A list link the API refuses: ListError says so in words (listMessages.badList).
  "bad-filter-value": "list link",
  "bad-value": "list link",
  "invalid-range": "list link",
  "invalid-cursor": "list link",
  "too-many-conditions": "list link",
  "too-many-sort-keys": "list link",
  "unknown-filter-field": "list link",
  "unknown-filter-operator": "list link",
  "unknown-sort-field": "list link",
  "invalid-filter": "list link",
  // A request no screen can make (a programming error), answered in English for the developer.
  "unknown-list": "programming error",
  "unknown-run": "programming error",
  "unknown-entity": "programming error",
};

function files(dir: string, ext: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (["bin", "obj", "node_modules", "Migrations"].includes(name)) return [];
    return statSync(path).isDirectory() ? files(path, ext) : path.endsWith(ext) ? [path] : [];
  });
}

test("every API problem code has words in pt-BR, en and es", () => {
  const server = files(join(import.meta.dirname, "../../../src"), ".cs").map((f) => readFileSync(f, "utf8"));
  const codes = new Set<string>();
  const pattern =
    /(?:Invalid\(|new\(|new FieldProblem\(|new ListProblem\(|new LayoutProblem\()\s*(?:\$?"[^"]*"|[\w.[\]]+)\s*,\s*"([a-z][a-z0-9-]+)"/g;
  for (const source of server) for (const match of source.matchAll(pattern)) codes.add(match[1]!);
  // problem-messages.ts imports through the "@/" alias, which node can't load: its three locale blocks are read as text.
  const text = readFileSync(join(import.meta.dirname, "problem-messages.ts"), "utf8");
  const blocks = [text.indexOf('"pt-BR": {'), text.indexOf("  en: {"), text.indexOf("  es: {"), text.length].flatMap(
    (start, i, all) => (i < 3 ? [text.slice(start, all[i + 1])] : []),
  );
  const web = files(join(import.meta.dirname, ".."), ".ts")
    .concat(files(join(import.meta.dirname, ".."), ".tsx"))
    .filter((f) => !f.endsWith(".test.ts"))
    .map((f) => readFileSync(f, "utf8"))
    .join("\n");
  const missing = [...codes].filter(
    (code) =>
      !/^adr-\d+$/.test(code) &&
      !(code in NOT_SHOWN) &&
      !blocks.every((block) => block.includes(`"${code}":`) || new RegExp(`^\\s+${code}:`, "m").test(block)) &&
      !web.includes(`"${code}"`) &&
      !web.includes(`.${code}"`),
  );
  assert.ok(codes.size > 100, `found ${codes.size} codes`);
  assert.deepEqual(missing, []);
});
