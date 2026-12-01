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
 * review the Matter's time. Any active Professional; each shows as a removable chip, and the picker adds one at a time.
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
        <ul className="flex flex-wrap gap-2" aria-label={m.otherReviewers}>
          {value.map((r) => (
            <li key={r.id} className="flex items-center gap-1 rounded-sm border bg-muted px-2 py-1 text-sm">
              <span>
                <span className="font-semibold">{r.initials}</span> {r.name}
              </span>
              {!readOnly && (
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  aria-label={m.removeReviewer.replace("{name}", r.initials)}
                  onClick={() => onChange(value.filter((x) => x.id !== r.id))}
                >
                  <Icon name="close" size="sm" />
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
