// Chart palette check (ADR-0040 §6): the categorical tokens --chart-1..8 in src/theme/tokens.css, light (:root) and dark
// (.dark), in their fixed order, measured instead of eyeballed:
//   - lightness band: OKLCH L within the theme's band, so no slot vanishes into the surface or reads as text;
//   - chroma floor: OKLCH C >= 0.10, below it a hue reads as grey;
//   - colour-vision deficiency: adjacent slots stay apart under simulated protanopia and deuteranopia
//     (Machado, Oliveira & Fernandes 2009, severity 1.0): OKLab ΔE×100 >= 8;
//   - normal vision: adjacent slots ΔE×100 >= 15;
//   - contrast with the card surface: >= 3:1 (WCAG 1.4.11) is reported; below it the chart must carry visible labels or
//     its table view, which every Widget has ("Ver como tabela"), so it warns instead of failing.
// The sequential ramp (--chart-seq-1..5) must step lighter to darker in L. Runs in `npm run lint`.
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

const BAND = { light: [0.43, 0.78], dark: [0.48, 0.7] };
const CHROMA_FLOOR = 0.1;
const CVD_MIN = 8;
const NORMAL_MIN = 15;
const CONTRAST_MIN = 3;

const linear = (hex) =>
  [1, 3, 5].map((i) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255;
    return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });

function oklab([r, g, b]) {
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
  const m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
  const s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  return [
    0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
    1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
    0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s,
  ];
}

const MACHADO = {
  protan: [
    [0.152286, 1.052583, -0.204868],
    [0.114503, 0.786281, 0.099216],
    [-0.003882, -0.048116, 1.051998],
  ],
  deutan: [
    [0.367322, 0.860646, -0.227968],
    [0.280085, 0.672501, 0.047413],
    [-0.01182, 0.04294, 0.968881],
  ],
};

const clamp = (x) => Math.min(1, Math.max(0, x));
const simulate = (rgb, m) => m.map((row) => clamp(row[0] * rgb[0] + row[1] * rgb[1] + row[2] * rgb[2]));
const distance = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]) * 100;
const luminance = (hex) => {
  const [r, g, b] = linear(hex);
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const ratio = (a, b) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};

let failures = 0;
const fail = (message) => {
  console.error(`FAIL  ${message}`);
  failures++;
};

for (const [theme, vars] of Object.entries(themes)) {
  const slots = Array.from({ length: 8 }, (_, i) => resolve(vars, `--chart-${i + 1}`));
  const surface = resolve(vars, "--card");
  const [low, high] = BAND[theme];
  slots.forEach((hex, i) => {
    const [L, a, b] = oklab(linear(hex));
    const C = Math.hypot(a, b);
    if (L < low || L > high) fail(`${theme} --chart-${i + 1} ${hex}: OKLCH L ${L.toFixed(3)} outside ${low}-${high}`);
    if (C < CHROMA_FLOOR) fail(`${theme} --chart-${i + 1} ${hex}: OKLCH C ${C.toFixed(3)} < ${CHROMA_FLOOR}`);
    const r = ratio(hex, surface);
    if (r < CONTRAST_MIN)
      console.warn(
        `warn  ${theme} --chart-${i + 1} ${hex}: ${r.toFixed(2)}:1 on the card (labels or table view required)`,
      );
  });
  for (let i = 0; i + 1 < slots.length; i++) {
    const [x, y] = [linear(slots[i]), linear(slots[i + 1])];
    const normal = distance(oklab(x), oklab(y));
    if (normal < NORMAL_MIN)
      fail(`${theme} --chart-${i + 1}/--chart-${i + 2}: normal-vision ΔE ${normal.toFixed(1)} < ${NORMAL_MIN}`);
    for (const [kind, m] of Object.entries(MACHADO)) {
      const d = distance(oklab(simulate(x, m)), oklab(simulate(y, m)));
      if (d < CVD_MIN) fail(`${theme} --chart-${i + 1}/--chart-${i + 2}: ${kind} ΔE ${d.toFixed(1)} < ${CVD_MIN}`);
    }
  }

  const ramp = Array.from({ length: 5 }, (_, i) => oklab(linear(resolve(vars, `--chart-seq-${i + 1}`)))[0]);
  // Light theme: step 1 is the lightest; dark theme: step 1 is the darkest (nearest the surface) - both "fade into the surface".
  for (let i = 0; i + 1 < ramp.length; i++) {
    const stepsAway = theme === "light" ? ramp[i] > ramp[i + 1] : ramp[i] < ramp[i + 1];
    if (!stepsAway) fail(`${theme} --chart-seq-${i + 1}/--chart-seq-${i + 2} don't step away from the surface`);
  }
}

if (failures) process.exit(1);
console.log(
  "Chart palette: --chart-1..8 pass the lightness, chroma, colour-vision and normal-vision checks in both themes.",
);
