import type { Permission } from "@/auth/access";

import type { PrebillLine, PrebillState } from "./api";
import { billingReview, MAX_SELECTION, sectionWhyNot, type EditContext, type ReviewEditResult } from "./line-edits.ts";

/**
 * Edit Total (*Editar total*, docs/specs/prebill-review.md §3.5, §3.8.6, §3.8.7; prebill-review-ux-v2 §4.3, §5.3): the User types
 * what a line, a selection, a Matter, a Professional's work or the whole Pre-bill should come to; the server spreads the difference
 * over the Billable Time in proportion to value, in whole Billing Increments, and answers a preview first. Pure functions, so they run
 * in vitest: who may open it and why not, the request, and the residue sentence. The server decides; these only explain and disable.
 */
export type EditTotalScope =
  | { scope: "line"; matterId: string; lineIds: [string] }
  | { scope: "selection"; matterId: string; lineIds: string[] }
  | { scope: "section"; matterId: string; code: string }
  | {
      scope: "professional";
      professionalId: string;
      name: string;
      /** A Profissionais row (Category and rate) narrows the scope to that row's lines. */
      categoryId?: string | null;
      rate?: number | null;
      /** Within one Matter; absent: across the Pre-bill. */
      matterId?: string;
    }
  | { scope: "prebill" };

/** One adjusted line of the answer. */
export type EditTotalChange = {
  lineId: string;
  matterId: string;
  matterCode: string;
  professionalId: string;
  professionalName: string;
  day: string;
  minutesBefore: number;
  minutesAfter: number;
  valueBefore: number;
  valueAfter: number;
};

export const PROTECTED_REASONS = [
  "activity-protected",
  "reviewed",
  "own-time",
  "activity-zeroes-time",
  "no-rate",
  "section-not-editable",
] as const;

export type ProtectedReason = (typeof PROTECTED_REASONS)[number];

/** A line the spread leaves alone, and why. */
export type EditTotalProtected = {
  lineId: string;
  matterId: string;
  matterCode: string;
  professionalName: string;
  day: string;
  minutes: number;
  value: number;
  reason: string;
};

/** `POST /api/prebills/{id}/edit-total`'s answer: the preview and the applied act have the same shape. */
export type EditTotalResult = {
  preview: boolean;
  currency: string;
  target: number;
  grossBefore: number;
  grossAfter: number;
  /** grossAfter − target: time moves in whole Billing Increments, so it may not be 0. */
  residue: number;
  protectedAmount: number;
  adjustableAmount: number;
  /** The Billing Increment, in minutes. */
  increment: number;
  adjusted: number;
  protectedCount: number;
  direction: "lower" | "raise";
  justificationRequired: boolean;
  changes: EditTotalChange[];
  protected: EditTotalProtected[];
  sectionVersions: Record<string, number>;
  sections: ReviewEditResult["sections"];
  totals: ReviewEditResult["totals"];
  payors: unknown[];
  /** Only after apply: what Desfazer undoes. */
  eventId: string | null;
};

/** Why Edit Total can't be opened; the words are in `edit-total-messages.ts` (`why.<reason>`). */
export type EditTotalWhy =
  | "not-in-review"
  | "no-amounts"
  | "no-billable-time"
  | "no-total"
  | "section-concluded"
  | "not-reviewer"
  | "none-selected"
  | "too-many"
  | "too-large"
  | "not-time"
  | "one-line"
  | "reviewed"
  | "zeroes-time"
  | "no-lines";

/** Edit Total's own Permissions (§3.13): lowering and raising are granted apart, as LegalDesk 12 does. */
export const LOWER_TOTAL: Permission = "prebills.lower-total";
export const RAISE_TOTAL: Permission = "prebills.raise-total";

/**
 * Why the User can't open Edit Total on this scope; null when they can. The Pre-bill must be in review; the User needs to see
 * amounts, to change Billable Time and to lower or raise totals. A section, a selection or a line also needs the section open and
 * the User its reviewer (or `prebills.review-edit`); a selection 1–500 time lines; a line one time line that is not Reviewed nor of
 * an Activity Type that zeroes time. A section, a Professional's row or the whole Pre-bill whose stored line count (`count`) is
 * above 500 is refused up front, as the server would (`too-many-lines`); otherwise they are checked per section by the server,
 * which lists the lines it leaves alone.
 */
