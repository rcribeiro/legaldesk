// Expression-language spike, browser/Node side: runs cases.json with CEL (@bufbuild/cel) and JsonLogic
// (json-logic-engine; its documented "precise" decimal mode is not shipped in the npm package, only its types). Writes results-ts.json for comparison
// with the .NET side. Run: npm install && npm start
import { readFileSync, writeFileSync } from "node:fs";

import { CelScalar, celFunc, celEnv, isCelError, isCelList, isCelMap, listType, parse, plan } from "@bufbuild/cel";
import { strings } from "@bufbuild/cel/ext";
import { LogicEngine } from "json-logic-engine";

type Case = { id: string; context: Record<string, unknown>; cel: string; jsonlogic: unknown; expected: unknown };
const { cases } = JSON.parse(readFileSync(new URL("../cases.json", import.meta.url), "utf8")) as { cases: Case[] };

// ── Host functions, same semantics as the .NET side ────────────────────────────────────────────────────────────
// Decimal-safe rounding on the shortest decimal representation of the double (so 1.005 is treated as 1.005).
function roundDecimal(value: number, places: number, mode: "halfUp" | "halfEven"): number {
  const [int, frac = ""] = Math.abs(value).toString().split(".");
  if (frac.length <= places) return value;
  const kept = BigInt(int + frac.slice(0, places));
  const rest = frac.slice(places);
  const firstDropped = Number(rest[0]);
  const exactlyHalf = firstDropped === 5 && /^0*$/.test(rest.slice(1));
  let up = firstDropped > 5 || (firstDropped === 5 && !exactlyHalf);
  if (exactlyHalf) up = mode === "halfUp" ? true : kept % 2n === 1n;
  const scaled = up ? kept + 1n : kept;
  const s = scaled.toString().padStart(places + 1, "0");
  const result = Number(`${s.slice(0, -places) || "0"}.${s.slice(-places)}`);
  return value < 0 ? -result : result;
}
function addBusinessDays(iso: string, n: number, holidays: string[]): string {
  const d = new Date(`${iso}T12:00:00Z`);
  let left = n;
  while (left > 0) {
    d.setUTCDate(d.getUTCDate() + 1);
    const day = d.getUTCDay();
    const key = d.toISOString().slice(0, 10);
    if (day !== 0 && day !== 6 && !holidays.includes(key)) left--;
  }
  return d.toISOString().slice(0, 10);
}
function monthsBetween(a: string, b: string): number {
  const [ya, ma, da] = a.split("-").map(Number);
  const [yb, mb, db] = b.split("-").map(Number);
  return (yb - ya) * 12 + (mb - ma) - (db < da ? 1 : 0);
}

// ── CEL ────────────────────────────────────────────────────────────────────────────────────────────────────────
const toCel = (v: unknown): unknown =>
  Array.isArray(v) ? v.map(toCel) : v && typeof v === "object" ? new Map(Object.entries(v).map(([k, x]) => [k, toCel(x)])) : v;
// Top-level bindings are a plain record of variables; nested objects become CEL maps.
const bindings = (ctx: Record<string, unknown>) => Object.fromEntries(Object.entries(ctx).map(([k, v]) => [k, toCel(v)])) as never;
const fromCel = (v: unknown): unknown =>
  typeof v === "bigint" ? Number(v) : isCelList(v) ? [...v].map(fromCel) : isCelMap(v) ? "<map>" : v;

const celFuncs = [
  ...strings,
  celFunc("roundHalfUp", [CelScalar.DOUBLE, CelScalar.INT], CelScalar.DOUBLE, (x, p) => roundDecimal(x, Number(p), "halfUp")),
  celFunc("roundAbnt", [CelScalar.DOUBLE, CelScalar.INT], CelScalar.DOUBLE, (x, p) => roundDecimal(x, Number(p), "halfEven")),
  celFunc("addBusinessDays", [CelScalar.STRING, CelScalar.INT, listType(CelScalar.STRING)], CelScalar.STRING, (d, n, h) =>
    addBusinessDays(d, Number(n), [...h] as string[]),
  ),
  celFunc("monthsBetween", [CelScalar.STRING, CelScalar.STRING], CelScalar.INT, (a, b) => BigInt(monthsBetween(a, b))),
];
const env = celEnv({ funcs: celFuncs });

