import type { Permission } from "@/auth/access";
import { parseCellDay, type CellKind } from "../../components/grid/cell-edit.ts";
import type { DateOrder } from "../../components/ui/date-text.ts";
import { parseDuration } from "../time-entries/duration.ts";

import type { PrebillLine, PrebillState, SectionReview } from "./api";

/**
 * Review edits of a Pre-bill's lines, written to their Time Entries (docs/specs/prebill-review.md §3.1, §3.4, §3.14; plan step 8).
 * Pure functions, so they run in `node --test`: which action a User may take on which line and why not, the request body, and the
 * pages after an edit. The server decides; these only explain and disable.
 */
export type LineEditAction =
  | "mark-reviewed"
  | "undo-review"
  | "set-billable-time"
  | "set-productive-time"
  | "edit-narrative"
  | "set-billed-as"
  | "set-day"
  | "set-activity-type"
  | "set-billable"
  | "restore-original";

/** The `time-entries.*` Permission each action needs, on the Pre-bill as on *Revisão por caso* (§3.13). */
export const EDIT_PERMISSION: Record<LineEditAction, Permission> = {
  "mark-reviewed": "time-entries.billing-review",
  "undo-review": "time-entries.billing-review",
  "set-billable-time": "time-entries.edit-billable-time",
  "set-productive-time": "time-entries.edit-productive-time",
  "edit-narrative": "time-entries.edit-narrative",
  "set-billed-as": "time-entries.change-billed-as",
  "set-day": "time-entries.edit-day",
  "set-activity-type": "time-entries.change-activity-type",
  "set-billable": "time-entries.set-billable",
  "restore-original": "time-entries.edit-billable-time",
};

/**
 * *Voltar ao original* puts back only the fields the User may change, each by its Permission (§3.4, §3.13): it needs any one of them,
 * and the server names the fields it kept.
 */
export const RESTORE_PERMISSIONS: readonly Permission[] = [
  "time-entries.edit-billable-time",
  "time-entries.set-billable",
  "time-entries.change-billed-as",
  "time-entries.edit-day",
  "time-entries.change-activity-type",
  "time-entries.edit-narrative",
  "time-entries.edit-productive-time",
];

/** At most this many lines per act (the API's limit); bulk by filter comes with plan step 11. */
export const MAX_SELECTION = 500;

/** Why an action can't be taken: the words are in `edit-messages.ts` (`why.<reason>`). */
export type WhyNot =
  | "not-in-review"
  | "section-concluded"
  | "not-reviewer"
  | "no-review-permission"
  | "no-permission"
  | "reviewed"
  | "not-reviewed"
  | "zeroes-time"
  | "not-time"
  | "not-edited"
  | "none-selected";

/** What decides who may edit a section's lines: the Pre-bill's and the section's state, its reviewer, the User's Permissions. */
export type EditContext = {
  prebillState: PrebillState;
  review: Pick<SectionReview, "state" | "reviewerId"> | null;
  /** The signed-in User's Professional: the section is theirs when they are its reviewer. */
  me: string | null;
  reviewAny: boolean;
  can: (permission: Permission) => boolean;
};

/**
 * Who may edit this section at all (§3.2): its reviewer while it is open and their Profile grants `prebills.review-own`, or
 * `prebills.review-edit`; null when they may.
 */
export function sectionWhyNot(ctx: EditContext): WhyNot | null {
  if (ctx.prebillState !== "InReview") return "not-in-review";
  if (!ctx.review || ctx.review.state === "Concluded" || ctx.review.state === "ConcludedWithRestrictions")
    return "section-concluded";
  // Their own section, while their Profile lets them review it (owner decision 2026-12-04).
  const named = ctx.me !== null && ctx.review.reviewerId === ctx.me;
  if (ctx.reviewAny || (named && ctx.can("prebills.review-own"))) return null;
  return named ? "no-review-permission" : "not-reviewer";
}

/** Why `action` can't be taken on `lines` (every one must allow it); null when it can. */
export function whyNot(action: LineEditAction, lines: readonly PrebillLine[], ctx: EditContext): WhyNot | null {
  const section = sectionWhyNot(ctx);
  if (section) return section;
  // A line that is not a time entry is never changed here, whatever the Profile: say that first, not a Permission.
  if (lines.some((line) => line.kind !== "Time")) return "not-time";
  const allowed =
    action === "restore-original" ? RESTORE_PERMISSIONS.some((p) => ctx.can(p)) : ctx.can(EDIT_PERMISSION[action]);
  if (!allowed) return "no-permission";
  if (lines.length === 0) return "none-selected";
  for (const line of lines) {
    const reviewed = billingReview(line) === "Reviewed";
    if (action === "mark-reviewed") {
      if (reviewed) return "reviewed";
      continue;
    }
    if (action === "undo-review") {
      if (!reviewed) return "not-reviewed";
      continue;
    }
    if (reviewed) return "reviewed";
    if (action === "set-billable-time" && line.activityZeroesTime) return "zeroes-time";
    if (action === "restore-original" && !line.edited) return "not-edited";
  }
  return null;
}

