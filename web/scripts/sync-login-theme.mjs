// Keeps the Keycloak login theme (infra/keycloak/themes/legaldesk, ADR-0050) on the app's design tokens and font.
// It copies the juriTIs DS Core tokens from src/theme/tokens.css (the .dark block becomes a prefers-color-scheme
// block, since the sign-in page has no theme switch) and the bundled Open Sans files the app uses.
//   node scripts/sync-login-theme.mjs          writes the files (also run by `make format`)
//   node scripts/sync-login-theme.mjs --check  fails if they are stale (part of `npm run lint`)
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";

const web = new URL("../", import.meta.url);
const resources = new URL("../infra/keycloak/themes/legaldesk/login/resources/", web);
const check = process.argv.includes("--check");

function blockBody(css, selector) {
  const start = css.indexOf(`${selector} {`);
  if (start < 0) throw new Error(`${selector} not found in tokens.css`);
  return css.slice(css.indexOf("{", start) + 1, css.indexOf("\n}", start)).replace(/^\n/, "");
}

const tokens = readFileSync(new URL("src/theme/tokens.css", web), "utf8");
const indent = (body) => body.replace(/^(?=.)/gm, "  ");
const generated = `/* GENERATED from web/src/theme/tokens.css by web/scripts/sync-login-theme.mjs. Do not edit; run the script. */
:root {
${blockBody(tokens, ":root")}
}

@media (prefers-color-scheme: dark) {
  :root {
${indent(blockBody(tokens, ".dark"))}
  }
}
`;

const fontDir = new URL("node_modules/@fontsource-variable/open-sans/", web);
const outputs = [
  ["css/tokens.css", Buffer.from(generated)],
  ...["open-sans-latin-wght-normal.woff2", "open-sans-latin-ext-wght-normal.woff2"].map((f) => [
    `fonts/${f}`,
    readFileSync(new URL(`files/${f}`, fontDir)),
  ]),
  ["fonts/OFL.txt", readFileSync(new URL("LICENSE", fontDir))],
];

const stale = [];
for (const [path, content] of outputs) {
  const target = new URL(path, resources);
  const current = existsSync(target) ? readFileSync(target) : null;
  if (current?.equals(content)) continue;
  if (check) stale.push(path);
  else {
    mkdirSync(dirname(fileURLToPath(target)), { recursive: true });
    writeFileSync(target, content);
    console.log(`wrote ${path}`);
  }
}
if (stale.length) {
  console.error(`Login theme is out of date (${stale.join(", ")}). Run: node web/scripts/sync-login-theme.mjs`);
  process.exit(1);
}
