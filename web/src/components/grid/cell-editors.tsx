import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type ReactNode,
  type RefObject,
} from "react";
import { createPortal } from "react-dom";

import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { commitKey, matchChoices, stepMinutes, type CellChoice, type CellMove } from "./cell-edit";
import { gridMessages } from "./messages";

/**
 * The data grid's cell editors (docs/specs/prebill-review-ux-v2.md §4.1; docs/specs/ux-v2-other-screens.md §0): each fills its cell,
 * saves with Tab / Shift+Tab (next / previous editable cell) or Enter / Shift+Enter (a row down / up), cancels with Esc, and saves
 * where it is when the User clicks away. The screen decides what a commit means; these only collect the text or the choice.
 */
type EditorProps = {
  /** The editor's accessible name ("Tempo revisado de 03/03/2025"). */
  label: string;
  /** The text to start from: the cell's value, or the digit the User typed on the cell (type-to-edit). */
  initial: string;
  onCommit: (text: string, move: CellMove) => void;
  onCancel: () => void;
  /** Help read by screen readers and shown as the tooltip: what may be typed. */
  hint?: string;
  maxLength?: number;
  align?: "end";
  "data-testid"?: string;
};

/** Saves once: a key, then the blur it causes, must not save twice. */
function useOnce() {
  const done = useRef(false);
  return (act: () => void) => {
    if (done.current) return;
    done.current = true;
    act();
  };
}

function editorKeys(
  event: KeyboardEvent<HTMLInputElement>,
  once: (act: () => void) => void,
  text: string,
  { onCommit, onCancel }: Pick<EditorProps, "onCommit" | "onCancel">,
) {
  const move = commitKey(event.key, event.shiftKey);
  if (move) {
    event.preventDefault();
    once(() => onCommit(text, move));
  } else if (event.key === "Escape") {
    event.preventDefault();
    event.stopPropagation();
    once(onCancel);
  }
}

/** A value opened with Enter or F2 is selected, to be replaced; a typed first digit goes on typing after it. */
function focusText(input: HTMLInputElement, initial: string, select = true) {
  if (input.value !== initial) return;
  if (select && initial.length > 1) input.select();
  else input.setSelectionRange(initial.length, initial.length);
}

const EDITOR = "h-full min-h-0 rounded-none border-ring px-1 py-0 text-[length:inherit] shadow-none";

/**
 * One line of text: a Narrative, a day. A long text keeps its single line here; the detail panel holds the long form. `append`: the
 * caret goes to the end instead of selecting the text (a Narrative is usually completed, not replaced).
 */
export function TextCell(props: EditorProps & { inputMode?: "numeric" | "decimal" | "text"; append?: boolean }) {
  const [text, setText] = useState(props.initial);
  const once = useOnce();
  return (
    <Input
      aria-label={props.label}
      aria-description={props.hint}
      title={props.hint}
      className={cn(EDITOR, props.align === "end" && "text-right")}
      value={text}
      maxLength={props.maxLength}
      inputMode={props.inputMode}
      autoFocus
      onFocus={(e) => focusText(e.currentTarget, props.initial, !props.append)}
      onChange={(e) => setText(e.target.value)}
      onKeyDown={(e) => editorKeys(e, once, text, props)}
      onBlur={() => once(() => props.onCommit(text, "stay"))}
      data-testid={props["data-testid"]}
    />
  );
}

/** A day: "15" is that day of the line's month, "15/11" or a whole date (the screen reads it with `parseCellDay`). */
export function DateCell(props: EditorProps) {
  return <TextCell {...props} inputMode="numeric" maxLength={10} />;
}

/**
 * A time typed as the Timesheet reads it ("1,5", "1:30", "90m", "1h30"); ↑ / ↓ step it by the Billing Increment (LegalDesk 12),
 * from what is typed or, when it isn't a time yet, from 0. `parse` and `format` are the screen's (`duration.ts`).
 */