export function editTotalWhyNot(input: {
  scope: EditTotalScope["scope"];
  prebillState: PrebillState;
  can: (permission: Permission) => boolean;
  /** For a section, a selection or a line: who may edit that section. */
  section?: EditContext | null;
  /** For a selection or a line: the lines. */
  lines?: readonly PrebillLine[];
  /** For a section, a Professional's row or the Pre-bill: its stored line count. */
  count?: number;
}): EditTotalWhy | null {
  const { scope, can } = input;
  if (input.prebillState !== "InReview") return "not-in-review";
  if (!can("billing.view-amounts")) return "no-amounts";
  if (!can("time-entries.edit-billable-time")) return "no-billable-time";
  if (!can(LOWER_TOTAL) && !can(RAISE_TOTAL)) return "no-total";
  if (scope === "section" || scope === "selection" || scope === "line") {
    const why = input.section ? sectionWhyNot(input.section) : "section-concluded";
    if (why === "not-in-review" || why === "section-concluded" || why === "not-reviewer") return why;
  }
  if ((scope === "section" || scope === "professional" || scope === "prebill") && (input.count ?? 0) > MAX_SELECTION) {
    return "too-large";
  }
  if (scope === "selection" || scope === "line") {
    const lines = input.lines ?? [];
    if (lines.length === 0) return "none-selected";
    if (scope === "line" && lines.length !== 1) return "one-line";
    if (lines.length > MAX_SELECTION) return "too-many";
    if (lines.some((l) => l.kind !== "Time")) return "not-time";
    if (scope === "line") {
      const line = lines[0]!;
      if (billingReview(line) === "Reviewed") return "reviewed";
      if (line.activityZeroesTime) return "zeroes-time";
    }
  }
  return null;
}

/** Why the preview's direction can't be applied by this User (`lower` needs lower-total, `raise` raise-total); null when it can. */
export function directionWhyNot(
  direction: EditTotalResult["direction"],
  can: (permission: Permission) => boolean,
): "no-lower" | "no-raise" | null {
  if (direction === "lower" && !can(LOWER_TOTAL)) return "no-lower";
  if (direction === "raise" && !can(RAISE_TOTAL)) return "no-raise";
  return null;
}

/** `POST …/edit-total`'s body. Applying sends back exactly the `sectionVersions` the preview returned. */
export function editTotalBody(
  scope: EditTotalScope,
  target: number,
  options: { preview: boolean; sectionVersions?: Record<string, number>; justification?: string },
) {
  const body: Record<string, unknown> = { scope: scope.scope, target, preview: options.preview };
  switch (scope.scope) {
    case "line":
    case "selection":
      body.lineIds = [...scope.lineIds];
      break;
    case "section":
      body.matterId = scope.matterId;
      break;
    case "professional":
      body.professionalId = scope.professionalId;
      if (scope.matterId) body.matterId = scope.matterId;
      if (scope.categoryId !== undefined) body.categoryId = scope.categoryId;
      if (scope.rate !== undefined && scope.rate !== null) body.rate = scope.rate;
      break;
    case "prebill":
      break;
  }
  if (!options.preview && options.sectionVersions) body.sectionVersions = options.sectionVersions;
  const justification = options.justification?.trim();
  if (justification) body.justification = justification;
  return body;
}

/** `GET …/edit-total/current`'s answer: the scope's time fees gross before any change (null when the scope is above 500 lines). */
export type EditTotalCurrent = {
  scope: string;
  currency: string;
  lines: number;
  tooMany: boolean;
  gross: number | null;
};

/**
 * Where the dialog reads the current total as it opens, for a Matter section or the whole Pre-bill (the server sums the stored
 * rounding groups, never the lines); null for a scope whose total the screen already knows (a line, a selection, a Professional's row).
 */
