import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { findTarget } from "./find-target";
import { helpMessages } from "./messages";
import type { TourStep } from "./types";

const CARD_WIDTH = 360;

function isEditing(element: Element | null): boolean {
  if (!(element instanceof HTMLElement)) return false;
  return element.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(element.tagName);
}
const GAP = 12;

/**
 * Plays a Guided Tour: highlights each step's anchor and explains it in a small dialog with Back / Next / Done and
 * "Skip tour". Steps whose anchor is not on this screen (e.g. a form not opened yet, a menu item for admins only) are
 * left out. Non-blocking: the page stays usable; Escape skips (unless it was closing something else).
 *
 * A tour that started by itself never takes the focus from a field the User is typing in.
 */
export function TourRunner({
  steps,
  autoStarted = false,
  onClose,
}: {
  steps: TourStep[];
  autoStarted?: boolean;
  onClose: (outcome: "done" | "skipped" | "unplayable") => void;
}) {
  const { m, format, locale } = useI18n(helpMessages);
  // Only the steps whose anchor is on screen. None (a page this User can't use) plays nothing: the help panel disables the
  // tour and auto-start waits for an anchor (playableTour), so this is a last guard, never a tour of empty boxes.
  const [available] = useState(() => steps.filter((s) => findTarget(s.target)));
  const [index, setIndex] = useState(0);
  const [measured, setMeasured] = useState<{ step: TourStep; rect: DOMRect } | null>(null);
  const card = useRef<HTMLDivElement>(null);
  const step = available[index];
  const last = index === available.length - 1;
  const rect = step && measured?.step === step ? measured.rect : null;

  useLayoutEffect(() => {
    if (!step) return;
    const element = findTarget(step.target);
    if (!element) return;
    element.scrollIntoView({ block: "center", inline: "nearest" });
    const update = () => setMeasured({ step, rect: element.getBoundingClientRect() });
    update();
    window.addEventListener("resize", update);
    window.addEventListener("scroll", update, true);
    return () => {
      window.removeEventListener("resize", update);
      window.removeEventListener("scroll", update, true);
    };
  }, [step]);

  useEffect(() => {
    if (index === 0 && autoStarted && isEditing(document.activeElement)) return;
    card.current?.focus({ preventScroll: true });
  }, [index, autoStarted]);

  useEffect(() => {
    // Nothing of the tour on screen: end it without recording it, so it is offered again where it can play.
    if (available.length === 0) onClose("unplayable");
  }, [available, onClose]);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== "Escape" || e.defaultPrevented) return;
      // Only when the tour has the focus, or nothing does: an Escape that closes a menu or a dialog isn't a skip.
      const focused = document.activeElement;
      if (focused && focused !== document.body && !card.current?.contains(focused)) return;
      onClose("skipped");
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);

  if (!step) return null;
  const width = Math.min(CARD_WIDTH, window.innerWidth - 32);
  let position: { top: number; left: number };
  if (rect) {
    const below = window.innerHeight - rect.bottom > 220;
    position = {
      top: below ? rect.bottom + GAP : Math.max(16, rect.top - GAP - 200),
      left: Math.min(Math.max(16, rect.left), window.innerWidth - width - 16),
    };
  } else {
    position = { top: window.innerHeight / 3, left: (window.innerWidth - width) / 2 };
  }

  return createPortal(
    <>
      {rect && (
        <div
          aria-hidden
          className="pointer-events-none fixed z-[60] rounded-sm shadow-[0_0_0_9999px_color-mix(in_srgb,var(--ds-background-backdrop)_45%,transparent)] ring-[3px] ring-ring transition-all motion-reduce:transition-none"
          style={{ top: rect.top - 4, left: rect.left - 4, width: rect.width + 8, height: rect.height + 8 }}
        />
      )}
      <div
        ref={card}
        role="dialog"
        aria-modal="false"
        aria-labelledby="tour-title"
        aria-describedby="tour-body"
        tabIndex={-1}
        data-testid="guided-tour"
        data-anchor={/^\[data-tour='([\w-]+)'\]$/.exec(step.target)?.[1]}
        data-anchored={rect ? "true" : "false"}
        className="fixed z-[61] flex flex-col gap-3 rounded-lg border bg-popover p-4 text-popover-foreground shadow-[var(--ds-elevation-sm)] outline-none"
        style={{ ...position, width }}
      >
        <div className="flex items-start gap-2">
          <h2 id="tour-title" className="mr-auto text-base font-semibold">
            {step.title[locale]}
          </h2>
          <button
            type="button"
            aria-label={m.skip}
            title={m.skip}
            className="rounded-xs text-muted-foreground outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring"
            onClick={() => onClose("skipped")}
          >
            <Icon name="close" />
          </button>
        </div>
        <p id="tour-body" className="text-sm">
          {step.body[locale]}
        </p>
        <div className="flex items-center gap-2">
          <span className="mr-auto text-xs text-muted-foreground" aria-live="polite">
            {format(m.progress, { step: index + 1, total: available.length })}
          </span>
          {index > 0 && (
            <Button variant="outline" onClick={() => setIndex(index - 1)}>
              {m.back}
            </Button>
          )}
          <Button onClick={() => (last ? onClose("done") : setIndex(index + 1))}>{last ? m.done : m.next}</Button>
        </div>
      </div>
    </>,
    document.body,
  );
}
