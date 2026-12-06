import type { Condition, FilterField, SortKey } from "../../components/list/list-query.ts";
import { formatCondition, formatSort } from "../../components/list/list-query.ts";

/** How the conditions combine: all of them (E) or any one (OU); as `Join` in components/list/sort-filter.tsx. */
type Join = "and" | "or";

/**
 * The advanced filter of the Pre-bill's entries (docs/specs/prebill-review-ux-v2.md §6, step 8b1): the fields the lines hold, the
 * conditions kept in the address (`lf`, `ljoin`, `lsort`), the built-in filters and the User's saved ones. Times are typed in hours
 * (the address keeps them so, as the chips show them) and sent in whole minutes, the API's unit. The Time Entry's own fields (who
 * worked, Activity Type, Productive Time, reviewed, approval; step 8b2a) are a mirror the line keeps since then: a Pre-bill generated
 * before has `lineFacts` false and the builder doesn't offer them (`FACT_FIELDS`).
 */

/** The fields typed in hours in the address and sent in minutes. */
const HOURS: Record<string, string> = {
  billableHours: "billableMinutes",
  workedHours: "workedMinutes",
  productiveHours: "productiveMinutes",
};

/** The fields that read the Time Entry's facts on the line (step 8b2a): only on a Pre-bill with `lineFacts`. */
export const FACT_FIELDS: ReadonlySet<string> = new Set([
  "workedBy",
  "activityType",
  "productiveHours",
  "billingReviewed",
  "approval",
  "office",
  "practiceGroup",
]);

/**
 * Descrição (`narrative`, step 8b2b): read from the Time Entry inside one section only, never over Todos os casos, and only joined by
 * E with the other conditions (the server walks the lines the others keep).
 */
export const NARRATIVE_FIELD = "narrative";

/** The conditions use Descrição (`narrative:…`). */
export function usesNarrative(conditions: readonly { field: string }[]): boolean {
  return conditions.some((c) => c.field === NARRATIVE_FIELD);
}

/** The saved or built-in filter's conditions (`field:op:value`) read the entry's facts, so it needs a Pre-bill with `lineFacts`. */
export function usesFacts(conditions: readonly string[]): boolean {
  return conditions.some((c) => FACT_FIELDS.has(c.split(":", 1)[0] ?? ""));
}

/** The problem code of a filter on the entry's facts over a Pre-bill generated before its lines kept them (422). */
export const LINE_FACTS_MISSING = "line-facts-missing";

/**
 * What a failed filtered read says: the entry's facts are missing on this Pre-bill (422 `line-facts-missing`, e.g. a pasted link
 * or a saved filter), the server refuses the filter (400), or the read failed.
 */
export function filterFailure(
  httpStatus: number,
  code?: string,
): "factsMissing" | "narrativeOr" | "narrativeSection" | "refused" | "error" {
  if (httpStatus === 422 && code === LINE_FACTS_MISSING) return "factsMissing";
  if (code === "narrative-needs-and") return "narrativeOr";
  if (code === "narrative-needs-section") return "narrativeSection";
  return httpStatus === 400 ? "refused" : "error";
}

/** The Time Approval states the "Aprovação" field offers (`approval:in|notIn:…`, one condition like `changedFields`). */
export const APPROVAL_STATES = ["Pending", "Approved", "Rejected"] as const;
export type ApprovalState = (typeof APPROVAL_STATES)[number];

/**
 * The edited fields "Editado no campo" (`changedFields`) offers. The API reads the field as one condition over the line's bit mask,
 * whatever the filter's E or OU: `in` keeps a line edited in any of them, `notIn` one edited in none.
 */
export const CHANGED_FIELDS = [
  "billableMinutes",
  "productiveMinutes",
  "billable",
  "billedAs",
  "day",
  "activityType",
  "narrative",
] as const;
export type ChangedField = (typeof CHANGED_FIELDS)[number];

