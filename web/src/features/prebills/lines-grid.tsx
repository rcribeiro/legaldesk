import { useVirtualizer } from "@tanstack/react-virtual";
import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";

import { useApiClient } from "@/api/http";
import { useDataRegion } from "@/components/list/data-page-context";
import { DataFooter } from "@/components/list/data-page";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { formatDuration } from "@/features/time-entries/duration";
import { SINGLE_KEY_PREFERENCE } from "@/help/types";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";

import {
  convertedValue,
  correctionOf,
  instalmentOf,
  LINES_PAGE,
  minimumOf,
  pageQuery,
  pagesToKeep,
  reviewStates,
  type PrebillLine,
  type PrebillLinePage,
} from "./api";
import { editMessages, type EditMessages } from "./edit-messages";
import { LineEditDialog, type DialogAction } from "./line-edit-dialog";
import {
  billingReview,
  parseMinutes,
  keptFields,
  MAX_SELECTION,
  refusals,
  replaceLines,
  reviewBody,
  sectionWhyNot,
  whyNot,
  type EditContext,
  type EditValue,
  type LineEditAction,
  type ReviewEditResult,
  type WhyNot,
} from "./line-edits";
import { CorrectionMemory } from "./correction-memory";
import { prebillMessages, type PrebillMessages } from "./messages";

const ROW_HEIGHT = 56;
/** The column header row's height, sticky on top of the rows when the page's region scrolls them. */
const HEADER_HEIGHT = 34;

/** What the grid needs to edit lines (docs/specs/prebill-review.md §3.4, §3.15); without it the grid is read-only. */
export type GridEditing = {
  matterId: string;
  /** The section's `content_version` as the page read it; the grid keeps the one each save answers. */
  contentVersion: number;
  ctx: EditContext;
  /** The section's gross before a save, for the confirmation ("caso: 12.340,00 → 12.100,00"). */
  feesGross: number | null;
  /**
   * After a save: the page reads the section and the Pre-bill again, and patches the navigator with the touched sections' totals
   * and states from the answer (none after a stale refusal: then it reads the navigator again).
   */
  onEdited: (sections?: ReviewEditResult["sections"]) => void;
};

/**
 * One section's lines, virtualized (docs/specs/prebill-review.md §3.15): about 40 rows in the DOM, keyset pages of 100 fetched
 * as the User scrolls, at most 5 pages kept (the ones nearest the view; the others are fetched again on return). A page's
 * cursor is the page before it's `next`; a jump down the scrollbar asks for the page in view by its place in the section (the
 * server seeks the line ordinal, never OFFSET).
 * <p>
 * With `editing`, the lines are reviewed in place (§3.4, plan step 8): a checkbox per row and the loaded page, a toolbar acting on the
 * checked lines (or the focused one), the Billable Time and the Narrative edited in their cells, a dialog for the other fields, and
 * the keyboard (↑/↓, Space, Enter, Shift+Enter, R, N, Esc, ?). Every save sends the section's version and an `Idempotency-Key`,
 * replaces the saved lines in place, and confirms or explains each refusal; a section changed by someone else (409 `stale`) reloads.
 */
