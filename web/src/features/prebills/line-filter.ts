import type { Condition, FilterField, SortKey } from "../../components/list/list-query.ts";
import { formatCondition, formatSort } from "../../components/list/list-query.ts";

/** How the conditions combine: all of them (E) or any one (OU); as `Join` in components/list/sort-filter.tsx. */
type Join = "and" | "or";

/**
 * The advanced filter of the Pre-bill's entries (docs/specs/prebill-review-ux-v2.md §6, step 8b1): the fields the lines hold, the
 * conditions kept in the address (`lf`, `ljoin`, `lsort`), the built-in filters and the User's saved ones. Times are typed in hours
 * (the address keeps them so, as the chips show them) and sent in whole minutes, the API's unit. The Time Entry's own fields (who
 * worked, Activity Type, Narrative, reviewed, approval) come in step 8b2.
 */

/** The fields typed in hours in the address and sent in minutes. */
const HOURS: Record<string, string> = { billableHours: "billableMinutes", workedHours: "workedMinutes" };

/** The edited fields "Editado no campo" offers, each a `changed…` condition of the API. */
export const CHANGED_FIELDS = [
  "changedBillableMinutes",
  "changedProductiveMinutes",
  "changedBillable",
  "changedBilledAs",
  "changedDay",
  "changedActivityType",
  "changedNarrative",
] as const;
export type ChangedField = (typeof CHANGED_FIELDS)[number];

/** One condition as the API reads it: hours to whole minutes; "Editado no campo" to its `changed…:eq:true`. */
export function apiCondition(c: Condition): string[] {
  const minutes = HOURS[c.field];
  if (minutes) {
    const values = c.value.split(",").map((v) => (v.trim() === "" ? "" : String(Math.round(Number(v) * 60))));
    return [formatCondition({ field: minutes, op: c.op, value: values.join(",") })];
  }
  if (c.field === "changedField") {
    const fields = c.value
      .split(",")
      .filter((v): v is ChangedField => (CHANGED_FIELDS as readonly string[]).includes(v));
    return fields.map((f) => `${f}:eq:${c.op === "notIn" ? "false" : "true"}`);
  }
  return [formatCondition(c)];
}

/**
 * The view as API parameters (`f=…&join=or&sort=…`), empty when there is none. "Editado no campo" with several fields asks for any of
 * them when the filter is OU, and for each of them when it is E (as the dialog reads it).
 */
export function linesApi(conditions: readonly Condition[], join: Join, sort: readonly SortKey[] = []): string {
  const out = new URLSearchParams();
  const sent = conditions.flatMap(apiCondition);
  for (const f of sent) out.append("f", f);
  if (join === "or" && sent.length > 1) out.set("join", "or");
  const text = formatSort(sort.map((k) => ({ ...k, field: HOURS[k.field] ?? k.field })));
  if (text) out.set("sort", text);
  return out.toString();
}

/** The columns the entries sort by in a section (§11 "View sort"); the rest keep the invoice order. */
export const LINE_SORTS: ReadonlySet<string> = new Set([
  "day",
  "billableHours",
  "workedHours",
  "value",
  "state",
  "edited",
]);

/** A saved filter: its name and conditions (in the address's grammar), joined by E or OU. */
export type SavedLineFilter = { name: string; conditions: string[]; join: Join };

/** The User Preferences that keep saved filters, one each (a preference holds ≤ 2,000 characters; a User keeps ≤ 200 in all). */
export const SAVED_FILTER_PREFIX = "prebills.line-filter.";
export const MAX_SAVED_FILTERS = 20;
export const MAX_SAVED_LENGTH = 2000;