export function TimeCell(
  props: EditorProps & {
    increment: number;
    parse: (text: string) => number | null;
    format: (minutes: number) => string;
  },
) {
  const [text, setText] = useState(props.initial);
  const once = useOnce();
  return (
    <Input
      aria-label={props.label}
      aria-description={props.hint}
      title={props.hint}
      className={cn(EDITOR, "text-right")}
      value={text}
      inputMode="decimal"
      autoFocus
      onFocus={(e) => focusText(e.currentTarget, props.initial)}
      onChange={(e) => setText(e.target.value)}
      onKeyDown={(e) => {
        if ((e.key === "ArrowUp" || e.key === "ArrowDown") && !e.altKey && !e.ctrlKey && !e.metaKey) {
          e.preventDefault();
          setText(props.format(stepMinutes(props.parse(text) ?? 0, props.increment, e.key === "ArrowUp" ? 1 : -1)));
          return;
        }
        editorKeys(e, once, text, props);
      }}
      onBlur={() => once(() => props.onCommit(text, "stay"))}
      data-testid={props["data-testid"]}
    />
  );
}

/**
 * One of a list, in the cell (§4.1): the text typed filters by every word, accents and case ignored, or by the code's start; the
 * current choice carries ✓, each option its hint ("zera o revisado", the Category), a disabled one its reason. ↑ / ↓ move, Enter
 * chooses and goes a row down, Tab chooses and goes to the next cell, Esc and a click away cancel. At most 50 options are drawn.
 */
export function ComboCell({
  label,
  initial,
  choices,
  current,
  onCommit,
  onCancel,
  hint,
  "data-testid": testId,
}: Omit<EditorProps, "onCommit"> & {
  choices: readonly CellChoice[] | null;
  current: string | null;
  onCommit: (id: string, move: CellMove) => void;
}) {
  const { m, format } = useI18n(gridMessages);
  const listId = useId();
  const input = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState(initial);
  const shown = choices ? matchChoices(choices, query) : [];
  const [active, setActive] = useState(() => Math.max(0, query ? 0 : shown.findIndex((c) => c.id === current)));
  const at = Math.min(active, Math.max(0, shown.length - 1));
  const once = useOnce();
  const choose = (choice: CellChoice | undefined, move: CellMove) => {
    if (!choice || choice.disabled) return;
    once(() => onCommit(choice.id, move));
  };

  useEffect(() => {
    document.getElementById(`${listId}-${at}`)?.scrollIntoView({ block: "nearest" });
  }, [listId, at]);

  return (
    <>
      <Input
        ref={input}
        role="combobox"
        aria-label={label}
        aria-description={hint}
        aria-expanded
        aria-controls={listId}
        aria-autocomplete="list"
        aria-activedescendant={shown.length > 0 ? `${listId}-${at}` : undefined}
        className={EDITOR}
        value={query}
        placeholder={m.comboSearch}
        autoFocus
        onChange={(e) => {
          setQuery(e.target.value);
          setActive(0);
        }}
        onKeyDown={(e) => {
          if (e.key === "ArrowDown" || e.key === "ArrowUp") {
            e.preventDefault();
            const step = e.key === "ArrowDown" ? 1 : -1;
            setActive(Math.max(0, Math.min(shown.length - 1, at + step)));
          } else if (e.key === "Escape") {
            e.preventDefault();
            e.stopPropagation();
            once(onCancel);
          } else {
            const move = commitKey(e.key, e.shiftKey);
            if (!move) return;
            e.preventDefault();
            if (shown[at] && !shown[at].disabled) choose(shown[at], move);
          }
        }}
        onBlur={() => once(onCancel)}
        data-testid={testId}
      />
      <CellPopover anchor={input} className="w-72 p-0">
        <ul
          id={listId}
          role="listbox"
          aria-label={label}
          className="max-h-60 overflow-auto py-1 text-xs"
          data-testid="cell-combo-options"
        >
          {choices === null && <li className="px-2 py-1 text-muted-foreground">{m.loadingRow}</li>}
          {choices !== null && shown.length === 0 && (
            <li className="px-2 py-1 text-muted-foreground">{format(m.comboNone, { query })}</li>
          )}
          {shown.map((choice, i) => (
            <li
              key={choice.id}
              id={`${listId}-${i}`}
              role="option"
              aria-selected={i === at}
              aria-disabled={choice.disabled ? true : undefined}
              title={choice.disabled}
              className={cn(
                "flex cursor-pointer items-baseline gap-1.5 px-2 py-1",
                i === at && "bg-secondary",
                choice.disabled && "cursor-not-allowed text-muted-foreground",
              )}
              // Chosen on mouse down, before the input's blur cancels.
              onMouseDown={(e) => {
                e.preventDefault();
                choose(choice, "stay");
              }}
              onMouseEnter={() => setActive(i)}
              data-testid="cell-combo-option"
            >
              <span aria-hidden className="w-3 shrink-0 text-success">
                {choice.id === current ? "✓" : ""}
              </span>
              {choice.code && <b className="shrink-0">{choice.code}</b>}
              <span className="min-w-0 flex-1 truncate">{choice.label}</span>
              {choice.id === current && <span className="sr-only">{m.comboCurrent}</span>}
              {(choice.disabled ?? choice.hint) && (
                <span className="shrink-0 text-[10px] text-muted-foreground">{choice.disabled ?? choice.hint}</span>
              )}
            </li>
          ))}
        </ul>
      </CellPopover>
    </>
  );
}