/** One condition as the API reads it: hours to whole minutes; the rest as it is. */
export function apiCondition(c: Condition): string {
  const minutes = HOURS[c.field];
  if (minutes) {
    const values = c.value.split(",").map((v) => (v.trim() === "" ? "" : String(Math.round(Number(v) * 60))));
    return formatCondition({ field: minutes, op: c.op, value: values.join(",") });
  }
  return formatCondition(c);
}

/** The view as API parameters (`f=…&join=or&sort=…`), empty when there is none; one `f` per chip. */
export function linesApi(conditions: readonly Condition[], join: Join, sort: readonly SortKey[] = []): string {
  const out = new URLSearchParams();
  const sent = conditions.map(apiCondition);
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
  "productiveHours",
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

/** The built-in filters (§6), in the address's grammar; `facts`: reads the entry's facts, so only with `lineFacts`. */
export const BUILT_IN_FILTERS = [
  { id: "notReviewed", conditions: ["billingReviewed:eq:false"], join: "and" as Join, facts: true },
  { id: "aboveWorked", conditions: ["aboveWorked:eq:true"], join: "and" as Join, facts: false },
  { id: "edited", conditions: ["edited:eq:true"], join: "and" as Join, facts: false },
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
  workedBy: string;
  activityType: string;
  productiveHours: string;
  billingReviewed: string;
  approval: string;
  approvalStates: Record<ApprovalState, string>;
  narrative: string;
  office: string;
  practiceGroup: string;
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
    /** The Pre-bill's lines carry the entry's facts (step 8b2a); false on older Pre-bills, which don't offer those fields. */
    lineFacts: boolean;
    /** Every Activity Type, inactive ones too (a line keeps the type it was worked with), named by the screen. */
    activityTypes: readonly { id: string; name: string }[];
    /** The Tenant's Offices and Practice Groups (Reference Lists), for Escritório and Grupo jurídico. */
    offices?: readonly { id: string; name: string }[];
    practiceGroups?: readonly { id: string; name: string }[];
    /**
     * Who worked: every Professional, those who have left too, searched on the server, with the labels of the values chosen;
     * the billed-as list when absent.
     */
    workedBy?: {
      options: readonly { value: string; label: string }[];
      search: (text: string) => Promise<{ value: string; label: string }[]>;
    };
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
      key: "changedFields",
      label: t.changedField,
      type: "enum",
      options: CHANGED_FIELDS.map((f) => ({ value: f, label: t.changed[f] })),
    },
    { key: "aboveWorked", label: t.aboveWorked, type: "boolean" },
    { key: "instruction", label: t.instruction, type: "boolean" },
  );
  // Descrição only inside one section (§11): Todos os casos doesn't offer it, and the bar says why.
  if (!options.matters) fields.push({ key: NARRATIVE_FIELD, label: t.narrative, type: "longText" });
  if (options.lineFacts) {
    const types = options.activityTypes.map((a) => ({ value: a.id, label: a.name }));
    fields.push(
      options.workedBy
        ? {
            key: "workedBy",
            label: t.workedBy,
            type: "reference",
            options: [...options.workedBy.options],
            search: options.workedBy.search,
          }
        : { key: "workedBy", label: t.workedBy, type: "reference", options: people, search: searchIn(people) },
      { key: "activityType", label: t.activityType, type: "reference", options: types, search: searchIn(types) },
      { key: "productiveHours", label: t.productiveHours, type: "number" },
      { key: "billingReviewed", label: t.billingReviewed, type: "boolean" },
      {
        key: "approval",
        label: t.approval,
        type: "enum",
        options: APPROVAL_STATES.map((s) => ({ value: s, label: t.approvalStates[s] })),
      },
      {
        key: "office",
        label: t.office,
        type: "enum",
        options: (options.offices ?? []).map((o) => ({ value: o.id, label: o.name })),
      },
      {
        key: "practiceGroup",
        label: t.practiceGroup,
        type: "enum",
        options: (options.practiceGroups ?? []).map((o) => ({ value: o.id, label: o.name })),
      },
    );
  }
  return fields;
}
