import { useId, useState } from "react";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { GRID_PAGE, pagerOf, parseLineNumber } from "./grid-model";
import { gridMessages } from "./messages";

/**
 * The grid's pager (docs/specs/prebill-review-ux-v2.md §2.5, §9 rule 2): always on screen under the grid, it says which lines are in
 * view, which page of 100 that is (the keyset pages the screen reads), and jumps: ⏮ ‹ › ⏭ and "Ir para a linha". Scrolling stays
 * continuous; the pager is a position and a jump, never the only way forward. Lines are counted from 0 here and shown from 1.
 */
export function GridPager({
  total,
  top,
  bottom,
  focusedLine,
  rangeText,
  onGo,
  tour,
  reach,
}: {
  total: number;
  /** The first and last lines on screen (0-based). */
  top: number;
  bottom: number;
  /** The focused line (0-based), when there is one. */
  focusedLine?: number | null;
  /** The range in the screen's words ("Lançamentos 1–19 de 214"); the grid's default otherwise. */
  rangeText?: (from: string, to: string, total: string) => string;
  /** Go to a line (0-based): the grid scrolls to it and focuses it. */
  onGo: (line: number) => void;
  tour?: string;
  /**
   * Which lines one jump can reach (0-based), and why the others can't: a filtered list is read page after page by cursor, so a jump
   * far past the pages read so far would walk hundreds of requests (prebill-review-ux-v2 §11). Every line when absent.
   */
  reach?: { can: (line: number) => boolean; why: string };
}) {
  const { m, format, count } = useI18n(gridMessages);
  const inputId = useId();
  const [text, setText] = useState("");
  const [invalid, setInvalid] = useState(false);
  const { page, pages } = pagerOf(top, total);
  const from = total === 0 ? 0 : Math.min(total, top + 1);
  const to = Math.min(total, Math.max(from, bottom + 1));
  const range = rangeText
    ? rangeText(count(from), count(to), count(total))
    : format(m.range, { from: count(from), to: count(to), total: count(total) });
  const goPage = (p: number) => onGo(Math.max(0, Math.min(total - 1, (p - 1) * GRID_PAGE)));
  const [far, setFar] = useState(false);
  const invalidText = far ? (reach?.why ?? "") : format(m.goToInvalid, { total: count(total) });
  const lastWhy = reach && total > 0 && !reach.can(total - 1) ? reach.why : undefined;
  return (
    <div
      className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground"
      data-testid="grid-pager"
      data-tour={tour}
    >
      <p className="tabular-nums" data-testid="pager-position" aria-live="off">
        {range}
      </p>
      <div
        className="flex items-center gap-1"
        role="group"
        aria-label={format(m.page, { page: count(page), pages: count(pages) })}
      >
        <Button
          variant="ghost"
          size="sm"
          aria-label={m.first}
          title={m.first}
          disabled={page <= 1}
          onClick={() => goPage(1)}
        >
          <Icon name="first_page" size="sm" />
        </Button>
        <Button
          variant="ghost"
          size="sm"
          aria-label={m.previous}
          title={m.previous}
          disabled={page <= 1}
          onClick={() => goPage(page - 1)}
          data-testid="pager-previous"
        >
          <Icon name="chevron_left" size="sm" />
        </Button>
        <span className="tabular-nums" data-testid="pager-page">
          {format(m.page, { page: count(page), pages: count(pages) })}
        </span>
        <Button
          variant="ghost"
          size="sm"
          aria-label={m.next}
          title={m.next}
          disabled={page >= pages}
          onClick={() => goPage(page + 1)}
          data-testid="pager-next"
        >
          <Icon name="chevron_right" size="sm" />
        </Button>
        <Button
          variant="ghost"
          size="sm"
          aria-label={lastWhy ? `${m.last} (${lastWhy})` : m.last}
          title={lastWhy ?? m.last}
          disabled={page >= pages || lastWhy !== undefined}
          onClick={() => onGo(Math.max(0, total - 1))}
          data-testid="pager-last"
        >
          <Icon name="last_page" size="sm" />
        </Button>
      </div>
      <label htmlFor={inputId} className="flex items-center gap-1" title={invalid ? invalidText : m.goToHelp}>
        {m.goTo}
        <input
          id={inputId}
          inputMode="numeric"
          className="h-6 w-16 rounded-sm border border-input bg-background px-1 text-right text-xs outline-none focus-visible:ring-2 focus-visible:ring-ring aria-invalid:border-destructive"
          value={text}
          aria-invalid={invalid || undefined}
          aria-describedby={invalid ? `${inputId}-error` : undefined}
          disabled={total === 0}
          onChange={(e) => {
            setText(e.target.value);
            setInvalid(false);
            setFar(false);
          }}
          onKeyDown={(e) => {
            if (e.key !== "Enter") return;
            e.preventDefault();
            const line = parseLineNumber(text, total);
            if (line === null) {
              setInvalid(true);
              return;
            }
            if (reach && !reach.can(line - 1)) {
              setInvalid(true);
              setFar(true);
              return;
            }
            setText("");
            onGo(line - 1);
          }}
          data-testid="pager-goto"
        />
      </label>
      {invalid && (
        <span id={`${inputId}-error`} role="alert" className="text-destructive">
          {invalidText}
        </span>
      )}
      {focusedLine !== null && focusedLine !== undefined && total > 0 && (
        <span className="ml-auto tabular-nums" data-testid="pager-focused">
          {format(m.focused, { n: count(focusedLine + 1) })}
        </span>
      )}
    </div>
  );
}