export function LinesGrid({
  prebillId,
  position,
  total,
  currency,
  amounts,
  label,
  hours,
  editing,
}: {
  prebillId: string;
  /** The section's position: its lines are one range of the index. */
  position: number;
  /** Every line of the section, non-billable ones included. */
  total: number;
  currency: string;
  amounts: boolean;
  label: string;
  hours: (minutes: number) => string;
  editing?: GridEditing;
}) {
  const api = useApiClient();
  const preferences = usePreferences();
  const { m, format, date, money, rate } = useI18n(prebillMessages);
  const { m: e } = useI18n(editMessages);
  const { count } = useI18n(listMessages);
  const scroller = useRef<HTMLDivElement>(null);
  const [pages, setPages] = useState<ReadonlyMap<number, PrebillLine[]>>(new Map());
  const [cursors, setCursors] = useState<ReadonlyMap<number, string>>(new Map());
  const [error, setError] = useState(false);
  const loading = useRef(new Set<number>());
  const [selected, setSelected] = useState<ReadonlyMap<string, PrebillLine>>(new Map());
  const [focus, setFocus] = useState(0);
  const [anchor, setAnchor] = useState<number | null>(null);
  const [cell, setCell] = useState<{ id: string; field: "minutes" | "narrative"; text: string } | null>(null);
  const [dialog, setDialog] = useState<DialogAction | null>(null);
  const [message, setMessage] = useState<{ text: string; error: boolean; reload?: boolean } | null>(null);
  const [busy, setBusy] = useState(false);
  const [help, setHelp] = useState(false);
  const { confirm, dialog: confirmDialog } = useConfirm();
  const [version, setVersion] = useState(editing?.contentVersion ?? 0);
  const [readVersion, setReadVersion] = useState(editing?.contentVersion ?? 0);
  if (editing && editing.contentVersion !== readVersion) {
    // The page read the section again: its version is the one to send from now on.
    setReadVersion(editing.contentVersion);
    setVersion(editing.contentVersion);
  }

  // On a data page the page's region scrolls the grid with what is above it (one scroll level): the rows start `margin` px into it,
  // and the sticky header covers the first HEADER_HEIGHT px of the view. Elsewhere the rows scroll in their own box.
  const region = useDataRegion();
  const [margin, setMargin] = useState(0);
  // The bulk-action toolbar sticks on top of the region with the column header under it, so the actions stay at hand while the
  // lines scroll (owner review, 2026-12-03); its height moves the header down and keeps a focused line from hiding under them.
  const toolbar = useRef<HTMLDivElement>(null);
  const [toolbarHeight, setToolbarHeight] = useState(0);
  const editable = editing !== undefined;
  useLayoutEffect(() => {
    const element = toolbar.current;
    if (!region || !element) return;
    const measure = () => setToolbarHeight((h) => (Math.abs(h - element.offsetHeight) < 1 ? h : element.offsetHeight));
    const resize = new ResizeObserver(measure);
    resize.observe(element);
    measure();
    return () => resize.disconnect();
  }, [region, editable]);
  useLayoutEffect(() => {
    if (!region) return;
    const measure = () => {
      const rows = scroller.current;
      if (!rows) return;
      const top = rows.getBoundingClientRect().top - region.getBoundingClientRect().top + region.scrollTop;
      setMargin((m) => (Math.abs(m - top) < 1 ? m : top));
    };
    // What is above the rows (the review panel, the totals, a message) can change height: measure again when it does.
    const resize = new ResizeObserver(measure);
    const watch = () => {
      resize.disconnect();
      for (const child of Array.from(region.children)) resize.observe(child);
      measure();
    };
    const children = new MutationObserver(watch);
    children.observe(region, { childList: true });
    watch();
    return () => {
      resize.disconnect();
      children.disconnect();
    };
  }, [region]);
  // The grid is never memoized, so the virtualizer's unstable functions are fine here (React Compiler's warning is about memoizing).
  // eslint-disable-next-line react-hooks/incompatible-library
  const virtualizer = useVirtualizer({
    count: total,
    getScrollElement: () => region ?? scroller.current,
    estimateSize: () => ROW_HEIGHT,
    overscan: 10,
    scrollMargin: region ? margin : 0,
    scrollPaddingStart: region ? toolbarHeight + HEADER_HEIGHT : 0,
  });
  const offset = region ? margin : 0;
  // Until the page is scrolled down to the rows, the footer gives the section's count, not a position.
  // Read from the region itself (each scroll renders the grid again): the virtualizer's own size lags on a short section.
  const rowsInView = !region || region.scrollTop + region.clientHeight > offset + HEADER_HEIGHT;
  const items = virtualizer.getVirtualItems();
  const first = Math.floor((items[0]?.index ?? 0) / LINES_PAGE);
  const last = Math.floor((items.at(-1)?.index ?? 0) / LINES_PAGE);

  useEffect(() => {
    if (error || total === 0) return;
    for (let target = first; target <= last; target++) {
      if (pages.has(target)) continue;
      // The page in view, straight away: by its cursor when the page before was read, else by its place in the section (a jump
      // down the scrollbar never walks the pages in between).
      const page = target;
      if (loading.current.has(page)) return;
      loading.current.add(page);
      void api
        .get<PrebillLinePage>(
          `/api/prebills/${prebillId}/lines?matterPosition=${position}&pageSize=${LINES_PAGE}${pageQuery(page, cursors)}`,
        )
        .then((r) => {
          loading.current.delete(page);
          if (!r.ok) {
            setError(true);
            return;
          }
          if (r.data.next) setCursors((c) => new Map(c).set(page + 1, r.data.next!));
          setPages((p) => {
            const keep = pagesToKeep([...p.keys(), page], first);
            return new Map(keep.map((k) => [k, k === page ? r.data.items : p.get(k)!]));
          });
        });
      return; // one request at a time: the next effect run asks for what is still missing
    }
  }, [api, prebillId, position, total, first, last, pages, cursors, error]);

  const lineAt = (index: number) => pages.get(Math.floor(index / LINES_PAGE))?.[index % LINES_PAGE];
  const focused = lineAt(focus);
  const targets = selected.size > 0 ? [...selected.values()] : focused ? [focused] : [];
  const sectionWhy = editing ? sectionWhyNot(editing.ctx) : null;

  function reasonOf(why: WhyNot | null): string | undefined {
    return why ? e[`why.${why}`] : undefined;
  }

  function refusalText(code: string, fallback: string): string {
    const known: Record<string, WhyNot> = {
      "entry-billing-reviewed": "reviewed",
      "activity-zeroes-time": "zeroes-time",
      "section-concluded": "section-concluded",
      "not-section-reviewer": "not-reviewer",
      "already-original": "not-edited",
      "review-edit-not-permitted": "no-permission",
    };
    if (known[code]) return e[`why.${known[code]}`];
    const key = `refusal.${code}` as keyof EditMessages;
    return key in e ? e[key] : fallback;
  }

  function reload() {
    loading.current.clear();
    setPages(new Map());
    setCursors(new Map());
    setSelected(new Map());
  }

  /** Sends one act; true when the dialog that asked for it may close. */
  async function act(
    action: LineEditAction,
    lines: readonly PrebillLine[],
    value: EditValue,
    label: string,
  ): Promise<boolean> {
    if (!editing || busy || lines.length === 0) return false;
    setBusy(true);
    const r = await api.post<ReviewEditResult>(
      `/api/prebills/${prebillId}/review`,
      reviewBody(action, lines, editing.matterId, version, value),
      { "Idempotency-Key": crypto.randomUUID() },
    );
    setBusy(false);
    if (!r.ok) {
      if (r.code === "stale") {
        setMessage({ text: e.stale, error: true });
        reload();
        editing.onEdited();
        return true;
      }
      const text =
        r.code === "busy"
          ? e.busy
          : r.code === "prebill-not-in-review"
            ? e.notInReview
            : r.problems[0]?.code
              ? refusalText(r.problems[0].code, r.problems[0].message)
              : r.status === 403
                ? e["why.no-permission"]
                : e.failed;
      setMessage({ text, error: true });
      return r.status !== 422;
    }
    const result = r.data;
    setPages((p) => replaceLines(p, result.lines));
    setSelected((s) =>
      s.size === 0 ? s : new Map([...s].map(([id, l]) => [id, result.lines.find((x) => x.id === id) ?? l])),
    );
    const section = result.sections[0];
    if (section) setVersion(section.contentVersion);
    const parts: string[] = [];
    if (result.done > 0) {
      const after = section?.feesGross ?? null;
      parts.push(
        amounts && editing.feesGross !== null && after !== null && after !== editing.feesGross
          ? format(e.savedAmount, {
              action: label,
              n: String(result.done),
              before: money(editing.feesGross, currency),
              after: money(after, currency),
            })
          : format(e.saved, { action: label, n: String(result.done) }),
      );
      if (section?.spreadPending) parts.push(e.recalculating);
    }
    const kept = keptFields(result.results);
    if (kept.lines > 0) {
      const names = kept.fields.map((f) => {
        const key = `field.${f}` as keyof EditMessages;
        return key in e ? e[key] : f;
      });
      parts.push(format(e.kept, { n: String(kept.lines), fields: names.join(", ") }));
    }
    for (const refused of refusals(result.results)) {
      parts.push(format(e.refused, { n: String(refused.count), reason: refusalText(refused.code, refused.message) }));
    }
    setMessage({ text: parts.join(" "), error: result.done === 0 });
    if (result.done > 0) editing.onEdited(result.sections);
    return result.done > 0;
  }

  const labelOf = (action: LineEditAction) => e[`action.${action}` as keyof EditMessages];

  function run(action: LineEditAction, lines: readonly PrebillLine[], value: EditValue = {}, label = labelOf(action)) {
    if (!editing) return;
    const why = whyNot(action, lines, editing.ctx);
    if (why) {
      setMessage({ text: e[`why.${why}`], error: true });
      return;
    }
    void act(action, lines, value, label);
  }

  /** A keyboard act on more than this many lines asks first, with the count (R and N act at once on fewer). */
  const CONFIRM_ABOVE = 50;

  async function confirmed(lines: readonly PrebillLine[], label: string): Promise<boolean> {
    if (lines.length <= CONFIRM_ABOVE) return true;
    return confirm({
      title: format(e.confirmManyTitle, { action: label, n: String(lines.length) }),
      description: e.confirmManyBody,
      confirmLabel: e.confirm,
    });
  }

  async function toggleReviewed(lines: readonly PrebillLine[]) {
    const reviewed = lines.length > 0 && lines.every((l) => billingReview(l) === "Reviewed");
    const action = reviewed ? "undo-review" : "mark-reviewed";
    if (await confirmed(lines, labelOf(action))) run(action, lines);
  }

  async function toggleBillable(lines: readonly PrebillLine[]) {
    const off = lines.length > 0 && lines.every((l) => l.state === "NonBillable");
    const label = e[off ? "action.set-billable.true" : "action.set-billable.false"];
    if (await confirmed(lines, label)) run("set-billable", lines, { billable: off }, label);
  }

  function openDialog(action: DialogAction) {
    if (!editing) return;
    const why = whyNot(action, targets, editing.ctx);
    if (why) {
      setMessage({ text: e[`why.${why}`], error: true });
      return;
    }
    setDialog(action);
  }

  function startCell(line: PrebillLine, field: "minutes" | "narrative") {
    if (!editing) return;
    const why = whyNot(field === "minutes" ? "set-billable-time" : "edit-narrative", [line], editing.ctx);
    if (why) {
      setMessage({ text: e[`why.${why}`], error: true });
      return;
    }
    setCell({
      id: line.id,
      field,
      text: field === "minutes" ? formatDuration(line.minutes ?? 0) : (line.narrative ?? ""),
    });
  }

  async function saveCell(line: PrebillLine) {
    if (!cell) return;
    if (cell.field === "minutes") {
      const minutes = parseMinutes(cell.text);
      if (minutes === null) {
        setMessage({ text: e["refusal.out-of-range"], error: true });
        return;
      }
      if (
        minutes !== line.minutes &&
        !(await act("set-billable-time", [line], { minutes }, labelOf("set-billable-time")))
      )
        return;
    } else {
      const text = cell.text.trim();
      if (text === "") {
        setMessage({ text: e["refusal.blank"], error: true });
        return;
      }
      if (
        text !== line.narrative &&
        !(await act("edit-narrative", [line], { narrative: text }, labelOf("edit-narrative")))
      )
        return;
    }
    setCell(null);
    scroller.current?.focus();
  }

  function moveFocus(to: number, extend: boolean) {
    const next = Math.max(0, Math.min(total - 1, to));
    setFocus(next);
    virtualizer.scrollToIndex(next);
    if (extend) {
      const from = anchor ?? focus;
      setAnchor(from);
      const range = new Map<string, PrebillLine>();
      for (let i = Math.min(from, next); i <= Math.max(from, next); i++) {
        const l = lineAt(i);
        if (l) range.set(l.id, l);
      }
      choose(range);
    } else setAnchor(null);
  }

  /** The selection, at most MAX_SELECTION lines (the API's limit per act); beyond it, the User is told why. */
  function choose(next: Map<string, PrebillLine>) {
    if (next.size > MAX_SELECTION) {
      setMessage({ text: e.selectionCap, error: true });
      setSelected(new Map([...next].slice(0, MAX_SELECTION)));
      return;
    }
    setSelected(next);
  }

  function toggleSelected(line: PrebillLine) {
    const copy = new Map(selected);
    if (copy.has(line.id)) copy.delete(line.id);
    else copy.set(line.id, line);
    choose(copy);
  }

  const singleKeys = preferences.values[SINGLE_KEY_PREFERENCE] !== "off";
  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (cell || dialog || event.target !== scroller.current) return; // a cell or a dialog takes its own keys
    // Ctrl/Alt/Meta chords belong to the workspace (Ctrl+Enter concludes, Alt+↓ opens the next Matter), never to the grid.
    if (event.ctrlKey || event.metaKey || event.altKey) return;
    const key = event.key;
    if (key === "ArrowDown" || key === "ArrowUp") {
      event.preventDefault();
      moveFocus(focus + (key === "ArrowDown" ? 1 : -1), event.shiftKey);
    } else if (key === "?" && singleKeys) {
      setHelp((h) => !h);
    } else if (key === "Escape") {
      setSelected(new Map());
      setHelp(false);
    } else if (!editing || !focused) {
      return;
    } else if (key === " ") {
      event.preventDefault();
      toggleSelected(focused);
    } else if (key === "Enter") {
      event.preventDefault();
      startCell(focused, event.shiftKey ? "narrative" : "minutes");
    } else if (!singleKeys) {
      return; // one-key shortcuts off (the User Preference, §13.1): the buttons still do it
    } else if (key === "r" || key === "R") {
      void toggleReviewed(targets);
    } else if (key === "n" || key === "N") {
      void toggleBillable(targets);
    }
  }

  if (total === 0) return <p className="text-sm text-muted-foreground">{m.linesEmpty}</p>;
  if (error) {
    return (
      <p role="alert" className="flex flex-wrap items-center gap-2 text-sm text-destructive">
        {m.linesError}
        <Button
          variant="outline"
          size="sm"
          onClick={() => {
            loading.current.clear();
            setError(false);
          }}
        >
          <Icon name="refresh" size="sm" /> {m.retry}
        </Button>
      </p>
    );
  }

  const columns = [
    editing ? "2rem" : null,
    "6rem",
    "minmax(12rem,2fr)",
    "minmax(8rem,1fr)",
    "6rem",
    amounts ? "7rem" : null,
    amounts ? "7rem" : null,
    "minmax(8rem,1fr)",
  ]
    .filter(Boolean)
    .join(" ");
  const template = { gridTemplateColumns: columns };
  const loaded = [...pages.values()].flat();
  const allChecked = loaded.length > 0 && loaded.every((l) => selected.has(l.id));
  const toolbarAction = (action: LineEditAction, label: string, icon: string, onClick: () => void, testId: string) => {
    const why = editing ? (busy ? undefined : reasonOf(whyNot(action, targets, editing.ctx))) : undefined;
    return (
      <Button
        variant="outline"
        size="sm"
        disabled={busy || why !== undefined}
        title={why}
        aria-description={why}
        onClick={onClick}
        data-testid={testId}
      >
        <Icon name={icon} size="sm" /> {label}
      </Button>
    );
  };
  return (
    <div className="flex flex-col gap-2">
      {confirmDialog}
      {editing && (
        <div
          ref={toolbar}
          className={`flex flex-col gap-2 ${region ? "sticky top-0 z-20 bg-background pb-2" : ""}`}
          data-tour="lines-toolbar"
        >
          {sectionWhy ? (
            <p className="text-xs text-muted-foreground" data-testid="lines-read-only">
              {format(e.readOnly, { why: e[`why.${sectionWhy}`] })}
            </p>
          ) : (
            <div role="toolbar" aria-label={e.toolbar} className="flex flex-wrap items-center gap-2">
              <span className="text-xs text-muted-foreground" data-testid="lines-selected">
                {selected.size > 0 ? format(e.selected, { n: String(selected.size) }) : e.focusedLine}
              </span>
              {toolbarAction(
                "mark-reviewed",
                e["action.mark-reviewed"],
                "task_alt",
                () => void toggleReviewed(targets),
                "line-mark-reviewed",
              )}
              {toolbarAction(
                "set-billable-time",
                e["action.zero"],
                "timer_off",
                () => run("set-billable-time", targets, { minutes: 0 }, e["action.zero"]),
                "line-zero",
              )}
              {toolbarAction(
                "set-billable",
                targets.length > 0 && targets.every((l) => l.state === "NonBillable")
                  ? e["action.set-billable.true"]
                  : e["action.set-billable.false"],
                "money_off",
                () => void toggleBillable(targets),
                "line-billable",
              )}
              <span data-tour="lines-more">
                <DropdownMenu>
                  <DropdownMenuTrigger asChild>
                    <Button variant="outline" size="sm" disabled={busy} data-testid="line-more">
                      <Icon name="more_horiz" size="sm" /> {e.more}
                    </Button>
                  </DropdownMenuTrigger>
                  <DropdownMenuContent>
                    {(
                      [
                        "set-billable-time",
                        "edit-narrative",
                        "set-productive-time",
                        "set-day",
                        "set-activity-type",
                        "set-billed-as",
                      ] as const
                    ).map((action) => {
                      const why = reasonOf(whyNot(action, targets, editing.ctx));
                      return (
                        <DropdownMenuItem
                          key={action}
                          disabled={why !== undefined}
                          reason={why}
                          onSelect={() => openDialog(action)}
                          data-testid={`line-${action}`}
                        >
                          {labelOf(action)}
                        </DropdownMenuItem>
                      );
                    })}
                    <DropdownMenuItem
                      disabled={whyNot("undo-review", targets, editing.ctx) !== null}
                      reason={reasonOf(whyNot("undo-review", targets, editing.ctx))}
                      onSelect={() => run("undo-review", targets)}
                      data-testid="line-undo-review"
                    >
                      {labelOf("undo-review")}
                    </DropdownMenuItem>
                    <DropdownMenuItem
                      disabled={whyNot("restore-original", targets, editing.ctx) !== null}
                      reason={reasonOf(whyNot("restore-original", targets, editing.ctx))}
                      onSelect={() => run("restore-original", targets)}
                      data-testid="line-restore-original"
                    >
                      {labelOf("restore-original")}
                    </DropdownMenuItem>
                  </DropdownMenuContent>
                </DropdownMenu>
              </span>
              {selected.size > 0 && (
                <Button variant="ghost" size="sm" onClick={() => setSelected(new Map())}>
                  {e.clearSelection}
                </Button>
              )}
              <Button
                variant="ghost"
                size="sm"
                aria-expanded={help}
                aria-controls="lines-shortcuts"
                onClick={() => setHelp((h) => !h)}
                data-tour="lines-shortcuts"
              >
                <Icon name="keyboard" size="sm" /> {e.shortcuts}
              </Button>
            </div>
          )}
          {message && (
            <div role="status" data-testid="lines-message">
              <Banner error={message.error}>{message.text}</Banner>
            </div>
          )}
          {help && (
            <ul
              id="lines-shortcuts"
              className="list-disc pl-6 text-xs text-muted-foreground"
              data-testid="lines-shortcuts"
            >
              {(["move", "select", "time", "narrative", "reviewed", "billable", "cancel", "help"] as const).map((k) => (
                <li key={k}>{e[`shortcut.${k}`]}</li>
              ))}
            </ul>
          )}
        </div>
      )}
      <p className="text-xs text-muted-foreground">{editing && !sectionWhy ? e.editHint : m.gridHelp}</p>
      <div
        role="table"
        aria-label={label}
        aria-rowcount={total + 1}
        className="rounded-sm border text-sm"
        data-testid="prebill-lines"
      >
        <div
          role="rowgroup"
          className={region ? "sticky z-10" : undefined}
          style={region ? { top: toolbarHeight } : undefined}
        >
          <div
            role="row"
            aria-rowindex={1}
            className="grid gap-2 border-b bg-muted px-3 py-2 text-xs font-semibold"
            style={template}
          >
            {editing && (
              <span role="columnheader">
                <Checkbox
                  aria-label={e.selectPage}
                  checked={allChecked}
                  disabled={!!sectionWhy}
                  onChange={() =>
                    choose(
                      allChecked ? new Map() : new Map(loaded.filter((l) => l.kind === "Time").map((l) => [l.id, l])),
                    )
                  }
                />
              </span>
            )}
            <span role="columnheader">{m.lineDay}</span>
            <span role="columnheader">{m.lineItem}</span>
            <span role="columnheader">{m.lineProfessional}</span>
            <span role="columnheader" className="text-right">
              {m.lineTime}
            </span>
            {amounts && (
              <span role="columnheader" className="text-right">
                {m.lineRate}
              </span>
            )}
            {amounts && (
              <span role="columnheader" className="text-right">
                {m.lineValue}
              </span>
            )}
            <span role="columnheader">{m.lineReview}</span>
          </div>
        </div>
        <div
          ref={scroller}
          role="rowgroup"
          className={`${region ? "" : "h-[60vh] min-h-64 overflow-auto"} focus-visible:outline-2 focus-visible:outline-ring`}
          tabIndex={0}
          onKeyDown={onKeyDown}
          aria-activedescendant={focused ? `line-${focused.id}` : undefined}
          data-tour="lines-keyboard"
        >
          <div className="relative w-full" style={{ height: virtualizer.getTotalSize() }}>
            {items.map((item) => {
              const line = lineAt(item.index);
              const isFocused = editing !== undefined && item.index === focus;
              return (
                <div
                  key={item.key}
                  id={line ? `line-${line.id}` : undefined}
                  role="row"
                  aria-rowindex={item.index + 2}
                  aria-selected={line && editing ? selected.has(line.id) : undefined}
                  data-testid={line ? "prebill-line" : undefined}
                  data-state={line?.state}
                  onClick={() => editing && setFocus(item.index)}
                  className={`absolute left-0 grid w-full items-start gap-2 border-b px-3 py-1.5 ${isFocused ? "bg-secondary" : ""} ${line?.state === "NonBillable" ? "text-muted-foreground" : ""}`}
                  style={{ ...template, height: ROW_HEIGHT, transform: `translateY(${item.start - offset}px)` }}
                >
                  {line ? (
                    <>
                      {editing && (
                        <span role="cell">
                          <Checkbox
                            aria-label={format(e.selectLine, { day: date(line.day) })}
                            checked={selected.has(line.id)}
                            disabled={!!sectionWhy || line.kind !== "Time"}
                            onChange={() => toggleSelected(line)}
                            data-testid="line-select"
                          />
                        </span>
                      )}
                      <LineCells
                        line={line}
                        m={m}
                        e={e}
                        format={format}
                        date={date}
                        money={money}
                        rate={rate}
                        hours={hours}
                        amounts={amounts}
                        currency={currency}
                        editable={editing !== undefined && !sectionWhy && line.kind === "Time"}
                        cell={cell?.id === line.id ? cell : null}
                        onStart={(field) => startCell(line, field)}
                        onChange={(text) => setCell((c) => (c ? { ...c, text } : c))}
                        onSave={() => void saveCell(line)}
                        onCancel={() => {
                          setCell(null);
                          scroller.current?.focus();
                        }}
                      />
                    </>
                  ) : (
                    <span
                      role="cell"
                      aria-busy="true"
                      className="col-span-full mt-2 block h-3 animate-pulse rounded-xs bg-muted"
                    >
                      <span className="sr-only">{m.loadingLines}</span>
                    </span>
                  )}
                </div>
              );
            })}
          </div>
        </div>
      </div>
      {/* Where the view is in the section, always on screen in the page's footer. */}
      {total > 0 && (
        <DataFooter>
          <p className="text-xs text-muted-foreground tabular-nums" data-testid="pager-position" aria-live="off">
            {rowsInView
              ? format(m.linesRange, {
                  from: count(Math.min(total, (virtualizer.range?.startIndex ?? 0) + 1)),
                  to: count(Math.min(total, (virtualizer.range?.endIndex ?? 0) + 1)),
                  total: count(total),
                })
              : format(m.linesCount, { count: count(total) })}
          </p>
        </DataFooter>
      )}
      {dialog && editing && (
        <LineEditDialog
          action={dialog}
          lines={targets}
          onClose={() => setDialog(null)}
          onSubmit={(value) => act(dialog, targets, value, labelOf(dialog))}
        />
      )}
      {message?.reload && (
        <Button variant="outline" size="sm" onClick={reload}>
          {e.reload}
        </Button>
      )}
    </div>
  );
}

