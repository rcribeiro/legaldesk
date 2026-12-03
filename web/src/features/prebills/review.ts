import type { ApiResult } from "@/api/http";
import { useAccess } from "@/auth/access";

import type { PrebillState, SectionReview } from "./api";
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

/** Why the server refused, in the User's words (409 codes; a 403 or 422 brings its own message). */
export function actError(m: ReviewMessages, r: Extract<ApiResult<unknown>, { ok: false }>): string {
  if (r.problems[0]?.message) return r.problems[0].message;
  switch (r.code) {
    case "stale":
      return m["error.stale"];
    case "recalculating":
      return m["error.recalculating"];
    case "busy":
      return m["error.busy"];
    case "prebill-not-in-review":
      return m["error.prebill-not-in-review"];
    case "counts-changed":
      return m["error.counts-changed"];
    default:
      return r.status === 403 && r.message ? r.message : m["error.generic"];
  }
}