/** The User's saved filters from their preferences, in slot order; a value that isn't one is skipped. */
export function savedFilters(values: Readonly<Record<string, string>>): { slot: string; filter: SavedLineFilter }[] {
  const out: { slot: string; filter: SavedLineFilter }[] = [];
  for (let n = 1; n <= MAX_SAVED_FILTERS; n++) {
    const slot = `${SAVED_FILTER_PREFIX}${n}`;
    const raw = values[slot];
    if (!raw) continue;
    try {
      const parsed = JSON.parse(raw) as Partial<SavedLineFilter>;
      if (typeof parsed.name !== "string" || !Array.isArray(parsed.conditions)) continue;
      out.push({
        slot,
        filter: {
          name: parsed.name,
          conditions: parsed.conditions.filter((c): c is string => typeof c === "string"),
          join: parsed.join === "or" ? "or" : "and",
        },
      });
    } catch {
      // a value written by hand or by an older version: not a filter
    }
  }
  return out;
}

/** The first free slot for a new saved filter, or null when the User has `MAX_SAVED_FILTERS`. */
export function freeSlot(values: Readonly<Record<string, string>>): string | null {
  for (let n = 1; n <= MAX_SAVED_FILTERS; n++) {
    const slot = `${SAVED_FILTER_PREFIX}${n}`;
    if (!values[slot]) return slot;
  }
  return null;
}

/** The built-in filters (§6), in the address's grammar. "Não revisados" needs the Time Entry's review flag and comes with step 8b2. */
export const BUILT_IN_FILTERS = [
  { id: "aboveWorked", conditions: ["aboveWorked:eq:true"], join: "and" as Join },
  { id: "edited", conditions: ["edited:eq:true"], join: "and" as Join },
] as const;

/** The labels and choices the builder shows; the screen fills them in its language. */
export type LineFieldText = {
  day: string;
  billedAs: string;
  category: string;
  matter: string;
  billableHours: string;
  workedHours: string;
  value: string;
  state: string;
  stateBillable: string;
  stateNonBillable: string;
  edited: string;
  changedField: string;
  changed: Record<ChangedField, string>;
  aboveWorked: string;
  instruction: string;
};

/**
 * The builder's fields. `matters` (Todos os casos) and the billed-as Professionals are searched in the lists the screen already holds
 * (≤ 400 Matters, ≤ 2,000 Professionals), never one checkbox each; `value` only with amounts.
 */
export function lineFields(
  t: LineFieldText,
  options: {
    amounts: boolean;
    categories: readonly { id: string; code: string; name: string }[];
    professionals: readonly { id: string; initials: string; name: string }[];
    matters: readonly { id: string; label: string }[] | null;
  },
): FilterField[] {
  const searchIn = (list: readonly { value: string; label: string }[]) => async (text: string) => {
    const q = text.trim().toLocaleLowerCase();
    return list.filter((o) => o.label.toLocaleLowerCase().includes(q)).slice(0, 20);
  };
  const people = options.professionals.map((p) => ({ value: p.id, label: `${p.initials} · ${p.name}` }));
  const fields: FilterField[] = [
    { key: "day", label: t.day, type: "date" },
    { key: "billedAs", label: t.billedAs, type: "reference", options: people, search: searchIn(people) },
    {
      key: "category",
      label: t.category,
      type: "reference",
      nullable: true,
      options: options.categories.map((c) => ({ value: c.id, label: `${c.code} · ${c.name}` })),
    },
  ];
  if (options.matters) {
    const matters = options.matters.map((m) => ({ value: m.id, label: m.label }));
    fields.push({ key: "matter", label: t.matter, type: "reference", options: matters, search: searchIn(matters) });
  }
  fields.push(
    { key: "billableHours", label: t.billableHours, type: "number" },
    { key: "workedHours", label: t.workedHours, type: "number" },
  );
  if (options.amounts) fields.push({ key: "value", label: t.value, type: "number" });
  fields.push(
    {
      key: "state",
      label: t.state,
      type: "enum",
      options: [
        { value: "Billable", label: t.stateBillable },
        { value: "NonBillable", label: t.stateNonBillable },
      ],
    },
    { key: "edited", label: t.edited, type: "boolean" },
    {
      key: "changedField",
      label: t.changedField,
      type: "enum",
      options: CHANGED_FIELDS.map((f) => ({ value: f, label: t.changed[f] })),
    },
    { key: "aboveWorked", label: t.aboveWorked, type: "boolean" },
    { key: "instruction", label: t.instruction, type: "boolean" },
  );
  return fields;
}
