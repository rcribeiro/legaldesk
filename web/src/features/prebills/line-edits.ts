import type { Permission } from "@/auth/access";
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

/** Who may edit this section at all (§3.2): its reviewer while it is open, or `prebills.review-edit`; null when they may. */
export function sectionWhyNot(ctx: EditContext): WhyNot | null {
  if (ctx.prebillState !== "InReview") return "not-in-review";
  if (!ctx.review || ctx.review.state === "Concluded" || ctx.review.state === "ConcludedWithRestrictions")
    return "section-concluded";
  const mine = ctx.me !== null && ctx.review.reviewerId === ctx.me;
  if (!mine && !ctx.reviewAny) return "not-reviewer";
  return null;
}

/** Why `action` can't be taken on `lines` (every one must allow it); null when it can. */
export function whyNot(action: LineEditAction, lines: readonly PrebillLine[], ctx: EditContext): WhyNot | null {
  const section = sectionWhyNot(ctx);
  if (section) return section;
  const allowed =
    action === "restore-original" ? RESTORE_PERMISSIONS.some((p) => ctx.can(p)) : ctx.can(EDIT_PERMISSION[action]);
  if (!allowed) return "no-permission";
  if (lines.length === 0) return "none-selected";
  for (const line of lines) {
    if (line.kind !== "Time") return "not-time";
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
export function replaceLines(
  pages: ReadonlyMap<number, PrebillLine[]>,
  updated: readonly PrebillLine[],
): Map<number, PrebillLine[]> {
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
