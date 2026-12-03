import type { ApiResult } from "@/api/http";
import { useAccess } from "@/auth/access";

import type { PrebillState, SectionReview, SectionWhyNot } from "./api";
import type { ReviewMessages } from "./review-messages";

/** The label of a Pre-bill state the review adds (*Revisada* ±); null for the others. */
export function reviewedLabel(m: ReviewMessages, state: PrebillState): string | null {
  if (state === "Reviewed") return m.stateReviewed;
  if (state === "ReviewedWithRestrictions") return m.stateReviewedWithRestrictions;
  return null;
}

/** The Permissions the section acts read, from the Active Profile. */
export function useReviewPermissions() {
  const { can } = useAccess();
  return {
    reviewEdit: can("prebills.review-edit"),
    delegate: can("prebills.delegate"),
    recall: can("prebills.recall"),
  };
}

export type ActDone = { review: SectionReview; prebillState: PrebillState };

/** The API's codes a section act answers, each with its own message (any other falls back to the generic one). */
const CODES = [
  "stale",
  "recalculating",
  "busy",
  "prebill-not-in-review",
  "counts-changed",
  "not-section-reviewer",
  "delegate-not-permitted",
  "recall-not-permitted",
  "already-reviewer",
  "no-next-reviewer",
  "no-previous-reviewer",
  "invalid-state",
  "professional-required",
  "professional-not-found",
  "professional-inactive",
  "professional-without-user",
  "not-a-professional",
  "instruction-required",
  "too-many-lines",
] as const;

type Code = (typeof CODES)[number];

/** Why the server refused, in the User's words: the code of a 403, 409 or 422 (the first problem's), else a generic message. */
export function actError(m: ReviewMessages, r: Extract<ApiResult<unknown>, { ok: false }>): string {
  const code = r.code ?? r.problems[0]?.code;
  return code && (CODES as readonly string[]).includes(code) ? m[`error.${code as Code}`] : m["error.generic"];
}

/** A disabled section act's reason, by its real cause. */
export function whyText(m: ReviewMessages, why: SectionWhyNot): string {
  switch (why) {
    case "notInReview":
      return m.whyNotInReview;
    case "concluded":
      return m.whyConcluded;
    case "notConcluded":
      return m.whyOpen;
    case "noNext":
      return m.whyNoNext;
    case "noPrevious":
      return m.whyNoPrevious;
    case "alreadyYours":
      return m.whyAlreadyYours;
    case "notRecall":
      return m.whyNotRecall;
    case "notDelegate":
      return m.whyNotDelegate;
    case "notReviewer":
      return m.whyNotReviewer;
  }
}