/** The entry's Billing Review state, from "Approval/BillingReview". */
export function billingReview(line: Pick<PrebillLine, "reviewState">): string | null {
  return line.reviewState?.split("/")[1] || null;
}

/** Minutes from a typed time: "0" (and "0:00") is 0 (*Zerar*), anything else as the Timesheet reads it; null when not understood. */
export function parseMinutes(text: string): number | null {
  const value = text.trim();
  if (/^0+([:.,]0+)?$/.test(value)) return 0;
  return parseDuration(value);
}

/** The value an action sends (`minutes`, `narrative`, `billable`, `day`, `activityTypeId`, `professionalId`, `justification`). */
export type EditValue = {
  minutes?: number | null;
  narrative?: string;
  billable?: boolean;
  day?: string;
  activityTypeId?: string;
  professionalId?: string;
  justification?: string | null;
  /** With `restore-original`: only these fields go back (the per-field ↺, ux-v2 §2.4); all when absent. */
  fields?: string[];
};

/** `POST /api/prebills/{id}/review`'s body: the lines, the section's version as read, the value; every entry's version checked. */
export function reviewBody(
  action: LineEditAction,
  lines: readonly PrebillLine[],
  matterId: string,
  contentVersion: number,
  value: EditValue = {},
) {
  const entryVersions: Record<string, number> = {};
  for (const l of lines) if (l.entryVersion !== null) entryVersions[l.id] = l.entryVersion;
  return {
    action,
    lineIds: lines.map((l) => l.id),
    sectionVersions: { [matterId]: contentVersion },
    entryVersions,
    ...value,
  };
}

/** The pages with the edited lines in place of the old ones (same id); other lines untouched. */
export function replaceLines<K>(
  pages: ReadonlyMap<K, PrebillLine[]>,
  updated: readonly PrebillLine[],
): Map<K, PrebillLine[]> {
  const byId = new Map(updated.map((l) => [l.id, l]));
  return new Map([...pages].map(([k, lines]) => [k, lines.map((l) => byId.get(l.id) ?? l)]));
}

/** One line's answer to an act; `kept`: the fields *Voltar ao original* left as they were for want of a Permission. */
export type LineOutcome = {
  lineId: string;
  ok: boolean;
  code: string | null;
  message: string | null;
  kept?: string[] | null;
};

/** The fields kept by *Voltar ao original* across the act's lines, and on how many lines. */
export function keptFields(results: readonly LineOutcome[]): { fields: string[]; lines: number } {
  const fields = new Set<string>();
  let lines = 0;
  for (const r of results) {
    if (!r.ok || !r.kept?.length) continue;
    lines++;
    for (const f of r.kept) fields.add(f);
  }
  return { fields: [...fields], lines };
}

/** The act's answer (§3.8.2 step 9): outcomes, the lines now, the touched section and the totals. */
export type ReviewEditResult = {
  results: LineOutcome[];
  done: number;
  lines: PrebillLine[];
  sections: {
    matterId: string;
    position: number;
    contentVersion: number;
    amountsVersion: number;
    state: string;
    lines: number;
    minutes: number;
    feesGross: number | null;
    discounts: number | null;
    feesNet: number | null;
    spreadPending: boolean;
    /** The section's edited lines now (the navigator's count). */
    editedLines: number | null;
  }[];
  totals: {
    feesGross: number | null;
    discounts: number | null;
    feesNet: number | null;
    total: number | null;
    recalculating: boolean;
  } | null;
};

/** The refusals grouped by code, most frequent first, for one banner ("3 linhas: revisadas …"). */
export function refusals(results: readonly LineOutcome[]): { code: string; message: string; count: number }[] {
  const byCode = new Map<string, { code: string; message: string; count: number }>();
  for (const r of results) {
    if (r.ok || !r.code) continue;
    const found = byCode.get(r.code);
    if (found) found.count++;
    else byCode.set(r.code, { code: r.code, message: r.message ?? "", count: 1 });
  }
  return [...byCode.values()].sort((a, b) => b.count - a.count);
}

/** The grid's editable columns (docs/specs/prebill-review-ux-v2.md §3, §4.1), in Tab order, with the act each saves through. */
export const CELL_FIELDS = {
  day: { action: "set-day", kind: "day" },
  billedAs: { action: "set-billed-as", kind: "choice" },
  activity: { action: "set-activity-type", kind: "choice" },
  narrative: { action: "edit-narrative", kind: "text" },
  billable: { action: "set-billable-time", kind: "time" },
  productive: { action: "set-productive-time", kind: "time" },
} as const satisfies Record<string, { action: LineEditAction; kind: CellKind }>;

