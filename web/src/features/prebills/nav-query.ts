import type { Condition, SortKey } from "../../components/list/list-query.ts";
import { filterLocal, type LocalField, sortLocal } from "../../components/list/local-query.ts";

import { type NavRow, SECTION_STATES, type SectionNav } from "./api.ts";

/** The names the navigator's rows point to: reviewers and Responsible Partners (Professionals), and Clients. */
export type NavNames = {
  people: ReadonlyMap<string, { initials: string | null; name: string | null }>;
  clients: ReadonlyMap<string, { code: string; name: string }>;
};

export function navNames(reviewers: SectionNav["reviewers"], clients: SectionNav["clients"]): NavNames {
  return {
    people: new Map(reviewers.map((r) => [r.id, r])),
    clients: new Map((clients ?? []).map((c) => [c.id, c])),
  };
}

/**
 * The navigator's columns for sort and filter (docs/specs/prebill-review-ux-v2.md §6 "Other grids"), the same names as the
 * server's (`NavFields`, `client`, `partner`): Caso (`position`, the Pre-bill's order), state (in its lifecycle order), reviewer and
 * partner (by name), Client (by code), lines, edited lines, edited, value.
 */
export function navFields(names: NavNames): Record<string, LocalField<NavRow>> {
  const person = (id: string | null | undefined) => (id ? (names.people.get(id)?.name ?? null) : null);
  return {
    position: { type: "number", value: (r) => r.position },
    state: { type: "enum", value: (r) => r.state, sortValue: (r) => SECTION_STATES.indexOf(r.state) },
    reviewer: { type: "reference", value: (r) => r.reviewerId, sortValue: (r) => person(r.reviewerId) },
    partner: {
      type: "reference",
      value: (r) => r.responsiblePartnerId ?? null,
      sortValue: (r) => person(r.responsiblePartnerId),
    },
    client: { type: "reference", value: (r) => r.clientId ?? null, sortValue: (r) => r.clientCode },
    lines: { type: "number", value: (r) => r.lines },
    editedLines: { type: "number", value: (r) => r.editedLines },
    edited: { type: "boolean", value: (r) => r.editedLines > 0 },
    net: { type: "number", value: (r) => r.net },
  };
}

/** The sort keys the server takes on a Pre-bill of more than one page: columns of the section. */
export const NAV_SERVER_SORTS: ReadonlySet<string> = new Set(["position", "state", "lines", "editedLines", "net"]);

/**
 * The name sorts the server takes on a Pre-bill whose sections carry the names (`sectionNames`, step 8b2c): the reviewer's and the
 * partner's names, the Client's code. A Pre-bill generated before them sorts by name only when the list is whole.
 */
export const NAV_NAME_SORTS: ReadonlySet<string> = new Set(["client", "reviewer", "partner"]);

/** Whether the server can sort a Pre-bill of more than one page by this key. */
export function navServerSort(field: string, sectionNames: boolean): boolean {
  return NAV_SERVER_SORTS.has(field) || (sectionNames && NAV_NAME_SORTS.has(field));
}

/** The navigator's filter and sort over a list it holds whole, ties in the Pre-bill's order. */
export function navArrange(
  sort: readonly SortKey[],
  conditions: readonly Condition[],
  fields: Record<string, LocalField<NavRow>>,
): (rows: NavRow[]) => NavRow[] {
  if (sort.length === 0 && conditions.length === 0) return (rows) => rows;
  return (rows) => sortLocal(filterLocal(rows, conditions, fields), sort, fields, (a, b) => a.position - b.position);
}