function LineCells({
  line,
  m,
  e,
  format,
  date,
  money,
  rate,
  hours,
  amounts,
  currency,
  editable,
  cell,
  onStart,
  onChange,
  onSave,
  onCancel,
}: {
  line: PrebillLine;
  m: PrebillMessages;
  e: EditMessages;
  format: (text: string, values: Record<string, string>) => string;
  date: (iso: string) => string;
  money: (value: number, currency: string) => string;
  rate: (value: number) => string;
  hours: (minutes: number) => string;
  amounts: boolean;
  currency: string;
  editable: boolean;
  cell: { field: "minutes" | "narrative"; text: string } | null;
  onStart: (field: "minutes" | "narrative") => void;
  onChange: (text: string) => void;
  onSave: () => void;
  onCancel: () => void;
}) {
  const review = reviewStates(line.reviewState);
  const lineCurrency = line.rateCurrency ?? currency;
  const struck = line.state === "NonBillable" ? "line-through" : "";
  const keys = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Enter") {
      event.preventDefault();
      onSave();
    } else if (event.key === "Escape") {
      event.preventDefault();
      onCancel();
    }
  };
  const original =
    line.edited && line.originalMinutes !== undefined
      ? line.originalValue !== null && amounts
        ? format(e.originalHint, {
            minutes: line.originalMinutes === null ? e.followsWorked : hours(line.originalMinutes),
            value: money(line.originalValue, lineCurrency),
          })
        : format(e.originalHintNoValue, {
            minutes: line.originalMinutes === null ? e.followsWorked : hours(line.originalMinutes),
          })
      : undefined;
  const correction = amounts ? correctionOf(line.instalment) : null;
  return (
    <>
      <span role="cell" className={`tabular-nums ${struck}`}>
        {date(line.day)}
      </span>
      <span role="cell" className="min-w-0">
        <span className={`block truncate ${struck}`}>
          {kindLabel(line, m, format, date)}
          {line.activityType && <span className="text-xs text-muted-foreground"> · {line.activityType}</span>}
        </span>
        {cell?.field === "narrative" ? (
          <Input
            aria-label={format(e.editNarrativeLabel, { day: date(line.day) })}
            className="h-7 text-xs"
            value={cell.text}
            maxLength={4000}
            autoFocus
            onChange={(ev) => onChange(ev.target.value)}
            onKeyDown={keys}
            onBlur={onCancel}
          />
        ) : editable ? (
          <button
            type="button"
            className={`block w-full truncate text-left text-xs text-muted-foreground hover:underline ${struck}`}
            title={line.narrative ?? undefined}
            onClick={() => onStart("narrative")}
            data-testid="line-narrative"
          >
            {line.narrative || "—"}
          </button>
        ) : (
          line.narrative && (
            <span className={`block truncate text-xs text-muted-foreground ${struck}`} title={line.narrative}>
              {line.narrative}
            </span>
          )
        )}
        {correction && <CorrectionMemory correction={correction} currency={correction.currency ?? lineCurrency} />}
      </span>
      <span role="cell" className={`truncate ${struck}`}>
        {line.billedAs ?? "—"}
      </span>
      <span role="cell" className="text-right tabular-nums">
        {cell?.field === "minutes" ? (
          <Input
            aria-label={format(e.editMinutesLabel, { day: date(line.day) })}
            className="h-7 text-right text-xs"
            value={cell.text}
            autoFocus
            inputMode="decimal"
            onChange={(ev) => onChange(ev.target.value)}
            onKeyDown={keys}
            onBlur={onCancel}
          />
        ) : editable ? (
          <button
            type="button"
            className={`w-full text-right hover:underline ${struck}`}
            onClick={() => onStart("minutes")}
            title={original}
            data-testid="line-minutes"
          >
            {line.minutes === null ? "—" : hours(line.minutes)}
          </button>
        ) : (
          <span className={struck}>{line.minutes === null ? "—" : hours(line.minutes)}</span>
        )}
        {line.workedMinutes !== null && line.workedMinutes !== line.minutes && (
          <span className="block text-xs text-muted-foreground">
            {format(e.worked, { time: hours(line.workedMinutes) })}
          </span>
        )}
      </span>
      {amounts && (
        <span role="cell" className={`text-right tabular-nums ${struck}`}>
          {line.rate === null ? "—" : money(line.rate, lineCurrency)}
        </span>
      )}
      {amounts && (
        <span role="cell" className={`text-right tabular-nums ${struck}`} title={original}>
          {line.value === null ? "—" : money(line.value, lineCurrency)}
          {line.value !== null && line.factor !== 1 && lineCurrency !== currency && (
            <span className="block text-xs text-muted-foreground" data-testid="prebill-line-converted">
              {format(m.lineConverted, {
                rate: rate(line.factor),
                amount: money(convertedValue(line.value, line.factor), currency),
              })}
            </span>
          )}
        </span>
      )}
      <span role="cell" className="flex flex-wrap gap-1">
        {review.approval && (
          <Badge tone={review.approval === "Approved" ? "success" : "warning"}>
            {reviewLabel(m, "approval", review.approval)}
          </Badge>
        )}
        {review.billingReview && (
          <Badge tone={review.billingReview === "Reviewed" ? "success" : "warning"}>
            {reviewLabel(m, "billingReview", review.billingReview)}
          </Badge>
        )}
        {line.state === "NonBillable" && <Badge tone="neutral">{e.nonBillable}</Badge>}
        {line.edited && (
          <Badge tone="neutral" title={original} data-testid="line-edited">
            {e.edited}
          </Badge>
        )}
      </span>
    </>
  );
}

