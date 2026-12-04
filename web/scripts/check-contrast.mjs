// WCAG 2.2 AA contrast check for the theme tokens in src/theme/tokens.css (light :root and .dark).
// Text pairs need 4.5:1, UI component boundaries (inputs, focus ring) need 3:1.
// Also: every surface colour a component names (bg-popover, bg-card, …) is a theme token, and every floating surface is opaque:
// Tailwind silently drops a class whose colour isn't defined, and a menu or listbox then shows the rows through it.
// Runs in `npm run lint`.
import { readdirSync, readFileSync } from "node:fs";

const css = readFileSync(new URL("../src/theme/tokens.css", import.meta.url), "utf8");

function block(selector) {
  const start = css.indexOf(`${selector} {`);
  const body = css.slice(start, css.indexOf("\n}", start));
  return Object.fromEntries([...body.matchAll(/(--[\w-]+):\s*([^;]+);/g)].map((m) => [m[1], m[2].trim()]));
}

const light = block(":root");
const themes = { light, dark: { ...light, ...block(".dark") } };

function resolve(vars, name) {
  let value = vars[name];
  for (let i = 0; value?.startsWith("var("); i++) value = vars[value.slice(4, -1)];
  if (!/^#[0-9a-f]{6}$/i.test(value ?? "")) throw new Error(`${name} does not resolve to an opaque #rrggbb colour`);
  return value;
}

function luminance(hex) {
  const [r, g, b] = [1, 3, 5].map((i) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255;
    return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function ratio(a, b) {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

const TEXT = 4.5;
const UI = 3;
const PAIRS = [
  ["--foreground", "--background", TEXT],
  ["--card-foreground", "--card", TEXT],
  // Floating surfaces (menus, listboxes, the calendar, cell notes): their text, hints, errors, the highlighted option and the focus ring.
  ["--popover-foreground", "--popover", TEXT],
  ["--muted-foreground", "--popover", TEXT],
  ["--ds-foreground-danger", "--popover", TEXT],
  ["--success", "--popover", TEXT],
  ["--ring", "--popover", UI],
  ["--primary-foreground", "--primary", TEXT],
  ["--primary-foreground", "--primary-hover", TEXT],
  ["--primary-foreground", "--primary-active", TEXT],
  ["--secondary-foreground", "--secondary", TEXT],
  ["--muted-foreground", "--background", TEXT],
  ["--muted-foreground", "--card", TEXT],
  ["--muted-foreground", "--muted", TEXT],
  ["--accent-foreground", "--accent", TEXT],
  ["--success", "--card", TEXT],
  ["--warning", "--card", TEXT],
  ["--warning", "--warning-surface", TEXT],
  ["--foreground", "--warning-surface", TEXT],
  // Danger text (Tailwind text-destructive): errors and refusals on every surface they sit on.
  ["--ds-foreground-danger", "--card", TEXT],
  ["--ds-foreground-danger", "--background", TEXT],
  ["--ds-foreground-danger", "--muted", TEXT],
  ["--ds-foreground-danger", "--surface", TEXT],
  ["--ds-foreground-brand", "--card", TEXT],
  ["--ds-foreground-light", "--destructive", TEXT],
  ["--header-foreground", "--header", TEXT],
  ["--header-foreground", "--header-hover", TEXT],
  ["--sidebar-foreground", "--sidebar", TEXT],
  ["--sidebar-foreground", "--sidebar-hover", TEXT],
  ["--sidebar-active-foreground", "--sidebar-active", TEXT],
  ["--foreground", "--surface", TEXT],
  ["--muted-foreground", "--surface", TEXT],
  ["--foreground", "--grid-header", TEXT],
  ["--ds-foreground-emphasis", "--background", TEXT],
  ["--ds-foreground-brand", "--background", TEXT],
  ["--ds-foreground-brand", "--secondary", TEXT],
  ["--secondary-foreground", "--secondary-hover", TEXT],
  ["--ds-foreground-brand", "--secondary-hover", TEXT],
  ["--sidebar-active-foreground", "--sidebar-hover", TEXT],
  ["--sidebar-input", "--sidebar", UI],
  ["--sidebar-input", "--background", UI],
  // Focus rings: --ring on every surface it can sit on; the header uses its own foreground as the ring.
  ...[
    "--background",
    "--card",
    "--muted",
    "--surface",
    "--accent",
    "--secondary",
    "--sidebar",
    "--sidebar-hover",
    "--sidebar-active",
    "--grid-header",
    "--warning-surface",
  ].map((bg) => ["--ring", bg, UI]),
  ["--header-foreground", "--header", UI],
  ["--header-foreground", "--header-hover", UI],
  ["--input", "--background", UI],
  ["--ds-border-brand-base", "--background", UI],
  ["--ring", "--background", UI],
  ["--primary", "--background", UI],
  // Sign-in pages (Keycloak theme, ADR-0050): links and alerts on the card, inputs and the outlined button on the card.
  ["--ds-foreground-emphasis", "--card", TEXT],
  ["--ds-foreground-emphasis", "--muted", TEXT],
  ["--foreground", "--muted", TEXT],
  ["--success", "--muted", UI],
  ["--input", "--card", UI],
  ["--ds-border-brand-base", "--card", UI],
  // Sign-in page frame: the brand focus ring around fields on the form panel (brand-panel text is --header-foreground
  // on --header and --header-hover, the two ends of its gradient, checked above).
  ["--primary", "--card", UI],
];

// Add an entry here only with a reason and an issue link; the goal is to keep this empty.
const KNOWN_EXCEPTIONS = {};

let failures = 0;
let known = 0;
for (const [theme, vars] of Object.entries(themes)) {
  for (const [fg, bg, min] of PAIRS) {
    const r = ratio(resolve(vars, fg), resolve(vars, bg));
    const key = `${theme} ${fg}/${bg}`;
    if (r >= min) continue;
    if (KNOWN_EXCEPTIONS[key]) {
      known++;
      console.warn(`warn  ${key} ${r.toFixed(2)}:1 < ${min}:1 (known: ${KNOWN_EXCEPTIONS[key]})`);
    } else {
      console.error(`FAIL  ${key} ${r.toFixed(2)}:1 < ${min}:1`);
      failures++;
    }
  }
}
// Surfaces: a `bg-<name>` class needs a `--color-<name>` in index.css (or Tailwind's own transparent/current/inherit). An undefined
// one (shadcn's bg-popover before the token existed) renders nothing, and the menu over the grid became see-through.
const indexCss = readFileSync(new URL("../src/index.css", import.meta.url), "utf8");
const colours = new Set([...indexCss.matchAll(/--color-([\w-]+):/g)].map((m) => m[1]));
const BUILT_IN = new Set(["transparent", "current", "inherit", "none"]);
// Background utilities that aren't colours (position, size, repeat, clip, attachment, origin, blend, gradients).
const NOT_COLOUR =
  /^(clip|origin|blend|repeat|no-repeat|fixed|local|scroll|cover|contain|auto|center|top|bottom|left|right|linear|radial|conic|gradient)(-|$)/;
// Floating surfaces must be fully opaque: no `bg-<token>/<alpha>` on a component that floats over content.
const FLOATING = /\b(?:fixed|absolute)\b[^"`]*\bz-(?:\d+|\[\d+\])/;
function* sources(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = new URL(entry.name + (entry.isDirectory() ? "/" : ""), dir);
    if (entry.isDirectory()) yield* sources(path);
    else if (/\.tsx?$/.test(entry.name) && !entry.name.endsWith(".test.ts")) yield path;
  }
}
for (const file of sources(new URL("../src/", import.meta.url))) {
  const text = readFileSync(file, "utf8");
  const name = file.pathname.slice(new URL("../", import.meta.url).pathname.length);
  for (const m of text.matchAll(/(?<![\w-])(?:[\w-]+:)*bg-([a-z][a-z0-9-]*)(?:\/\d+)?(?![\w-])/g)) {
    const token = m[1];
    if (BUILT_IN.has(token) || NOT_COLOUR.test(token) || colours.has(token)) continue;
    console.error(
      `FAIL  ${name}: bg-${token} is not a theme colour (add --color-${token} to src/index.css, or use one that is)`,
    );
    failures++;
  }
  for (const m of text.matchAll(/(?:className=|cn\()\s*["`]([^"`]*)["`]/g)) {
    const classes = m[1];
    if (!FLOATING.test(classes)) continue;
    const seeThrough =
      /(?<![\w-])bg-[a-z][a-z0-9-]*\/\d+(?![\w-])|(?<![\w-])bg-transparent(?![\w-])|(?<![\w-])opacity-\d+/.exec(
        classes,
      );
    if (!seeThrough || /bg-\[color-mix/.test(classes)) continue;
    console.error(
      `FAIL  ${name}: a floating surface ("${classes.slice(0, 60)}…") is see-through (${seeThrough[0]}): use bg-popover`,
    );
    failures++;
  }
}

if (failures) process.exit(1);
console.log(
  `Theme contrast: ${PAIRS.length} pairs per theme pass WCAG AA${known ? `, except ${known} known exceptions above` : ""}; every surface colour is a theme token and floating surfaces are opaque.`,
);
