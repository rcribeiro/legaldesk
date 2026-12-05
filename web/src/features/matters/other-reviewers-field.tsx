import { useEffect, useRef, useState } from "react";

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
 * last no "down", rather than a disabled button. After a move, focus stays on the moved row (its button in the same direction, or
 * the other one when it reached an end: SC 2.1.1, 2.4.3) and a polite live region says its new place.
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
  const { m, format, count } = useI18n(matterMessages);
  const full = value.length >= OTHER_REVIEWERS_LIMIT;
  const buttons = useRef(new Map<string, { up: HTMLButtonElement | null; down: HTMLButtonElement | null }>());
  const pending = useRef<{ id: string; dir: "up" | "down" } | null>(null);
  const [announcement, setAnnouncement] = useState("");

  useEffect(() => {
    const target = pending.current;
    if (!target) return;
    pending.current = null;
    const row = buttons.current.get(target.id);
    (target.dir === "up" ? (row?.up ?? row?.down) : (row?.down ?? row?.up))?.focus();
  }, [value]);

  function moveTo(i: number, dir: "up" | "down") {
    const r = value[i];
    if (!r) return;
    const to = dir === "up" ? i - 1 : i + 1;
    pending.current = { id: r.id, dir };
    setAnnouncement(format(m.reviewerMoved, { name: r.initials, position: count(to + 1), count: count(value.length) }));
    onChange(move(value, i, to));
  }

  function ref(id: string, dir: "up" | "down") {
    return (el: HTMLButtonElement | null) => {
      const row = buttons.current.get(id) ?? { up: null, down: null };
      row[dir] = el;
      buttons.current.set(id, row);
    };
  }

  return (
    <div className="flex flex-col gap-2" data-tour="matter-other-reviewers">
      <Field
        id="matter-other-reviewers"
        label={m.otherReviewers}
        help={full ? `${m.otherReviewersFull} ${m.otherReviewersHelp}` : m.otherReviewersHelp}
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
                      ref={ref(r.id, "up")}
                      aria-label={m.moveReviewerUp.replace("{name}", r.initials)}
                      onClick={() => moveTo(i, "up")}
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
                      ref={ref(r.id, "down")}
                      aria-label={m.moveReviewerDown.replace("{name}", r.initials)}
                      onClick={() => moveTo(i, "down")}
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
      <p role="status" aria-live="polite" className="sr-only" data-testid="other-reviewers-moved">
        {announcement}
      </p>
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
