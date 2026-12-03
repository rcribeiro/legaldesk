/**
 * Which message a failed instruction save shows (docs/specs/prebill-review.md §3.7, §3.14): the API's 409 `code` says why, and a
 * text that already exists is named by where it is (the pre-bill's own, or a matter's). Pure, so its cases run without a browser.
 */
export type InstructionFailure =
  "existsPrebill" | "existsMatter" | "notInReview" | "busy" | "stale" | "tooMany" | "error";

export function instructionFailure(
  status: number,
  code: string | undefined,
  problems: { code: string }[],
  onMatter: boolean,
): InstructionFailure {
  if (code === "text-exists") return onMatter ? "existsMatter" : "existsPrebill";
  if (code === "prebill-not-in-review") return "notInReview";
  if (code === "busy") return "busy";
  if (status === 409) return "stale";
  if (problems.some((p) => p.code === "too-many-instructions")) return "tooMany";
  return "error";
}
