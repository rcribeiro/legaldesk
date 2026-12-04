import type { Permission } from "@/auth/access";

import { changed, type ChangedField, type PrebillLine } from "./api.ts";
import { billingReview, sectionWhyNot, type EditContext, type WhyNot } from "./line-edits.ts";

/**
 * What an edited line changed, field by field (docs/specs/prebill-review-ux-v2.md §8, §2.4): the grid's cell marks ("Original: …") and
 * the per-field ↺ that puts one field back. Pure, so it runs in `node --test`. The server compares and decides; this only shows.
 */

/** The fields *Voltar ao original* puts back one by one, as the API names them (`fields`). */
export type RestoreField =
  | "billableMinutes"
  | "productiveMinutes"
  | "billable"
  | "billedAsProfessionalId"
  | "workedOn"
  | "activityTypeId"
  | "narrative";

export type LineChange = {
  field: ChangedField;
  /** The grid column that shows it. */
  column: string;
  /** What the per-field ↺ sends; null for the value, which follows the other fields. */
  restore: RestoreField | null;
  /** The Permission that changes it (and so puts it back). */
  permission: Permission | null;
};

/** In the grid's column order. */
export const LINE_CHANGES: readonly LineChange[] = [
  { field: "day", column: "day", restore: "workedOn", permission: "time-entries.edit-day" },
  {
    field: "billedAs",
    column: "billedAs",
    restore: "billedAsProfessionalId",
    permission: "time-entries.change-billed-as",
  },
  {
    field: "activityType",
    column: "activity",
    restore: "activityTypeId",
    permission: "time-entries.change-activity-type",
  },
  { field: "narrative", column: "narrative", restore: "narrative", permission: "time-entries.edit-narrative" },
  {
    field: "billableMinutes",
    column: "billable",
    restore: "billableMinutes",
    permission: "time-entries.edit-billable-time",
  },
  {
    field: "productiveMinutes",
    column: "productive",
    restore: "productiveMinutes",
    permission: "time-entries.edit-productive-time",
  },
  { field: "value", column: "value", restore: null, permission: null },
  { field: "billable", column: "situation", restore: "billable", permission: "time-entries.set-billable" },
];

/** The changes of a line, in column order (none when it isn't edited). */
export function lineChanges(line: Pick<PrebillLine, "edited" | "changedFields">): LineChange[] {
  if (!line.edited) return [];
  return LINE_CHANGES.filter((c) => changed(line, c.field));
}

/** The change shown in a column of this line, if any. */
export function changeIn(line: Pick<PrebillLine, "edited" | "changedFields">, column: string): LineChange | undefined {
  if (!line.edited) return undefined;
  return LINE_CHANGES.find((c) => c.column === column && changed(line, c.field));
}

/** Why one field can't be put back: the edit rules', or the value's (it follows the other fields). */
export type RestoreWhyNot = WhyNot | "follows-fields";

/** Why one field of this line can't be put back on its own; null when it can. */
export function restoreFieldWhyNot(line: PrebillLine, change: LineChange, ctx: EditContext): RestoreWhyNot | null {
  const section = sectionWhyNot(ctx);
  if (section) return section;
  if (change.restore === null || change.permission === null) return "follows-fields";
  if (!ctx.can(change.permission)) return "no-permission";
  if (billingReview(line) === "Reviewed") return "reviewed";
  return null;
}

/** How each original reads (the caller's formats: hours, dates, money). */
export type OriginalFormats = {
  hours: (minutes: number) => string;
  date: (iso: string) => string;
  money: (value: number) => string;
  billable: (billable: boolean) => string;
  /** The original Activity Type's name; null while unknown. */
  activityType: (id: string) => string | null;
  /** The Narrative: its original text isn't sent with the line. */
  narrative: string;
  /** An original the screen can't name (an Activity Type not read yet). */
  unknown: string;
};

/** The original value of a changed field, in words ("2,50 h", "05/10/26"); the times that followed the Worked Time read as it. */
export function originalText(line: PrebillLine, field: ChangedField, f: OriginalFormats): string {
  switch (field) {
    case "billableMinutes": {
      const minutes = line.originalMinutes ?? line.workedMinutes;
      return minutes === null ? f.unknown : f.hours(minutes);
    }
    case "productiveMinutes": {
      const minutes = line.originalProductiveMinutes ?? line.workedMinutes;
      return minutes === null ? f.unknown : f.hours(minutes);
    }
    case "billable":
      return line.originalBillable === null ? f.unknown : f.billable(line.originalBillable);
    case "billedAs":
      return line.originalBilledAs ?? f.unknown;
    case "day":
      return line.originalDay ? f.date(line.originalDay) : f.unknown;
    case "activityType":
      return (line.originalActivityTypeId && f.activityType(line.originalActivityTypeId)) || f.unknown;
    case "narrative":
      return f.narrative;
    case "value":
      return line.originalValue === null ? f.unknown : f.money(line.originalValue);
  }
}