function runCel(c: Case) {
  const parsed = parse(c.cel);
  const evaluate = plan(env, parsed);
  const result = evaluate(bindings(c.context));
  if (isCelError(result)) return { error: String(result.message ?? result) };
  return { value: fromCel(result) };
}

// Note: @bufbuild/cel 0.6.2 has a type checker (dist/esm/check.js) but does not export it publicly yet.

// ── JsonLogic ──────────────────────────────────────────────────────────────────────────────────────────────────
function makeEngine() {
  const engine = new LogicEngine();
  engine.addMethod("roundHalfUp", ([x, p]: [number, number]) => roundDecimal(x, p, "halfUp"));
  engine.addMethod("roundAbnt", ([x, p]: [number, number]) => roundDecimal(x, p, "halfEven"));
  engine.addMethod("addBusinessDays", ([d, n, h]: [string, number, string[]]) => addBusinessDays(d, n, h));
  engine.addMethod("monthsBetween", ([a, b]: [string, string]) => monthsBetween(a, b));
  engine.addMethod("matches", ([s, re]: [string, string]) => new RegExp(re).test(s));
  engine.addMethod("lower", ([s]: [string]) => s.toLowerCase());
  return engine;
}
const engines = { ieee754: makeEngine() };

function runJsonLogic(c: Case, mode: keyof typeof engines) {
  try {
    return { value: engines[mode].run(c.jsonlogic as never, c.context) };
  } catch (e) {
    return { error: (e as Error).message };
  }
}

// ── Compare ────────────────────────────────────────────────────────────────────────────────────────────────────
function verdict(expected: unknown, got: { value?: unknown; error?: string }) {
  const wantsError = typeof expected === "object" && expected !== null && "error" in expected;
  if (wantsError) return got.error !== undefined ? "pass" : "FAIL";
  if (got.error !== undefined) return "FAIL";
  return String(got.value) === String(expected) ? "pass" : "FAIL";
}

const rows = cases.map((c) => {
  const cel = runCel(c);
  const jl = runJsonLogic(c, "ieee754");
  return {
    id: c.id,
    expected: c.expected,
    cel: { ...cel, verdict: verdict(c.expected, cel) },
    jsonlogic: { ...jl, verdict: verdict(c.expected, jl) },
  };
});

// ── Speed: evaluate a typical Layout condition many times (pre-compiled) ─────────────────────────────────────────
const bench = cases.find((c) => c.id === "layout-show-field")!;
const N = 200_000;
const celProgram = plan(env, parse(bench.cel));
const celInput = bindings(bench.context);
let t = performance.now();
for (let i = 0; i < N; i++) celProgram(celInput);
const celNs = ((performance.now() - t) * 1e6) / N;
const jlBuilt = engines.ieee754.build(bench.jsonlogic as never);
t = performance.now();
for (let i = 0; i < N; i++) jlBuilt(bench.context);
const jlNs = ((performance.now() - t) * 1e6) / N;

const show = (r: { value?: unknown; error?: string; verdict: string }) =>
  `${r.verdict === "pass" ? "ok  " : "FAIL"} ${r.error !== undefined ? `error: ${r.error.slice(0, 50)}` : JSON.stringify(r.value)}`;
console.log("case".padEnd(28), "CEL".padEnd(48), "JsonLogic");
for (const r of rows) console.log(r.id.padEnd(28), show(r.cel).padEnd(48), show(r.jsonlogic));
const count = (k: "cel" | "jsonlogic") => rows.filter((r) => r[k].verdict === "pass").length;
console.log(`\npass: CEL ${count("cel")}/${rows.length}, JsonLogic ${count("jsonlogic")}/${rows.length}`);
console.log(`speed (layout condition, compiled): CEL ${celNs.toFixed(0)} ns/eval, JsonLogic ${jlNs.toFixed(0)} ns/eval`);
writeFileSync(new URL("../results-ts.json", import.meta.url), JSON.stringify({ rows, speed: { celNs, jlNs } }, null, 2));