export type CellField = keyof typeof CELL_FIELDS;

export function isCellField(id: string | undefined): id is CellField {
  return id !== undefined && Object.hasOwn(CELL_FIELDS, id);
}

/** What a line holds in a field, as an edit sends it: Ctrl+D copies it to the checked lines, Desfazer sends the one before. */
export function valueOfField(field: CellField, line: PrebillLine): EditValue {
  switch (field) {
    case "day":
      return { day: line.day };
    case "billedAs":
      return line.billedAsId ? { professionalId: line.billedAsId } : {};
    case "activity":
      return line.activityTypeId ? { activityTypeId: line.activityTypeId } : {};
    case "narrative":
      return { narrative: line.narrative ?? "" };
    case "billable":
      return { minutes: line.minutes };
    case "productive":
      return { minutes: line.productiveMinutes };
  }
}

/** Whether the line already holds the value (nothing to save). */
export function holds(field: CellField, line: PrebillLine, value: EditValue): boolean {
  switch (field) {
    case "day":
      return value.day === line.day;
    case "billedAs":
      return value.professionalId === line.billedAsId;
    case "activity":
      return value.activityTypeId === line.activityTypeId;
    case "narrative":
      return value.narrative === line.narrative;
    case "billable":
      return value.minutes === line.minutes;
    case "productive":
      return value.minutes === line.productiveMinutes;
  }
}

/** What was typed in a text, time or day cell: the value to send, or why it can't be (`invalidTime`, `invalidDay`, `blank`). */
export type TypedCell = { value: EditValue } | { error: "invalidTime" | "invalidDay" | "blank" };

/**
 * Reads what was typed in a cell (§4.1): Revis. as the Timesheet reads times ("0" bills nothing); Prod. the same, empty to follow
 * the worked time again; Data a day of the line's month, a day/month or a whole date; Descrição trimmed, never empty.
 */
export function readTyped(
  field: Exclude<CellField, "billedAs" | "activity">,
  text: string,
  line: PrebillLine,
  order: DateOrder,
): TypedCell {
  switch (field) {
    case "billable": {
      const minutes = parseMinutes(text);
      return minutes === null ? { error: "invalidTime" } : { value: { minutes } };
    }
    case "productive": {
      if (text.trim() === "") return { value: { minutes: null } };
      const minutes = parseMinutes(text);
      return minutes === null ? { error: "invalidTime" } : { value: { minutes } };
    }
    case "day": {
      const day = parseCellDay(text, line.day, order);
      return day === null ? { error: "invalidDay" } : { value: { day } };
    }
    case "narrative": {
      const narrative = text.trim();
      return narrative === "" ? { error: "blank" } : { value: { narrative } };
    }
  }
}

/**
 * Whether a 409 `stale` answer is sent again by itself (docs/specs/prebill-review.md §3.8.2): only a committed cell, on one line, and
 * only once. That entry's own version still refuses it if the entry itself changed. Any other act re-reads its lines and asks first.
 */
export function mayResendStale(singleCell: boolean, lines: number, attempt: number): boolean {
  return singleCell && lines === 1 && attempt === 0;
}

/** How many of the lines an act was about to send changed since (another entry version), or are no longer where they were. */
export function changedSince(sent: readonly PrebillLine[], fresh: ReadonlyMap<string, PrebillLine>): number {
  let changed = 0;
  for (const line of sent) {
    const now = fresh.get(line.id);
    if (!now || now.entryVersion !== line.entryVersion) changed++;
  }
  return changed;
}

/**
 * What Desfazer sends after a cell's save, in order, on the line's queue: the field back to `before`, and the Billable Time back too
 * when the save changed it as well (an Activity Type that zeroes time, §3.4). Empty when there is nothing that can be sent back (a
 * Narrative that was empty: the edit refuses a blank one), so Desfazer isn't offered.
 */
export function undoSteps(
  field: CellField,
  before: PrebillLine,
  after: PrebillLine,
): { field: CellField; value: EditValue }[] {
  const value = valueOfField(field, before);
  if (field === "narrative" && !value.narrative?.trim()) return [];
  if ((field === "billedAs" && !value.professionalId) || (field === "activity" && !value.activityTypeId)) return [];
  const steps = [{ field, value }];
  if (field !== "billable" && field !== "productive" && after.minutes !== before.minutes && before.minutes !== null)
    steps.push({ field: "billable", value: { minutes: before.minutes } });
  return steps;
}

/** Runs the steps one after another and stops at the first one refused; how many were saved. */
export async function untilRefused<T>(
  steps: readonly T[],
  run: (step: T) => Promise<{ ok: boolean }>,
): Promise<number> {
  let saved = 0;
  for (const step of steps) {
    if (!(await run(step)).ok) break;
    saved++;
  }
  return saved;
}
