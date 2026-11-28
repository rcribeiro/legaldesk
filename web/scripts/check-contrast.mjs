// WCAG 2.2 AA contrast check for the theme tokens in src/theme/tokens.css (light :root and .dark).
// Text pairs need 4.5:1, UI component boundaries (inputs, focus ring) need 3:1.
// Runs in `npm run lint`. KNOWN_EXCEPTIONS lists juriTIs DS Core values that fail and are reported to the designer.
import { readFileSync } from "node:fs";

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
  ["--ds-foreground-danger", "--card", TEXT],
  ["--ds-foreground-brand", "--card", TEXT],
  ["--ds-foreground-light", "--destructive", TEXT],
  ["--input", "--background", UI],
  ["--ring", "--background", UI],
  ["--primary", "--background", UI],
];

const KNOWN_EXCEPTIONS = {
  "light --muted-foreground/--background":
    "DS foreground/secondary #73808C on white is 4.04:1; reported to the designer",
  "light --muted-foreground/--card": "same as above",
  "light --muted-foreground/--muted":
    "DS foreground/secondary on background/secondary is 3.87:1; reported to the designer",
  "light --input/--background": "DS border/primary #ABB3BA on white is 2.12:1; reported to the designer",
};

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
if (failures) process.exit(1);
console.log(`Theme contrast: ${PAIRS.length} pairs per theme pass WCAG AA, except ${known} known DS exceptions above.`);