export function currentTotalPath(prebillId: string, scope: EditTotalScope): string | null {
  if (scope.scope === "section")
    return `/api/prebills/${prebillId}/edit-total/current?scope=section&matterId=${encodeURIComponent(scope.matterId)}`;
  if (scope.scope === "prebill") return `/api/prebills/${prebillId}/edit-total/current?scope=prebill`;
  return null;
}

/** The dialog's opening words for its scope (the key in `edit-total-messages.ts` and what fills it), so each says what changes. */
export function introOf(scope: EditTotalScope): {
  key: `intro.${EditTotalScope["scope"]}`;
  values: Record<string, string>;
} {
  switch (scope.scope) {
    case "line":
      return { key: "intro.line", values: {} };
    case "selection":
      return { key: "intro.selection", values: { n: String(scope.lineIds.length) } };
    case "section":
      return { key: "intro.section", values: { code: scope.code } };
    case "professional":
      return { key: "intro.professional", values: { name: scope.name } };
    case "prebill":
      return { key: "intro.prebill", values: {} };
  }
}

/** A target the API takes: a number ≥ 0 with at most 2 decimals; null otherwise (blank, NaN, negative). */
export function validTarget(value: number | null): number | null {
  if (value === null || !Number.isFinite(value) || value < 0) return null;
  // 2.05 × 100 is 204.99999999999997 in binary floating point: compare to the nearest cent, not exactly.
  return Math.abs(value * 100 - Math.round(value * 100)) < 1e-6 ? value : null;
}

/**
 * The residue in words' parts (§3.5 rule 4): `exact` when the total landed on the target (to the cent); otherwise the sign and
 * the absolute difference, "Total obtido 2.040,00; alvo 2.050,00 (−10,00): o tempo anda em unidades de 6 minutos".
 */
export function residueOf(result: Pick<EditTotalResult, "residue">):
  | { exact: true }
  | {
      exact: false;
      sign: "+" | "−";
      amount: number;
    } {
  const cents = Math.round(result.residue * 100);
  if (cents === 0) return { exact: true };
  return { exact: false, sign: cents > 0 ? "+" : "−", amount: Math.abs(cents) / 100 };
}

/** The first `max` items and how many more there are ("e mais N"). */
export function firstOf<T>(items: readonly T[], max: number): { shown: T[]; more: number } {
  return { shown: items.slice(0, max), more: Math.max(0, items.length - max) };
}

/** The protected lines counted by reason, most frequent first. */
export function protectedByReason(lines: readonly EditTotalProtected[]): { reason: string; count: number }[] {
  const counts = new Map<string, number>();
  for (const l of lines) counts.set(l.reason, (counts.get(l.reason) ?? 0) + 1);
  return [...counts].map(([reason, count]) => ({ reason, count })).sort((a, b) => b.count - a.count);
}

/** The codes `edit-total` and its undo answer, each with its own words (any other falls back to the generic one). */
export const EDIT_TOTAL_CODES = [
  "nothing-to-adjust",
  "no-change",
  "too-many-lines",
  "justification-required",
  "invalid-target",
  "lower-total-not-permitted",
  "raise-total-not-permitted",
  "amounts-not-permitted",
  "stale",
  "busy",
  "prebill-not-in-review",
  "edit-total-refused",
  "undo-conflict",
  "undo-refused",
] as const;

export type EditTotalCode = (typeof EDIT_TOTAL_CODES)[number];

/** The refusal's code: the answer's own, else its first problem's; null when it isn't one Edit Total explains. */
export function editTotalCode(r: { code?: string; problems: readonly { code: string }[] }): EditTotalCode | null {
  const code = r.code ?? r.problems[0]?.code;
  return code && (EDIT_TOTAL_CODES as readonly string[]).includes(code) ? (code as EditTotalCode) : null;
}

/** How many lines a refusal lists (`edit-total-refused`, `undo-conflict`, `undo-refused`: `lines: [{lineId, code, message}]`). */
export function refusedLines(
  body: Record<string, unknown> | undefined,
): { lineId: string; code: string; message: string }[] {
  const lines = body?.lines;
  return Array.isArray(lines) ? (lines as { lineId: string; code: string; message: string }[]) : [];
}
