import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { ProfessionalPicker } from "@/features/professionals/professional-picker";
import type { ProfessionalRef } from "@/features/professionals/professional-ref";

import { matterMessages } from "./messages";

/** The most Other Reviewers a Matter takes (docs/specs/time-review-by-matter.md §3.1); the server checks it again. */
export const OTHER_REVIEWERS_LIMIT = 20;

/**
 * "Outros revisores" on the Matter (ADR-0053 §3): Professionals besides the Responsible Partner and the Matter Reviewer who
 * review the Matter's time. Any active Professional; the picker adds one at a time, at the end. The list is ordered: a Pre-bill
 * section's reviewer flow follows it after the Matter Reviewer and the Responsible Partner (docs/specs/prebill-review.md §3.2), so
 * each row shows its place and moves up or down with buttons (no dragging, WCAG 2.2 SC 2.5.7); the first has no "up" and the
 * last no "down", rather than a disabled button.
 */
export function OtherReviewersField({
  value,
  onChange,
  exclude,
  readOnly,
  error,
}: {
  value: ProfessionalRef[];
  onChange: (value: ProfessionalRef[]) => void;
  /** The Responsible Partner and the Matter Reviewer: they review the Matter already. */
  exclude: (string | null | undefined)[];
  readOnly?: boolean;
  error?: string;
}) {
  const { m } = useI18n(matterMessages);
  const full = value.length >= OTHER_REVIEWERS_LIMIT;
  return (
    <div className="flex flex-col gap-2" data-tour="matter-other-reviewers">
      <Field
        id="matter-other-reviewers"
        label={m.otherReviewers}
        help={full ? m.otherReviewersFull : m.otherReviewersHelp}
        error={error}
        className="sm:max-w-md"
      >
        <ProfessionalPicker
          value={null}
          readOnly={readOnly || full}
          onPick={(o) => {
            if (!o || value.some((r) => r.id === o.id) || exclude.includes(o.id)) return;
            onChange([...value, { id: o.id, initials: o.label, name: o.detail ?? "" }]);
          }}
        />
      </Field>
      {value.length > 0 && (
        <ol className="flex flex-col gap-1 sm:max-w-md" aria-label={m.otherReviewersOrder}>
          {value.map((r, i) => (
            <li key={r.id} className="flex items-center gap-1 rounded-sm border bg-muted px-2 py-0.5 text-sm">
              <span className="w-6 shrink-0 text-right text-muted-foreground tabular-nums">{i + 1}.</span>
              <span className="min-w-0 flex-1 truncate">
                <span className="font-semibold">{r.initials}</span> {r.name}
              </span>
              {!readOnly && (
                <>
                  {i === 0 ? (
                    <span className="inline-block h-6 w-8" aria-hidden="true" />
                  ) : (
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={m.moveReviewerUp.replace("{name}", r.initials)}
                      onClick={() => onChange(move(value, i, i - 1))}
                    >
                      <Icon name="arrow_upward" size="sm" />
                    </Button>
                  )}
                  {i === value.length - 1 ? (
                    <span className="inline-block h-6 w-8" aria-hidden="true" />
                  ) : (
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={m.moveReviewerDown.replace("{name}", r.initials)}
                      onClick={() => onChange(move(value, i, i + 1))}
                    >
                      <Icon name="arrow_downward" size="sm" />
                    </Button>
                  )}
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    aria-label={m.removeReviewer.replace("{name}", r.initials)}
                    onClick={() => onChange(value.filter((x) => x.id !== r.id))}
                  >
                    <Icon name="close" size="sm" />
                  </Button>
                </>
              )}
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}

/** The list with the item at `from` moved to `to`. */
function move<T>(list: T[], from: number, to: number): T[] {
  const next = [...list];
  const [item] = next.splice(from, 1);
  if (item === undefined) return list;
  next.splice(to, 0, item);
  return next;
}
