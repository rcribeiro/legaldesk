/**
 * Browser engine for Conditions and Formulas written in CEL (ADR-0023). Twin of the server's IExpressionEngine;
 * tests/conformance/expressions.json keeps both identical. The server always re-checks: this is for instant feedback,
 * such as showing or hiding a field while the User types.
 */
import {
  CelScalar,
  celEnv,
  celFunc,
  celMethod,
  isCelError,
  isCelList,
  isCelMap,
  listType,
  parse,
  plan,
  type CelValue,
} from "@bufbuild/cel";
import { strings } from "@bufbuild/cel/ext";

import * as host from "./host-functions.ts";

/** A Condition or Formula that cannot be compiled or evaluated. */
export class ExpressionError extends Error {
  override name = "ExpressionError";
}

const { DOUBLE, INT, STRING } = CelScalar;
const num = (n: bigint | number) => Number(n);

const env = celEnv({
  funcs: [
    ...strings,
    celFunc("roundHalfUp", [DOUBLE, INT], DOUBLE, (x, p) => host.roundHalfUp(x, num(p))),
    celFunc("roundAbnt", [DOUBLE, INT], DOUBLE, (x, p) => host.roundAbnt(x, num(p))),
    celFunc("addBusinessDays", [STRING, INT, listType(STRING)], STRING, (d, n, h) =>
      host.addBusinessDays(d, num(n), [...h] as string[]),
    ),
    celFunc("monthsBetween", [STRING, STRING], INT, (a, b) => BigInt(host.monthsBetween(a, b))),
    celFunc("daysBetween", [STRING, STRING], INT, (a, b) => BigInt(host.daysBetween(a, b))),
    celFunc("substring", [STRING, INT, INT], STRING, (s, a, b) => host.substring(s, num(a), num(b))),
    celFunc("lowerAscii", [STRING], STRING, (s) => host.lowerAscii(s)),
    celFunc("upperAscii", [STRING], STRING, (s) => host.upperAscii(s)),
    celMethod("substring", STRING, [INT, INT], STRING, function (a, b) {
      return host.substring(this, num(a), num(b));
    }),
  ],
});

type Program = ReturnType<typeof plan>;
const programs = new Map<string, Program>();
const MAX_CACHED = 2_000;

function compile(expression: string): Program {
  let program = programs.get(expression);
  if (program) return program;
  try {
    program = plan(env, parse(expression));
  } catch (e) {
    throw new ExpressionError(`${expression}: ${(e as Error).message}`);
  }
  if (programs.size >= MAX_CACHED) programs.clear();
  programs.set(expression, program);
  return program;
}

/** Plain values → CEL inputs: records become maps, numbers stay doubles (as on the server). */
function toCel(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(toCel);
  if (value instanceof Date) throw new ExpressionError("Pass dates as ISO strings (yyyy-MM-dd), not Date objects.");
  if (value !== null && typeof value === "object") return new Map(Object.entries(value).map(([k, v]) => [k, toCel(v)]));
  return value;
}

/** CEL results → plain values: ints become numbers, lists arrays, maps objects. */
function fromCel(value: CelValue): unknown {
  if (typeof value === "bigint") return Number(value);
  if (isCelList(value)) return [...value].map((v) => fromCel(v as CelValue));
  if (isCelMap(value)) return Object.fromEntries([...value].map(([k, v]) => [String(k), fromCel(v as CelValue)]));
  return value;
}

/** Evaluates a Condition or Formula. Throws ExpressionError on any failure (unknown field, wrong type, …). */
export function evaluate(expression: string, variables: Record<string, unknown>): unknown {
  const bindings = Object.fromEntries(Object.entries(variables).map(([k, v]) => [k, toCel(v)]));
  let result;
  try {
    result = compile(expression)(bindings as never);
  } catch (e) {
    throw new ExpressionError(`${expression}: ${(e as Error).message}`);
  }
  if (isCelError(result)) throw new ExpressionError(`${expression}: ${result.message}`);
  return fromCel(result);
}

/** Evaluates a Condition, which must return true or false. */
export function evaluateCondition(expression: string, variables: Record<string, unknown>): boolean {
  const result = evaluate(expression, variables);
  if (typeof result !== "boolean") throw new ExpressionError(`A Condition must return true or false: ${expression}`);
  return result;
}
