import { useSearchParams } from "react-router";

import { useI18n } from "@/i18n/i18n";

import {
  apiListParams,
  formatSort,
  parseCondition,
  parseSort,
  takesNoValue,
  withChanges,
  type Condition,
  type FilterField,
  type Operator,
  type SortKey,
} from "./list-query";
import { listMessages } from "./messages";

/**
 * A list page's state in the URL: the sort, the advanced-filter conditions and every other parameter (docs/ux/list-parity.md).
 * `go` changes parameters (an empty string removes one) and, when given, replaces the conditions.
 */
export function useListUrl() {
  const [params, setParams] = useSearchParams();
  const sort = parseSort(params.get("sort") ?? "");
  const conditions = params.getAll("f").flatMap((raw) => parseCondition(raw) ?? []);
  return {
    params,
    sort,
    conditions,
    go: (changes: Record<string, string>, next?: Condition[]) => setParams(withChanges(params, changes, next)),
    /** Sorts by the keys (none: the list's default) and goes back to the first page. */
    setSort: (keys: SortKey[]) => setParams(withChanges(params, { sort: formatSort(keys), page: "" })),
    /** "&sort=…&f=…" for the API call. */
    api: apiListParams(params),
  };
}

/** How a condition reads in a chip, e.g. "Abertura é a partir de 01/01/2024". */
export function useConditionText(fields: FilterField[]) {
  const { m, date } = useI18n(listMessages);
  const opLabel = (field: FilterField, op: Operator): string => {
    if (field.type === "date") {
      const dated: Partial<Record<Operator, string>> = {
        eq: m.opDateEq,
        ne: m.opDateNe,
        gt: m.opDateGt,
        gte: m.opDateGte,
        lt: m.opDateLt,
        lte: m.opDateLte,
      };
      if (dated[op]) return dated[op];
    }
    const labels: Record<Operator, string> = {
      contains: m.opContains,
      notContains: m.opNotContains,
      startsWith: m.opStartsWith,
      eq: m.opEq,
      ne: m.opNe,
      gt: m.opGt,
      gte: m.opGte,
      lt: m.opLt,
      lte: m.opLte,
      between: m.opBetween,
      in: m.opIn,
      notIn: m.opNotIn,
      empty: m.opEmpty,
      notEmpty: m.opNotEmpty,
    };
    return labels[op] ?? op;
  };
  const one = (field: FilterField, value: string) => {
    if (field.type === "date" && /^\d{4}-\d{2}-\d{2}$/.test(value)) return date(value);
    if (field.type === "boolean") return value === "true" ? m.yes : m.no;
    if (field.options) return field.options.find((o) => o.value === value)?.label ?? "…";
    return field.type === "text" || field.type === "longText" || field.type === "code" ? `“${value}”` : value;
  };
  const text = (c: Condition) => {
    const field = fields.find((f) => f.key === c.field);
    if (!field) return `${c.field} ${c.op} ${c.value}`;
    const values = c.value.split(",");
    const value = takesNoValue(c.op)
      ? ""
      : c.op === "between"
        ? `${one(field, values[0] ?? "")} ${m.and} ${one(field, values[1] ?? "")}`
        : c.op === "in" || c.op === "notIn"
          ? values.map((v) => one(field, v)).join(` ${m.or} `)
          : one(field, c.value);
    return `${field.label} ${opLabel(field, c.op)}${value ? ` ${value}` : ""}`;
  };
  return { text, opLabel };
}