/**
 * A small panel drawn under a cell, above the grid (the grid clips its cells and scrolls): a combobox's options, a refusal, the
 * justification of a cut, "Desfazer revisão e editar". Fixed to the page and kept under its cell while anything scrolls; above the
 * cell when there is no room below.
 */
export function CellPopover({
  anchor,
  children,
  className,
  role,
  label,
  "data-testid": testId,
}: {
  anchor: RefObject<HTMLElement | null>;
  children: ReactNode;
  className?: string;
  role?: "alert" | "status" | "dialog";
  label?: string;
  "data-testid"?: string;
}) {
  const panel = useRef<HTMLDivElement>(null);
  const [place, setPlace] = useState<{ top: number; left: number; minWidth: number } | null>(null);

  useLayoutEffect(() => {
    let frame = 0;
    const measure = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => {
        const a = anchor.current?.getBoundingClientRect();
        if (!a) return;
        const height = panel.current?.offsetHeight ?? 0;
        const width = panel.current?.offsetWidth ?? 0;
        const below = a.bottom + 2;
        const top = below + height > window.innerHeight && a.top - height - 2 > 0 ? a.top - height - 2 : below;
        const left = Math.max(4, Math.min(a.left, window.innerWidth - width - 4));
        setPlace((p) =>
          p && p.top === top && p.left === left && p.minWidth === a.width ? p : { top, left, minWidth: a.width },
        );
      });
    };
    measure();
    window.addEventListener("scroll", measure, true);
    window.addEventListener("resize", measure);
    const observer = new ResizeObserver(measure);
    if (panel.current) observer.observe(panel.current);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("scroll", measure, true);
      window.removeEventListener("resize", measure);
      observer.disconnect();
    };
  }, [anchor]);

  return createPortal(
    <div
      ref={panel}
      role={role}
      aria-label={label}
      className={cn(
        "bg-popover text-popover-foreground fixed z-50 max-w-[min(26rem,calc(100vw-8px))] rounded-sm border p-2 text-xs shadow-md",
        !place && "invisible",
        className,
      )}
      style={place ? { top: place.top, left: place.left, minWidth: place.minWidth } : { top: 0, left: 0 }}
      // React bubbles a portal's events through its owner: a click or a key here never reaches the grid's cell under it.
      onMouseDown={(e) => e.stopPropagation()}
      onDoubleClick={(e) => e.stopPropagation()}
      data-testid={testId}
    >
      {children}
    </div>,
    document.body,
  );
}

/** The cell's text while its save is in flight: what was typed, in italics, with a small spinner (§4.2). */
export function PendingCell({ text, label }: { text: string; label: string }) {
  return (
    <span className="flex min-w-0 items-center gap-1 italic" aria-busy="true" data-testid="cell-pending">
      <Icon name="sync" size="sm" className="shrink-0 animate-spin text-muted-foreground" />
      <span className="truncate">{text}</span>
      <span className="sr-only">{label}</span>
    </span>
  );
}

/**
 * A note under a cell (§4.2): a refusal in words (`tone="error"`, read out at once), or a question that finishes the edit there (the
 * justification of a cut, "Desfazer revisão e editar"). Render it inside the cell; it anchors itself to the cell's box.
 */
export function CellNote({
  children,
  role,
  tone,
  label,
  "data-testid": testId,
}: {
  children: ReactNode;
  role?: "alert" | "status" | "dialog";
  tone?: "error";
  label?: string;
  "data-testid"?: string;
}) {
  const anchor = useRef<HTMLSpanElement>(null);
  return (
    <>
      <span ref={anchor} aria-hidden className="pointer-events-none absolute inset-0" />
      <CellPopover
        anchor={anchor}
        role={role}
        label={label}
        className={cn("whitespace-normal", tone === "error" && "border-destructive text-destructive")}
        data-testid={testId}
      >
        {children}
      </CellPopover>
    </>
  );
}