/** What a line bills, in words: time, an instalment, a minimum-fee or cap line with its period. */
function kindLabel(
  line: PrebillLine,
  m: PrebillMessages,
  format: (text: string, values: Record<string, string>) => string,
  date: (iso: string) => string,
): string {
  const period = (value: string | null) => {
    const [from, to] = (value ?? "").split("/");
    return from && to ? `${date(from)} – ${date(to)}` : "";
  };
  if (line.kind === "TimeInFixedFee") return m.includedInFixedFee;
  if (line.kind === "ExcessAllowance") {
    const a = minimumOf(line.instalment);
    return format(a?.late ? m.kindExcessLate : m.kindExcessAllowance, { period: period(a?.period ?? null) });
  }
  if (line.kind === "InvoiceCapExcess") return m.kindInvoiceCapExcess;
  if (line.kind === "CarriedBalanceDraw") return m.kindCarriedBalanceDraw;
  if (line.kind === "OverallCapExcess") return m.kindOverallCapExcess;
  if (line.kind === "MinimumAdjustment") {
    const a = minimumOf(line.instalment);
    // Late entries of a billed period: what they add to it. Without amounts the sign isn't known: a plain minimum only ever
    // tops up; the other calculations say "adjustment".
    const label = a?.late
      ? m.kindMinimumLate
      : line.value !== null && line.value < 0
        ? a?.variant === "MinimumDiscount"
          ? m.kindMinimumDiscount
          : m.kindMinimumAdjustment
        : line.value !== null || a?.variant === "Plain"
          ? m.kindMinimumComplement
          : m.kindMinimumAdjustment;
    return format(label, { period: period(a?.period ?? null) });
  }
  if (line.kind === "Instalment") {
    const i = instalmentOf(line.instalment);
    const head = i?.number ? format(m.kindInstalment, { number: String(i.number) }) : m.kindInstalmentNoNumber;
    return i?.description ? `${head} – ${i.description}` : head;
  }
  return m.kindTime;
}

function reviewLabel(m: PrebillMessages, kind: "approval" | "billingReview", value: string): string {
  const key = `${kind}.${value}` as keyof PrebillMessages;
  return key in m ? m[key] : value;
}
