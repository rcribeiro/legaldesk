import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { Link } from "react-router";

import { useApiClient, type ApiResult } from "@/api/http";
import { nextCell, parseCellDay, typesToEdit, type CellChoice, type CellMove } from "@/components/grid/cell-edit";
import { CellNote, ComboCell, DateCell, PendingCell, TextCell, TimeCell } from "@/components/grid/cell-editors";
import { useCellCommit, type CellOutcome } from "@/components/grid/use-cell-commit";
import { dateOrder, dateText } from "@/components/ui/date-text";
import {
  DataGrid,
  type DataGridHandle,
  type FocusChange,
  type GridColumn,
  type GridSlot,
} from "@/components/grid/data-grid";
import { GroupLayout, type CellFocus } from "@/components/grid/grid-model";
import { GridPager } from "@/components/grid/grid-pager";
import type { SortKey } from "@/components/list/list-query";
import { SortButton } from "@/components/list/sort-filter";
import { ColumnsMenu, DensityMenu } from "@/components/grid/grid-view";
import { useGridView } from "@/components/grid/use-grid-view";
import { gridMessages } from "@/components/grid/messages";
import { DataFooter } from "@/components/list/data-page";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Checkbox, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { SINGLE_KEY_PREFERENCE } from "@/help/types";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";
import { intlLocaleFor } from "@/i18n/locale";
import { cn } from "@/lib/utils";

import {
  changed,
  convertedValue,
  correctionOf,
  instalmentOf,
  LINES_PAGE,
  minimumOf,
  pageQuery,
  reviewStates,
  summaryPath,
  type EditChoices,
  type NavRow,
  type PrebillLine,
  type PrebillLinePage,
} from "./api";
import { changeMessages } from "./change-messages";
import { markChanged, type ChangedColumn } from "./changed-cell";
import { editMessages, type EditMessages } from "./edit-messages";
import { editTotalMessages } from "./edit-total-messages";
import { gridLineMessages, type GridLineMessages } from "./grid-messages";
import { changeIn, originalText, type OriginalFormats, type RestoreField } from "./line-changes";
import { LineChangesMenu } from "./line-changes-menu";
import { LineEditDialog, type DialogAction } from "./line-edit-dialog";
import { SelectionInstructionDialog } from "./selection-instruction-dialog";
import { selectionMessages } from "./selection-messages";
import { selectionSummary, zeroUndoPlan, zeroUndoTargets, type ZeroedLine } from "./selection";
import {
  billingReview,
  CELL_FIELDS,
  holds,
  isCellField,
  changedSince,
  keptFields,
  MAX_SELECTION,
  mayResendStale,
  parseMinutes,
  readTyped,
  refusals,
  replaceLines,
  reviewBody,
  sectionWhyNot,
  valueOfField,
  whyNot,
  undoSteps,
  untilRefused,
  type CellField,
  type EditContext,
  type EditValue,
  type LineEditAction,
  type ReviewEditResult,
  type WhyNot,
} from "./line-edits";
import { nextRead, pagesInView, pagesToKeepNear, pageKey, splitRead, viewRead, type ViewEnds } from "./line-pages";
import { CorrectionMemory } from "./correction-memory";
import { LinePanel } from "./detail-panel";
import { useWidth } from "./use-width";
import { panelMessages } from "./panel-messages";
import { prebillMessages, type PrebillMessages } from "./messages";
import { useGet } from "./use-get";
import { useLinesSummary } from "./use-lines-summary";
import { filterFailure, usesNarrative } from "./line-filter";
import { lineFilterMessages } from "./line-filter-messages";

/** What the grid needs to edit lines (docs/specs/prebill-review.md §3.4, §3.15); without it the grid is read-only. */
export type GridEditing = {
  matterId: string;
  /** The section's `content_version` as the page read it; the grid keeps the one each save answers. */
  contentVersion: number;
  ctx: EditContext;
  /** The section's gross before a save, for the confirmation ("caso: 12.340,00 → 12.100,00"). */
  feesGross: number | null;
  /** The Pre-bill's combobox choices (Activity Types, billed-as Professionals); null while they load. */
  choices: EditChoices | null;
  /** The Tenant's Billing Increment in minutes: what ↑/↓ step a time cell by. */
  increment: number;
  /** The Pre-bill's fee period (yyyy-MM-dd; no start when it bills everything pending): the days the Data calendar offers. */
  period: { from: string | null; to: string };
  /**
   * After a save: the page reads the section and the Pre-bill again, and patches the navigator with the touched sections' totals
   * and states from the answer (none after a stale refusal: then it reads the navigator again).
   */
  onEdited: (sections?: ReviewEditResult["sections"]) => void;
  /**
   * Mais › Editar total das selecionadas… / Editar valor do lançamento… (docs/specs/prebill-review.md §3.5): why not (undefined:
   * allowed) and how to open it; the page owns the dialog and its confirmation.
   */
  editTotal?: {
    why: (scope: "line" | "selection", lines: readonly PrebillLine[]) => string | undefined;
    open: (scope: "line" | "selection", lines: readonly PrebillLine[]) => void;
  };
};

/**
 * The detail panel beside the grid (docs/specs/prebill-review-ux-v2.md §2.4): whether it is open, how to toggle it (the Detalhes button
 * and the `I` key), and the element the grid fills with the focused line's Lançamento tab (null while another tab shows). While it sits
 * beside the grid (`docked`), the grid's columns give way until they fit the width left (`fitColumns`), so it never scrolls sideways.
 */
export type GridPanel = {
  open: boolean;
  /** Beside the grid (not a dialog over it): the columns give way to it. */
  docked: boolean;
  onToggle: () => void;
  host: HTMLElement | null;
  /** Why the User can't write this section's line instructions (undefined: they can). */
  instructionsWhy: string | undefined;
};

/**
 * Which lines the grid shows: one section (its position and its rows, non-billable ones included), or Todos os casos — every line
 * of the navigator's listed sections, a header row before each (§2.1). `everything`: the list is every section of the Pre-bill.
 */
export type GridScope =
  | { kind: "section"; position: number; rows: number; code: string }
  | {
      kind: "all";
      sections: readonly NavRow[];
      everything: boolean;
      reviewerName: (id: string | null) => string | null;
      stateLabel: (row: NavRow) => string;
      hrefOf: (matterId: string) => string;
    };

/** The grid's kind for the User's preferences (density, optional columns). */
const GRID_KIND = "prebill-lines";
const OPTIONAL = ["matter", "worker", "invoiceCategory", "approval", "billingReview", "originalValue", "id"] as const;

type Category = { id: string; code: string; name: string };

/** A question asked under a cell: the justification of a cut, or "Desfazer revisão e editar" on a Billing-Reviewed line (§13.4). */
type Prompt =
  | { kind: "justify"; lineId: string; field: "billable"; minutes: number }
  | { kind: "reviewed"; lineId: string; field: CellField; seed: string | null };

/** Section answers gathered while the User types fast; the page reads the section and the Pre-bill once they stop. */
const EDITED_QUIET_MS = 400;

/**
 * The Pre-bill review grid v2 (docs/specs/prebill-review-ux-v2.md §3, §2.5, build step 3): 14 columns at 24 px rows (compact,
 * normal or comfortable, the User's choice) plus optional columns, the marks column, the column header and the totals row stuck to
 * the grid, and the pager always on screen. Rows are virtualized and read in keyset pages of 100 per section (at most 5 kept, or as
 * many as are in view); a jump reads the page in view by its place in the section, never OFFSET. The focused cell moves as in a
 * spreadsheet (←→↑↓, Home/End, PgUp/PgDn, Ctrl+Home/End), "Ir para a linha" jumps.
 * <p>
 * With `editing` (one section the User may review), every editable field is edited in its cell (§4, build step 4): Enter, F2, a
 * double-click or a click on the focused cell opens its editor, a digit starts a time or a day with it; Tab / Shift+Tab save and go
 * to the next / previous editable cell, Enter / Shift+Enter a row down / up, Esc cancels. Data, Revis., Prod. and Descrição are typed;
 * Cobrar como and Tipo de atividade are comboboxes over the Pre-bill's choices. Each committed cell is one review request, queued
 * per line (`useCellCommit`): the cell shows what was typed until the answer replaces the line, a refusal comes back in the cell in
 * words, a cut the firm wants justified asks for the reason under the cell, and a Billing-Reviewed line offers "Desfazer revisão e
 * editar". Ctrl+D copies the focused cell to the checked lines. A checkbox per row, the toolbar acting on the checked lines (or the
 * focused one), and the keys Space, R, N, Esc and ? stay. Every save sends the section's version (sent again once with the new one
 * when another reviewer saved meanwhile: each entry's own version still guards it) and an `Idempotency-Key`.
 */
export function LinesGrid({
  prebillId,
  scope,
  currency,
  amounts,
  label,
  hours,
  categories,
  version,
  editing,
  panel,
  lineView,
  sorting,
  onFilterKey,
}: {
  prebillId: string;
  scope: GridScope;
  currency: string;
  amounts: boolean;
  label: string;
  hours: (minutes: number) => string;
  /** The Tenant's Categories (a short list, read once by the workspace): the Cat. column's code and name. */
  categories: ReadonlyMap<string, Category>;
  /** Changes after an edit: the totals row is read again. */
  version: unknown;
  editing?: GridEditing;
  panel?: GridPanel;
  /**
   * The entries' filter and view sort (§6, §11; step 8b1) as API parameters: `filter` the conditions (`f=…&join=or`), `sort` the
   * section's view sort (`sort=…`, one section only). With a filter the totals row, the pager and the layout count only the matching
   * lines (the filtered summary), and the pages are read in order by their cursors (no jump by place).
   */
  lineView?: { filter: string; sort: string };
  /** The sortable headers (Data, Trab., Revis., Valor, Situação): the view sort and, in Todos os casos, why it is off. */
  sorting?: { keys: SortKey[]; onSort: (keys: SortKey[]) => void; disabledReason?: string };
  /** `F` (single-key shortcuts on): opens the entries' filter. */
  onFilterKey?: () => void;
}) {
  const api = useApiClient();
  const preferences = usePreferences();
  const singleKeys = preferences.values[SINGLE_KEY_PREFERENCE] !== "off";
  const { m, format, date, money, number, count, locale } = useI18n(prebillMessages);
  const { m: e } = useI18n(editMessages);
  const { m: et } = useI18n(editTotalMessages);
  const { m: sm } = useI18n(selectionMessages);
  const { m: g } = useI18n(gridLineMessages);
  const { m: gm } = useI18n(gridMessages);
  const { m: cm, format: cformat } = useI18n(changeMessages);
  const { m: pm } = useI18n(panelMessages);
  const { m: lf } = useI18n(lineFilterMessages);
  const grid = useRef<DataGridHandle>(null);
  // The grid's own width, so its columns give way to the detail panel by what is really left (§2.4), not by the screen's width.
  const [root, setRoot] = useState<HTMLDivElement | null>(null);
  const gridWidth = useWidth(root);
  /** Under 640 px the bar keeps its main acts and moves Tipo de atividade and Cobrar como into Mais (§2.3). */
  const narrowBar = gridWidth > 0 && gridWidth < 640;
  const view = useGridView(GRID_KIND, OPTIONAL);
  const shortDate = useMemo(() => {
    const f = new Intl.DateTimeFormat(intlLocaleFor(locale, navigator.languages ?? [navigator.language]), {
      day: "2-digit",
      month: "2-digit",
      year: "2-digit",
      timeZone: "UTC",
    });
    return (iso: string) => f.format(new Date(`${iso}T00:00:00Z`));
  }, [locale]);

  // The sections in the grid, in the list's order, and the totals row's answer (which also counts each section's rows).
  const grouped = scope.kind === "all";
  const sections = useMemo(
    () => (scope.kind === "all" ? scope.sections.map((s) => s.position) : [scope.position]),
    [scope],
  );
  const filterApi = lineView?.filter ?? "";
  const viewApi = [lineView?.filter, lineView?.sort].filter(Boolean).join("&");
  const filtered = filterApi !== "";
  // Descrição (step 8b2b) is counted by the server in parts of ≤ 5 s: `counting` until the walk ends ("x+ encontrados").
  const summary = useLinesSummary(
    scope.kind === "all" && scope.sections.length === 0
      ? null
      : withQuery(summaryPath(prebillId, scope.kind === "all" && scope.everything ? null : sections), filterApi),
    version,
  );
  const counting = summary.status === "ok" && summary.counting === true;
  const narrative = useMemo(
    () => usesNarrative(new URLSearchParams(filterApi).getAll("f").map((f) => ({ field: f.split(":", 1)[0] ?? "" }))),
    [filterApi],
  );
  const rowsOf = useMemo(() => {
    const map = new Map<number, number>();
    if (summary.status === "ok") for (const s of summary.data.sections) map.set(s.position, s.rows);
    return map;
  }, [summary]);
  const sizesKey =
    scope.kind === "section" && !filtered ? String(scope.rows) : sections.map((p) => rowsOf.get(p) ?? 0).join(",");
  const layout = useMemo(() => new GroupLayout(sizesKey.split(",").map(Number), grouped), [sizesKey, grouped]);
  const groupOfPosition = useMemo(() => new Map(sections.map((p, i) => [p, i])), [sections]);

  const [pages, setPages] = useState<ReadonlyMap<string, PrebillLine[]>>(new Map());
  const [cursors, setCursors] = useState<ReadonlyMap<string, ReadonlyMap<number, string>>>(new Map());
  // Pages read from the end (step 8b2b, "Última página"): page → its `before` cursor, by section.
  const [backs, setBacks] = useState<ReadonlyMap<string, ReadonlyMap<number, string>>>(new Map());
  // Descrição pages the server answered by its budget before they were full: page key → the cursor that goes on filling them.
  const [partials, setPartials] = useState<ReadonlyMap<string, string>>(new Map());
  // why the last page read failed (`filterFailure`): its message says what to do; false while none failed
  const [error, setError] = useState<false | ReturnType<typeof filterFailure>>(false);
  const loading = useRef(new Set<string>());
  const [range, setRange] = useState({ first: 0, last: -1 });
  const [viewRows, setViewRows] = useState({ top: 0, bottom: 0 });
  const [selected, setSelected] = useState<ReadonlyMap<string, PrebillLine>>(new Map());
  const [focus, setFocus] = useState<CellFocus>({ row: grouped ? 1 : 0, col: 0 });
  const [anchor, setAnchor] = useState<number | null>(null);
  const [editor, setEditor] = useState<{ lineId: string; field: CellField; seed: string | null } | null>(null);
  const [prompt, setPrompt] = useState<Prompt | null>(null);
  const [dialog, setDialog] = useState<DialogAction | null>(null);
  /** The lines *Instrução…* on the selection bar writes to, while its dialog is open. */
  const [instructionFor, setInstructionFor] = useState<string[] | null>(null);
  const [panelRead, setPanelRead] = useState(0);
  const [message, setMessage] = useState<{
    text: string;
    error: boolean;
    reload?: boolean;
    undo?: () => void;
  } | null>(null);
  const [busy, setBusy] = useState(false);
  /** `busy` as of now, for callbacks made in an older render (the notice's Desfazer). */
  const busyRef = useRef(false);
  useEffect(() => {
    busyRef.current = busy;
  }, [busy]);
  const [help, setHelp] = useState(false);
  const { confirm, dialog: confirmDialog } = useConfirm();
  const commits = useCellCommit();
  const order = useMemo(() => dateOrder(intlLocaleFor(locale, navigator.languages ?? [navigator.language])), [locale]);
  // The section's version to send, and its gross: each answer brings the new ones before the page reads the section again, so a
  // queued cell sends the version its predecessor's answer brought. A newer read of the section moves it on, never back.
  const sectionVersion = useRef(editing?.contentVersion ?? 0);
  const sectionGross = useRef(editing?.feesGross ?? null);
  const readVersion = editing?.contentVersion;
  const readGross = editing?.feesGross ?? null;
  useEffect(() => {
    if (readVersion === undefined || readVersion < sectionVersion.current) return;
    sectionVersion.current = readVersion;
    sectionGross.current = readGross;
  }, [readVersion, readGross]);
  // The lines as the last answers left them, by id: a queued cell sends the entry version its predecessor's answer brought.
  const latest = useRef(new Map<string, PrebillLine>());
  // Section answers since the last notice to the page; sent when the User stops for a moment, and when the grid closes.
  const answered = useRef<{
    timer?: ReturnType<typeof setTimeout>;
    sections: Map<string, ReviewEditResult["sections"][number]>;
  }>({
    sections: new Map(),
  });
  const onEdited = editing?.onEdited;
  const flushEdited = useCallback(() => {
    const pending = answered.current;
    clearTimeout(pending.timer);
    pending.timer = undefined;
    if (pending.sections.size === 0) return;
    const sections = [...pending.sections.values()];
    pending.sections = new Map();
    onEdited?.(sections);
  }, [onEdited]);
  const flushRef = useRef(flushEdited);
  useEffect(() => {
    flushRef.current = flushEdited;
  }, [flushEdited]);
  useEffect(() => () => flushRef.current(), []);
  // Arms "don't give the focus back to the menu button": an action of Mais ações opened a cell editor.
  const toEditor = useRef(false);

  // Fetch the pages in view, one request at a time (the next render asks for what is still missing); drop the far ones. It runs
  // after every render, which is cheap: it only looks at the few pages in view. Small neighbouring sections come in one request.
  const wanted = pagesInView(layout, sections, range.first, range.last);
  // A filtered section is read from its end too (§11 "Última página"), once its count is final; Descrição only forward.
  const ends: ViewEnds | undefined =
    viewApi && !narrative && !counting
      ? {
          back: backs,
          lastPage: (position) => {
            const rows = rowsOf.get(position) ?? 0;
            return rows > 0 ? Math.floor((rows - 1) / LINES_PAGE) : null;
          },
        }
      : undefined;
  /** How to ask for a page of a filtered section, by the cursor that reaches it; null when none is known yet. */
  const viewPageQuery = (position: number, page: number, from?: "after" | "before" | "last"): string | null => {
    const forward = cursors.get(String(position));
    const back = backs.get(String(position))?.get(page);
    if (from !== "before" && from !== "last" && (page === 0 || forward?.has(page)))
      return `&pageSize=${LINES_PAGE}${page === 0 ? "" : `&after=${encodeURIComponent(forward!.get(page)!)}`}`;
    if (from !== "last" && back) return `&pageSize=${LINES_PAGE}&before=${encodeURIComponent(back)}`;
    const rows = rowsOf.get(position) ?? 0;
    if (ends && rows > 0 && page === Math.floor((rows - 1) / LINES_PAGE)) return `&last=${rows - page * LINES_PAGE}`;
    return null;
  };
  useEffect(() => {
    if (error || loading.current.size > 0) return;
    const read = viewApi
      ? viewRead(wanted, (key) => pages.has(key) && !partials.has(key), cursors, ends)
      : nextRead(
          wanted,
          (key) => pages.has(key),
          (position) => rowsOf.get(position) ?? 0,
        );
    if (!read) return;
    const keys = read.kind === "section" ? [read.page.key] : read.pages.map((p) => p.key);
    // A Descrição page the server left short goes on from where it stopped, for the lines it still lacks.
    const have = read.kind === "section" && partials.has(read.page.key) ? pages.get(read.page.key) : undefined;
    const sectionQuery =
      read.kind !== "section"
        ? null
        : have
          ? `&pageSize=${LINES_PAGE - have.length}&after=${encodeURIComponent(partials.get(read.page.key)!)}`
          : viewApi
            ? viewPageQuery(read.page.position, read.page.page, read.from)
            : `&pageSize=${LINES_PAGE}${pageQuery(read.page.page, cursors.get(String(read.page.position)) ?? new Map<number, string>())}`;
    if (read.kind === "section" && sectionQuery === null) return;
    for (const key of keys) loading.current.add(key);
    const path =
      read.kind === "section"
        ? `matterPosition=${read.page.position}${sectionQuery}${viewApi ? `&${viewApi}` : ""}`
        : `fromPosition=${read.position}&pageSize=${read.pageSize}`;
    void api.get<PrebillLinePage>(`/api/prebills/${prebillId}/lines?${path}`).then((r) => {
      for (const key of keys) loading.current.delete(key);
      if (!r.ok) {
        setError(filterFailure(r.status, r.problems[0]?.code ?? r.code));
        return;
      }
      if (read.kind === "section") {
        const key = String(read.page.position);
        if (r.data.partial && r.data.next) {
          setPartials((p) => new Map(p).set(read.page.key, r.data.next!));
        } else {
          if (partials.has(read.page.key))
            setPartials((p) => {
              const next = new Map(p);
              next.delete(read.page.key);
              return next;
            });
          if (r.data.next)
            setCursors((c) => new Map(c).set(key, new Map(c.get(key) ?? []).set(read.page.page + 1, r.data.next!)));
        }
        if (r.data.previous)
          setBacks((b) => new Map(b).set(key, new Map(b.get(key) ?? []).set(read.page.page - 1, r.data.previous!)));
      }
      const got =
        read.kind === "section"
          ? new Map([[read.page.key, have ? appendNew(have, r.data.items) : r.data.items]])
          : splitRead(r.data.items, read.pages, (position) => rowsOf.get(position) ?? 0);
      if (read.kind === "from" && !got.has(read.pages[0]!.key)) {
        setError("error"); // the first section came back short: never ask again in a loop
        return;
      }
      setPages((p) => {
        const next = new Map([...p, ...got]);
        const startOf = (key: string) => {
          const [position, page] = key.split(":").map(Number);
          const group = groupOfPosition.get(position!) ?? 0;
          return layout.startOf(group) + (grouped ? 1 : 0) + page! * LINES_PAGE;
        };
        const keep = pagesToKeepNear(
          [...next.keys()].map((key) => ({ key, start: startOf(key) })),
          new Set(wanted.map((w) => w.key)),
          range.first,
        );
        return new Map([...next].filter(([k]) => keep.has(k)));
      });
    });
  });

  const slotAt = (index: number) => layout.at(index);
  const lineAt = (index: number): PrebillLine | undefined => {
    const slot = slotAt(index);
    if (slot?.kind !== "row") return undefined;
    const position = sections[slot.group]!;
    return pages.get(pageKey(position, Math.floor(slot.offset / LINES_PAGE)))?.[slot.offset % LINES_PAGE];
  };
  const focused = lineAt(focus.row);
  const targets = selected.size > 0 ? [...selected.values()] : focused ? [focused] : [];
  /** Lines are checked: the toolbar becomes the selection bar (prebill-review-ux-v2 §2.3). */
  const selecting = selected.size > 0;
  const selection = useMemo(() => selectionSummary([...selected.values()]), [selected]);
  const allReviewed = targets.length > 0 && targets.every((l) => billingReview(l) === "Reviewed");
  const allNonBillable = targets.length > 0 && targets.every((l) => l.state === "NonBillable");
  const summaryValue = amounts && selection.value !== null ? money(selection.value, currency) : null;
  const summaryShort = [
    format(sm.countShort, { n: count(selection.count) }),
    format(sm.hoursShort, { hours: hours(selection.minutes) }),
    ...(summaryValue ? [summaryValue] : []),
  ].join(" · ");
  const summaryLong = [
    selection.count === 1 ? sm.countOne : format(sm.count, { n: count(selection.count) }),
    format(sm.hours, { hours: hours(selection.minutes) }),
    ...(summaryValue ? [format(sm.value, { value: summaryValue })] : []),
  ].join(" · ");
  const selectionLive = useSettledValue(selecting ? summaryLong : "", 600);
  const sectionWhy = editing ? sectionWhyNot(editing.ctx) : null;
  const canEdit = editing !== undefined && !sectionWhy;

  // The originals of the edited lines in words (ux-v2 §8): an Activity Type is named from the Tenant's list, read once and only when
  // a line in view changed it.
  const typeChanged = [...pages.values()].some((p) => p.some((l) => changed(l, "activityType")));
  const types = useGet<{ id: string; name: string }[]>(typeChanged ? "/api/activity-types" : null);
  const formats: OriginalFormats = {
    hours,
    date: shortDate,
    money: (value) => money(value, currency),
    billable: (b) => (b ? cm.billable : cm.nonBillable),
    activityType: (id) => (types.status === "ok" ? (types.data.find((t) => t.id === id)?.name ?? null) : null),
    narrative: cm.originalNarrative,
    unknown: cm.unknown,
  };
  const wasOf = (line: PrebillLine, column: string): string | undefined => {
    const change = changeIn(line, column);
    return change ? cformat(cm.was, { value: originalText(line, change.field, formats) }) : undefined;
  };

  /** Back to the original: the whole line(s), or these fields of one line (the per-field ↺). */
  async function restore(lines: readonly PrebillLine[], fields?: RestoreField[]) {
    if (!editing) return;
    const label = e["action.restore-original"];
    if (!fields && !(await confirmed(lines, label))) return;
    run("restore-original", lines, fields ? { fields } : {}, label);
  }

  function reasonOf(why: WhyNot | null, action?: LineEditAction): string | undefined {
    return why ? whyText(why, action) : undefined;
  }

  /** Why an act can't be taken, in words; a missing Permission names the act, so the User knows what to ask for. */
  function whyText(why: WhyNot, action?: LineEditAction): string {
    const label = action ? (e[`action.${action}` as keyof EditMessages] as string | undefined) : undefined;
    return why === "no-permission" && label ? format(e.noPermissionFor, { action: label }) : e[`why.${why}`];
  }

  function refusalText(code: string, fallback: string): string {
    const known: Record<string, WhyNot> = {
      "entry-billing-reviewed": "reviewed",
      "activity-zeroes-time": "zeroes-time",
      "section-concluded": "section-concluded",
      "not-section-reviewer": "not-reviewer",
      "review-not-permitted": "no-review-permission",
      "already-original": "not-edited",
      "review-edit-not-permitted": "no-permission",
    };
    if (known[code]) return e[`why.${known[code]}`];
    const key = `refusal.${code}` as keyof EditMessages;
    return key in e ? e[key] : fallback;
  }

  /** What a refused request (not a line) says: another reviewer saving, the Pre-bill closed, a Permission, a field. */
  function failureText(r: Extract<ApiResult<unknown>, { ok: false }>): string {
    return r.code === "stale"
      ? e.stale
      : r.code === "busy"
        ? e.busy
        : r.code === "prebill-not-in-review"
          ? e.notInReview
          : r.problems[0]?.code
            ? refusalText(r.problems[0].code, r.problems[0].message)
            : r.status === 403
              ? e["why.no-permission"]
              : e.failed;
  }

  function reload() {
    loading.current.clear();
    latest.current.clear();
    setPages(new Map());
    setCursors(new Map());
    setBacks(new Map());
    setPartials(new Map());
    setSelected(new Map());
  }

  /** Reads again the loaded pages that hold these lines (≤ 5 pages of 100), and puts them in place; the lines now, by id. */
  async function reread(ids: ReadonlySet<string>): Promise<Map<string, PrebillLine>> {
    const fresh = new Map<string, PrebillLine>();
    for (const [key, lines] of pages) {
      if (!lines.some((l) => ids.has(l.id))) continue;
      const [position, page] = key.split(":").map(Number) as [number, number];
      const query = viewApi
        ? viewPageQuery(position, page)
        : `&pageSize=${LINES_PAGE}${pageQuery(page, cursors.get(String(position)) ?? new Map())}`;
      if (query === null) continue;
      const r = await api.get<PrebillLinePage>(
        `/api/prebills/${prebillId}/lines?matterPosition=${position}${query}${viewApi ? `&${viewApi}` : ""}`,
      );
      if (!r.ok) continue;
      for (const l of r.data.items) {
        fresh.set(l.id, l);
        latest.current.set(l.id, l);
      }
      setPages((p) => new Map(p).set(key, r.data.items));
    }
    return fresh;
  }

  /** Takes an act's answer in: the lines in place, the section's new version and gross, the page told once the User pauses. */
  function absorb(result: ReviewEditResult) {
    for (const l of result.lines) latest.current.set(l.id, l);
    setPages((p) => replaceLines(p, result.lines));
    setSelected((s) =>
      s.size === 0 ? s : new Map([...s].map(([id, l]) => [id, result.lines.find((x) => x.id === id) ?? l])),
    );
    const section = result.sections[0];
    if (section) {
      sectionVersion.current = Math.max(sectionVersion.current, section.contentVersion);
      sectionGross.current = section.feesGross;
    }
    if (result.done > 0) {
      const pending = answered.current;
      for (const s of result.sections) pending.sections.set(s.matterId, s);
      clearTimeout(pending.timer);
      pending.timer = setTimeout(() => flushRef.current(), EDITED_QUIET_MS);
    }
  }

  /**
   * Sends one review act. With `resend` (one committed cell on one line), a 409 `stale` (another reviewer saved in the section
   * meanwhile) is sent once more with the version the answer names: that entry's own version still refuses it if the entry itself
   * changed (docs/specs/prebill-review.md §3.8.2). Other acts never re-send by themselves: `act` re-reads and asks.
   */
  async function send(
    action: LineEditAction,
    lines: readonly PrebillLine[],
    value: EditValue,
    resend: boolean,
  ): Promise<ApiResult<ReviewEditResult>> {
    for (let attempt = 0; ; attempt++) {
      const r = await api.post<ReviewEditResult>(
        `/api/prebills/${prebillId}/review`,
        reviewBody(action, lines, editing!.matterId, sectionVersion.current, value),
        { "Idempotency-Key": crypto.randomUUID() },
      );
      const now = !r.ok && r.code === "stale" ? r.body?.contentVersion : undefined;
      if (typeof now === "number") sectionVersion.current = Math.max(sectionVersion.current, now);
      if (mayResendStale(resend, lines.length, attempt) && typeof now === "number") continue;
      if (r.ok) absorb(r.data);
      return r;
    }
  }

  /** Sends one act on the checked lines (or the focused one); true when the dialog that asked for it may close. */
  async function act(
    action: LineEditAction,
    lines: readonly PrebillLine[],
    value: EditValue,
    actionLabel: string,
    /** Offers Desfazer on the confirmation, given the answer (the lines it changed). */
    undoOf?: (result: ReviewEditResult) => (() => void) | undefined,
  ) {
    if (!editing || busy || lines.length === 0) return false;
    setBusy(true);
    const before = sectionGross.current;
    const sent = lines.map((l) => latest.current.get(l.id) ?? l);
    let r = await send(action, sent, value, false);
    if (!r.ok && r.code === "stale") {
      // Another reviewer saved in the section (§3.8.2): read the lines again, say how many changed, re-apply only if asked to.
      const fresh = await reread(new Set(sent.map((l) => l.id)));
      editing.onEdited();
      const changed = changedSince(sent, fresh);
      const again = await confirm({
        title: e.staleAskTitle,
        description: format(changed > 0 ? e.staleAskChanged : e.staleAskNone, {
          n: String(changed),
          total: String(sent.length),
          action: actionLabel,
        }),
        confirmLabel: e.reapply,
      });
      if (!again) {
        setBusy(false);
        setMessage({ text: e.staleKept, error: true });
        return true;
      }
      r = await send(
        action,
        sent.map((l) => fresh.get(l.id) ?? l),
        value,
        false,
      );
    }
    setBusy(false);
    if (!r.ok) {
      if (r.code === "stale") {
        setMessage({ text: e.stale, error: true });
        reload();
        editing.onEdited();
        return true;
      }
      setMessage({ text: failureText(r), error: true });
      return r.status !== 422;
    }
    const result = r.data;
    const section = result.sections[0];
    const parts: string[] = [];
    if (result.done > 0) {
      const after = section?.feesGross ?? null;
      parts.push(
        amounts && before !== null && after !== null && after !== before
          ? format(e.savedAmount, {
              action: actionLabel,
              n: String(result.done),
              before: money(before, currency),
              after: money(after, currency),
            })
          : format(e.saved, { action: actionLabel, n: String(result.done) }),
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
    setMessage({
      text: parts.join(" "),
      error: result.done === 0,
      undo: result.done > 0 ? undoOf?.(result) : undefined,
    });
    return result.done > 0;
  }

  const labelOf = (action: LineEditAction) => e[`action.${action}` as keyof EditMessages];

  function run(
    action: LineEditAction,
    lines: readonly PrebillLine[],
    value: EditValue = {},
    actionLabel = labelOf(action),
  ) {
    if (!editing) return;
    const why = whyNot(action, lines, editing.ctx);
    if (why) {
      setMessage({ text: whyText(why, action), error: true });
      return;
    }
    void act(action, lines, value, actionLabel);
  }

  /** An act on more than this many lines asks first, with the count (prebill-review-ux-v2 §2.3: over 20 lines, never at once). */
  const CONFIRM_ABOVE = 20;

  async function confirmed(lines: readonly PrebillLine[], actionLabel: string): Promise<boolean> {
    if (lines.length <= CONFIRM_ABOVE) return true;
    return confirm({
      title: format(e.confirmManyTitle, { action: actionLabel, n: String(lines.length) }),
      description: e.confirmManyBody,
      confirmLabel: e.confirm,
    });
  }

  async function toggleReviewed(lines: readonly PrebillLine[]) {
    const reviewed = lines.length > 0 && lines.every((l) => billingReview(l) === "Reviewed");
    const action = reviewed ? "undo-review" : "mark-reviewed";
    if (await confirmed(lines, labelOf(action))) run(action, lines);
  }

  /**
   * *Zerar* (Delete): Billable Time 0 on the lines, confirmed with Desfazer, which puts each line's time back as it was (the original
   * restored, or the earlier edited time set again). A line changed since *Zerar* is left as it is (`zeroUndoTargets`).
   */
  async function zero(lines: readonly PrebillLine[]) {
    if (!editing || busy) return;
    const label = e["action.zero"];
    const why = whyNot("set-billable-time", lines, editing.ctx);
    if (why) {
      setMessage({ text: whyText(why, "set-billable-time"), error: true });
      return;
    }
    if (!(await confirmed(lines, label))) return;
    const before = lines.map((l) => latest.current.get(l.id) ?? l);
    await act("set-billable-time", lines, { minutes: 0 }, label, (result) => {
      const done = new Set(result.results.filter((r) => r.ok).map((r) => r.lineId));
      const after = new Map(result.lines.map((l) => [l.id, l]));
      const zeroed: ZeroedLine[] = before.flatMap((l) => {
        const now = after.get(l.id);
        return done.has(l.id) && now ? [{ before: l, after: now }] : [];
      });
      return zeroed.length > 0 ? () => void undoZero(zeroed) : undefined;
    });
  }

  async function undoZero(zeroed: readonly ZeroedLine[]) {
    // Never beside another act on the section (the closure's `busy` may be old: the ref is now).
    if (busyRef.current) return;
    busyRef.current = true;
    setMessage(null);
    setBusy(true);
    const undone = new Set<string>();
    let pending: readonly ZeroedLine[] = zeroed;
    let current = (id: string) => latest.current.get(id);
    let failure: string | null = null;
    // A second pass only when another reviewer saved in the section meanwhile (409 stale): the lines are read again, and those
    // changed since Zerar are left out of it.
    for (let pass = 0; pass < 2; pass++) {
      const { lines } = zeroUndoTargets(pending, current);
      const plan = zeroUndoPlan(lines);
      const steps: { action: LineEditAction; lines: PrebillLine[]; value: EditValue }[] = [
        ...(plan.restore.length > 0
          ? [
              {
                action: "restore-original" as const,
                lines: plan.restore,
                value: { fields: ["billableMinutes" as const] },
              },
            ]
          : []),
        ...plan.set.map((step) => ({
          action: "set-billable-time" as const,
          lines: step.lines,
          value: { minutes: step.minutes },
        })),
      ];
      let stale = false;
      for (const step of steps) {
        // Zerar's versions, not the newest: an entry changed since is refused by the server too.
        const r = await send(step.action, step.lines, step.value, false);
        if (r.ok) {
          for (const outcome of r.data.results) if (outcome.ok) undone.add(outcome.lineId);
          continue;
        }
        if (r.code === "stale" && pass === 0) stale = true;
        else failure = failureText(r);
        break;
      }
      if (!stale) break;
      pending = lines.filter((z) => !undone.has(z.after.id));
      const fresh = await reread(new Set(pending.map((z) => z.after.id)));
      editing?.onEdited();
      current = (id) => fresh.get(id) ?? latest.current.get(id);
    }
    busyRef.current = false;
    setBusy(false);
    const done = undone.size;
    const total = zeroed.length;
    const text =
      done === total
        ? done === 1
          ? sm.zeroUndoneOne
          : format(sm.zeroUndone, { n: count(done) })
        : total === 1
          ? sm.zeroUndonePartlyOne
          : format(sm.zeroUndonePartly, { n: count(done), total: count(total) });
    setMessage({ text: failure ? `${text} ${failure}` : text, error: done === 0 });
  }

  async function toggleBillable(lines: readonly PrebillLine[]) {
    const off = lines.length > 0 && lines.every((l) => l.state === "NonBillable");
    const actionLabel = e[off ? "action.set-billable.true" : "action.set-billable.false"];
    if (await confirmed(lines, actionLabel)) run("set-billable", lines, { billable: off }, actionLabel);
  }

  // ---- Editing in the cells (§4) ----

  const choiceLists = useMemo(() => {
    const choices = editing?.choices;
    if (!choices) return null;
    const activity: CellChoice[] = choices.activityTypes.map((t) => ({
      id: t.id,
      label: t.name,
      hint: t.zeroesBillableTime ? e.hintZeroes : undefined,
    }));
    const billedAs: CellChoice[] = choices.professionals.map((p) => ({
      id: p.id,
      code: p.initials,
      label: p.name,
      hint: p.categoryId ? categories.get(p.categoryId)?.code : undefined,
    }));
    return { activity, billedAs };
  }, [editing?.choices, categories, e.hintZeroes]);

  const fieldName = (field: CellField): string =>
    ({
      day: g["col.day"],
      billedAs: g["col.billedAs"],
      activity: g["col.activity"],
      narrative: g["col.narrative"],
      billable: g["col.billable.title"],
      productive: g["col.productive.title"],
    })[field];

  /** A value as its cell shows it while it saves. */
  function displayOf(field: CellField, value: EditValue): string {
    switch (field) {
      case "day":
        return value.day ? shortDate(value.day) : "";
      case "billedAs":
        return editing?.choices?.professionals.find((p) => p.id === value.professionalId)?.initials ?? "";
      case "activity":
        return editing?.choices?.activityTypes.find((t) => t.id === value.activityTypeId)?.name ?? "";
      case "narrative":
        return value.narrative ?? "";
      case "billable":
      case "productive":
        return value.minutes === null || value.minutes === undefined ? "" : hours(value.minutes);
    }
  }

  /** Opens a cell's editor, or says in the cell why it can't be changed (a Billing-Reviewed line asks to undo the review first). */
  function startEdit(line: PrebillLine, field: CellField, seed: string | null) {
    if (!editing) return;
    commits.clearRefusal();
    setPrompt(null);
    const why = whyNot(CELL_FIELDS[field].action, [line], editing.ctx);
    if (why === "reviewed") {
      setPrompt({ kind: "reviewed", lineId: line.id, field, seed });
      return;
    }
    if (why) {
      commits.refuse(line.id, field, whyText(why, CELL_FIELDS[field].action));
      return;
    }
    if (field === "billedAs" && editing.ctx.me !== null && line.professionalId === editing.ctx.me) {
      commits.refuse(line.id, field, e.ownBilledAs);
      return;
    }
    setEditor({ lineId: line.id, field, seed });
  }

  /** After a save with Tab or Enter: the next editable cell, or a row down or up (a group's header row is stepped over). */
  function goAfter(row: number, field: CellField, move: CellMove) {
    const editable = columns.flatMap((c, i) => (isCellField(c.id) ? [i] : []));
    const from = { row, col: columns.findIndex((c) => c.id === field) };
    const next = nextCell(from, move, {
      rows: layout.count,
      editable,
      focusable: (r) => slotAt(r)?.kind === "row",
    });
    setFocus(next);
    grid.current?.scrollToRow(next.row);
    grid.current?.focus();
  }

  function cancelEdit() {
    setEditor(null);
    grid.current?.focus();
  }

  /** One cell's value saved through the line's queue (§4.2); with `undo`, the confirmation offers Desfazer back to `before`. */
  function commitValue(line: PrebillLine, field: CellField, value: EditValue, undo = true): Promise<CellOutcome> {
    if (!editing) return Promise.resolve({ ok: false, quiet: true, message: "" });
    return commits.commit(line.id, field, displayOf(field, value), async (): Promise<CellOutcome> => {
      const current = latest.current.get(line.id) ?? line;
      if (holds(field, current, value) && !value.justification) return { ok: true };
      const was = sectionGross.current;
      const r = await send(CELL_FIELDS[field].action, [current], value, true);
      if (!r.ok) {
        if (r.code === "stale") {
          reload();
          editing.onEdited();
        }
        return { ok: false, message: failureText(r), code: r.code };
      }
      const outcome = r.data.results[0];
      if (outcome && !outcome.ok) {
        if (outcome.code === "justification-required" && field === "billable" && typeof value.minutes === "number") {
          setPrompt({ kind: "justify", lineId: line.id, field: "billable", minutes: value.minutes });
          return { ok: false, quiet: true, message: "" };
        }
        if (outcome.code === "stale") reload();
        return {
          ok: false,
          message: refusalText(outcome.code ?? "", outcome.message ?? ""),
          code: outcome.code ?? undefined,
        };
      }
      const after = r.data.sections[0]?.feesGross ?? null;
      const name = fieldName(field);
      const saved = r.data.lines.find((l) => l.id === line.id);
      const back = undo && saved ? undoSteps(field, current, saved) : [];
      setMessage({
        text:
          amounts && was !== null && after !== null && after !== was
            ? format(e.cellSavedAmount, { field: name, before: money(was, currency), after: money(after, currency) })
            : format(e.cellSaved, { field: name }),
        error: false,
        // One Desfazer puts back everything the save changed: each step queued on the line, in order.
        undo:
          back.length > 0
            ? () => {
                setMessage(null);
                // In order; a refused step stops the rest (the time isn't put back if the type couldn't be).
                void untilRefused(back, (step) =>
                  commitValue(latest.current.get(line.id) ?? line, step.field, step.value, false),
                );
              }
            : undefined,
      });
      return { ok: true };
    });
  }

  /** What an editor saves: a typed text read as the field's value (or refused in the cell), or a chosen id. */
  function commitCell(row: number, line: PrebillLine, field: CellField, raw: string, move: CellMove) {
    setEditor(null);
    if (move !== "stay") goAfter(row, field, move);
    let value: EditValue;
    if (field === "billedAs") value = { professionalId: raw };
    else if (field === "activity") value = { activityTypeId: raw };
    else {
      const typed = readTyped(field, raw, line, order);
      if ("error" in typed) {
        commits.refuse(line.id, field, typed.error === "blank" ? e["refusal.blank"] : e[typed.error]);
        return;
      }
      value = typed.value;
    }
    if (holds(field, line, value)) return;
    commitValue(line, field, value);
  }

  /** "Desfazer revisão e editar" (§13.4): the review undone through the line's queue, then the cell's editor opens. */
  function undoReviewAndEdit(line: PrebillLine, field: CellField, seed: string | null) {
    setPrompt(null);
    void commits.commit(line.id, field, displayOf(field, valueOfField(field, line)), async (): Promise<CellOutcome> => {
      const r = await send("undo-review", [latest.current.get(line.id) ?? line], {}, true);
      if (!r.ok) return { ok: false, message: failureText(r), code: r.code };
      const outcome = r.data.results[0];
      if (outcome && !outcome.ok)
        return {
          ok: false,
          message: refusalText(outcome.code ?? "", outcome.message ?? ""),
          code: outcome.code ?? undefined,
        };
      setEditor({ lineId: line.id, field, seed });
      return { ok: true };
    });
  }

  /** Ctrl+D (§4.1): the focused cell's value copied to the checked lines; above 20 it asks first, naming the count. */
  async function fillDown() {
    if (!editing || !focused) return;
    const field = columnId;
    if (!isCellField(field)) {
      setMessage({ text: e.fillNotEditable, error: true });
      return;
    }
    const others = [...selected.values()].filter((l) => l.id !== focused.id);
    if (others.length === 0) {
      setMessage({ text: e.fillNone, error: true });
      return;
    }
    const action = CELL_FIELDS[field].action;
    const why = whyNot(action, others, editing.ctx);
    if (why) {
      setMessage({ text: whyText(why, action), error: true });
      return;
    }
    const name = fieldName(field);
    if (
      others.length > 20 &&
      !(await confirm({
        title: format(e.fillTitle, { field: name, n: String(others.length) }),
        description: e.fillBody,
        confirmLabel: e.confirm,
      }))
    )
      return;
    void act(
      action,
      others,
      valueOfField(field, latest.current.get(focused.id) ?? focused),
      format(e.fill, { field: name }),
    );
  }

  /** Mais ações › a field: its cell's editor on the line (the dialog stays for several checked lines). */
  function editFromMenu(action: DialogAction) {
    if (!editing) return;
    if (selected.size > 1) {
      openDialog(action);
      return;
    }
    const line = targets[0];
    const field = (Object.keys(CELL_FIELDS) as CellField[]).find((f) => CELL_FIELDS[f].action === action);
    if (!line || !field) return;
    const row = rowOfLine(line.id) ?? focus.row;
    const col = columns.findIndex((c) => c.id === field);
    setFocus({ row, col });
    grid.current?.scrollToRow(row);
    toEditor.current = true;
    startEdit(line, field, null);
  }

  /** The row a loaded line is on (the pages hold at most 5 × 100 lines). */
  function rowOfLine(id: string): number | null {
    for (const [key, lines] of pages) {
      const i = lines.findIndex((l) => l.id === id);
      if (i < 0) continue;
      const [position, page] = key.split(":").map(Number);
      const group = groupOfPosition.get(position!) ?? 0;
      return layout.startOf(group) + (grouped ? 1 : 0) + page! * LINES_PAGE + i;
    }
    return null;
  }

  function openDialog(action: DialogAction) {
    if (!editing) return;
    const why = whyNot(action, targets, editing.ctx);
    if (why) {
      setMessage({ text: whyText(why, action), error: true });
      return;
    }
    setDialog(action);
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

  function selectRange(from: number, to: number) {
    const lines = new Map<string, PrebillLine>();
    for (let i = Math.min(from, to); i <= Math.max(from, to); i++) {
      const l = lineAt(i);
      if (l && l.kind === "Time") lines.set(l.id, l);
    }
    choose(lines);
  }

  function onFocusChange(next: CellFocus, how: FocusChange) {
    const same = next.row === focus.row && next.col === col;
    if (!same) {
      commits.clearRefusal();
      setPrompt(null);
    }
    setFocus(next);
    // A click on the focused cell edits it (a second tap on a phone).
    if (same && how.pointer && !how.shift && !how.ctrl && !editor) {
      const line = lineAt(next.row);
      const id = columns[next.col]?.id;
      if (line && isCellField(id)) startEdit(line, id, null);
      return;
    }
    if (!canEdit) return;
    if (how.shift && next.row !== focus.row) {
      const from = anchor ?? focus.row;
      setAnchor(from);
      selectRange(from, next.row);
    } else if (how.pointer && how.ctrl) {
      const line = lineAt(next.row);
      if (line && line.kind === "Time") toggleSelected(line);
      setAnchor(next.row);
    } else if (next.row !== focus.row) {
      setAnchor(null);
    }
  }

  // The pager's jumps (a page, a line number): the line becomes the first on screen, so the pager shows its page.
  function goToLine(line: number) {
    const row = layout.indexOfLine(line);
    setFocus((f) => ({ row, col: f.col }));
    grid.current?.scrollToRow(row, "start");
    grid.current?.focus();
  }

  // The columns: the 14 of §3 (Taxa and Valor only with amounts; the checkbox only where the User may act), then the optional ones
  // the User turned on. With the panel beside the grid they give way, step by step, until they fit the grid's measured width (§2.4).
  const columnsAt = (fit: number) =>
    buildColumns({
      sortHeader: sorting
        ? (column, header, label) => (
            <SortButton
              field={GRID_SORT[column]!}
              label={label}
              sort={sorting.keys}
              onSort={sorting.onSort}
              disabledReason={sorting.disabledReason}
              className="font-semibold"
              text={header}
              quiet
            />
          )
        : undefined,
      g,
      m,
      e,
      format,
      date: shortDate,
      longDate: date,
      money,
      number,
      hours,
      amounts,
      currency,
      categories,
      shown: fit >= 1 ? NONE : view.shown,
      fit,
      selectable: canEdit,
      matterCode: (position) =>
        scope.kind === "all" ? (scope.sections.find((s) => s.position === position)?.code ?? "") : scope.code,
      offsetOf: (index) => {
        const slot = slotAt(index);
        return slot?.kind === "row" ? slot.offset : 0;
      },
      selection: {
        has: (id) => selected.has(id),
        toggle: toggleSelected,
        disabled: !canEdit,
      },
      editable: (line) => canEdit && line.kind === "Time",
      edit: renderCell,
      was: wasOf,
      marks: (line) => (
        <LineChangesMenu
          line={line}
          formats={formats}
          editing={editing ? editing.ctx : null}
          busy={busy}
          onRestore={(fields) => void restore([line], fields)}
        />
      ),
    });
  const { columns, fit } = fitColumns(columnsAt, panel?.open === true && panel.docked ? gridWidth : null);
  const narrow = fit > 0;
  const col = Math.min(focus.col, columns.length - 1);
  const focusOn = { row: focus.row, col };
  const columnId = columns[col]?.id;

  /** A cell of an editable column: its editor, what is saving, and under it a refusal or a question. */
  function renderCell(line: PrebillLine, index: number, field: CellField, view: ReactNode): ReactNode {
    if (editor?.lineId === line.id && editor.field === field) return renderEditor(line, index, field, editor.seed);
    const pending = commits.pendingOf(line.id, field);
    const refusal = commits.refusal?.row === line.id && commits.refusal.field === field ? commits.refusal : null;
    const ask = prompt?.lineId === line.id && prompt.field === field ? prompt : null;
    return (
      <>
        {pending !== undefined ? <PendingCell text={pending} label={gm.saving} /> : view}
        {refusal && (
          <CellNote role="alert" tone="error" data-testid="cell-refusal">
            {refusal.message}
          </CellNote>
        )}
        {ask?.kind === "justify" && (
          <CellNote role="dialog" label={e.justifyLabel} data-testid="cell-justify">
            <JustifyPrompt
              e={e}
              onSave={(justification) => {
                setPrompt(null);
                grid.current?.focus();
                commitValue(latest.current.get(line.id) ?? line, "billable", { minutes: ask.minutes, justification });
              }}
              onCancel={() => {
                setPrompt(null);
                grid.current?.focus();
              }}
            />
          </CellNote>
        )}
        {ask?.kind === "reviewed" && (
          <CellNote role="dialog" label={e.reviewedTitle} data-testid="cell-reviewed">
            <p>{e.reviewedTitle}</p>
            {editing && whyNot("undo-review", [line], editing.ctx) === null ? (
              <Button
                variant="outline"
                size="sm"
                className="mt-1.5"
                autoFocus
                onClick={() => undoReviewAndEdit(line, field, ask.seed)}
                onKeyDown={(ev) => {
                  if (ev.key !== "Escape") return;
                  ev.preventDefault();
                  setPrompt(null);
                  grid.current?.focus();
                }}
                data-testid="cell-undo-review"
              >
                <Icon name="edit" size="sm" /> {e.undoAndEdit}
              </Button>
            ) : (
              <p className="mt-1 text-muted-foreground">{e.undoNotAllowed}</p>
            )}
          </CellNote>
        )}
      </>
    );
  }

  function renderEditor(line: PrebillLine, index: number, field: CellField, seed: string | null): ReactNode {
    const label = format(e.cellLabel, { field: fieldName(field), day: date(line.day) });
    const done = (raw: string, move: CellMove) => commitCell(index, line, field, raw, move);
    const common = { label, onCommit: done, onCancel: cancelEdit, "data-testid": "cell-editor" };
    switch (field) {
      case "billable":
      case "productive": {
        const minutes = field === "billable" ? line.minutes : line.productiveMinutes;
        return (
          <TimeCell
            {...common}
            hint={field === "billable" ? e.minutesHelp : e.productiveHelp}
            initial={seed ?? (minutes === null ? "" : hours(minutes))}
            increment={editing?.increment ?? 1}
            parse={parseMinutes}
            format={hours}
          />
        );
      }
      case "day":
        return (
          <DateCell
            {...common}
            hint={e.dayHelp}
            initial={seed ?? dateText(line.day, order)}
            parse={(text) => parseCellDay(text, line.day, order)}
            min={editing?.period.from ?? undefined}
            max={editing?.period.to}
            note={
              editing &&
              (editing.period.from
                ? format(e.dayPeriod, { from: date(editing.period.from), to: date(editing.period.to) })
                : format(e.dayPeriodUntil, { to: date(editing.period.to) }))
            }
          />
        );
      case "narrative":
        return (
          <TextCell {...common} hint={e.narrativeHelp} initial={seed ?? line.narrative ?? ""} maxLength={4000} append />
        );
      case "activity":
        return (
          <ComboCell
            {...common}
            hint={e.activityTypeHelp}
            initial=""
            choices={choiceLists?.activity ?? null}
            current={line.activityTypeId}
          />
        );
      case "billedAs":
        return (
          <ComboCell
            {...common}
            hint={e.billedAsHelp}
            initial=""
            choices={choiceLists?.billedAs ?? null}
            current={line.billedAsId}
          />
        );
    }
  }

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (editor || dialog) return;
    const key = event.key;
    const ctrl = event.ctrlKey || event.metaKey;
    const field = isCellField(columnId) ? columnId : undefined;
    if (key === "?" && singleKeys) {
      event.preventDefault();
      setHelp((h) => !h);
    } else if ((key === "f" || key === "F") && singleKeys && onFilterKey && !ctrl && !event.altKey) {
      event.preventDefault();
      onFilterKey();
    } else if ((key === "i" || key === "I") && singleKeys && panel && !ctrl && !event.altKey) {
      event.preventDefault();
      panel.onToggle();
    } else if (key === "Escape") {
      setSelected(new Map());
      setHelp(false);
      setPrompt(null);
      commits.clearRefusal();
    } else if (!editing || !focused) {
      return;
    } else if (ctrl && !event.altKey && (key === "d" || key === "D")) {
      event.preventDefault(); // the browser's bookmark
      void fillDown();
    } else if (ctrl || event.altKey) {
      return;
    } else if ((key === "Enter" || key === "F2") && field) {
      event.preventDefault();
      startEdit(focused, field, null);
    } else if (field && typesToEdit(key, CELL_FIELDS[field].kind)) {
      event.preventDefault();
      startEdit(focused, field, key);
    } else if (!canEdit) {
      return;
    } else if (key === " ") {
      event.preventDefault();
      if (focused.kind === "Time") toggleSelected(focused);
    } else if (!singleKeys) {
      return; // one-key shortcuts off (the User Preference, §13.1): the buttons still do it
    } else if (key === "r" || key === "R") {
      event.preventDefault();
      void toggleReviewed(targets);
    } else if (key === "n" || key === "N") {
      event.preventDefault();
      void toggleBillable(targets);
    } else if (key === "o" || key === "O") {
      event.preventDefault();
      void restore(targets);
    } else if (key === "Delete" || key === "Backspace") {
      event.preventDefault();
      void zero(targets);
    }
  }

  const rowAt = (index: number): GridSlot<PrebillLine> => {
    const slot = slotAt(index);
    if (!slot) return undefined;
    if (slot.kind === "group") {
      return { kind: "group", key: `group-${sections[slot.group]}`, content: groupHeader(slot.group) };
    }
    const line = lineAt(index);
    return line ? { kind: "row", key: line.id, value: line } : undefined;
  };

  function groupHeader(group: number): ReactNode {
    if (scope.kind !== "all") return null;
    const row = scope.sections[group]!;
    const reviewer = scope.reviewerName(row.reviewerId);
    return (
      <span className="flex min-w-0 items-center gap-2">
        <Link
          to={scope.hrefOf(row.matterId)}
          className="text-[var(--ds-foreground-brand)] hover:underline"
          title={format(g.groupOpen, { code: row.code })}
          onMouseDown={(ev) => ev.stopPropagation()}
          data-testid="grid-group-open"
        >
          {row.code}
        </Link>
        <span className="truncate">{row.title}</span>
        <span className="shrink-0 font-normal text-muted-foreground">
          {" · "}
          {linesText(g, format, count, rowsOf.get(row.position) ?? 0, "group")}
          {amounts && row.net !== null && <> · {money(row.net, currency)}</>}
          {reviewer && <> · {format(g.groupReviewer, { name: reviewer })}</>}
          {" · "}
          {scope.stateLabel(row)}
        </span>
      </span>
    );
  }

  const handleRange = useCallback((first: number, last: number) => {
    setRange((r) => (r.first === first && r.last === last ? r : { first, last }));
  }, []);
  const handleView = useCallback((top: number, bottom: number) => {
    setViewRows((v) => (v.top === top && v.bottom === bottom ? v : { top, bottom }));
  }, []);

  const summaryData = summary.status === "ok" ? summary.data : null;
  const totals: Partial<Record<string, ReactNode>> = summaryData
    ? {
        billedAs: (
          <span data-testid="grid-totals-lines">
            {grouped
              ? format(g.totalsLinesInMatters, {
                  lines: linesText(g, format, count, summaryData.rows, "totals"),
                  matters:
                    sections.length === 1 ? g.totalsMattersOne : format(g.totalsMatters, { k: count(sections.length) }),
                })
              : counting
                ? format(g.totalsFound, { n: count(summaryData.rows) })
                : linesText(g, format, count, summaryData.rows, "totals")}
          </span>
        ),
        narrative: (
          <span
            className="w-full truncate text-right font-normal text-muted-foreground"
            title={filtered ? g.totalsFilteredTitle : g.totalsHint}
            data-testid="grid-totals-hint"
          >
            {/* With the panel beside the grid the Descrição column narrows: the short label fits it, the full one is the tooltip.
                Under a filter the row says it is the filter's total, rounded once, so it isn't read as the matter's (#327 review). */}
            {filtered
              ? fit >= 3
                ? g.totalsFilteredShort
                : g.totalsFiltered
              : fit >= 3
                ? g.totalsHintShort
                : g.totalsHint}
          </span>
        ),
        billable: <span data-testid="grid-totals-billable">{hours(summaryData.minutes)}</span>,
        value: summaryData.value !== null && (
          // The amount with its currency for screen readers and the tooltip; the column header already says it on screen.
          <span title={money(summaryData.value, currency)}>
            <span aria-hidden="true" data-testid="grid-totals-value">
              {number(summaryData.value, 2)}
            </span>
            <span className="sr-only">{money(summaryData.value, currency)}</span>
          </span>
        ),
      }
    : {
        billedAs: (
          <span className="font-normal text-muted-foreground">
            {summary.status === "error" ? g.totalsUnavailable : g.totalsLoading}
          </span>
        ),
      };

  const loadingRows = (grouped || filtered) && summary.status !== "ok";
  if (scope.kind === "all" && scope.sections.length === 0) {
    return <p className="text-sm text-muted-foreground">{g.allLinesEmpty}</p>;
  }
  if (scope.kind === "section" && scope.rows === 0)
    return <p className="text-sm text-muted-foreground">{m.linesEmpty}</p>;
  // Under a filter the matching lines decide the layout: said in words while they are counted, when none match, when the count
  // took too long, or when the filter in the address is one the server refuses.
  if (filtered && summary.status !== "ok") {
    return (
      <p role="status" className="text-sm text-muted-foreground" data-testid="lines-filter-state">
        {summary.status === "error"
          ? {
              factsMissing: lf.factsMissing,
              narrativeOr: lf.narrativeNeedsAnd,
              narrativeSection: lf.narrativeNeedsSection,
              refused: g.filterRefused,
              error: m.linesError,
            }[filterFailure(summary.httpStatus, summary.code)]
          : g.filterCounting}
      </p>
    );
  }
  if (filtered && summaryData?.unavailable) {
    return (
      <p role="status" className="text-sm text-muted-foreground" data-testid="lines-filter-state">
        {g.filterUnavailable}
      </p>
    );
  }
  if (filtered && summaryData?.rows === 0 && !counting) {
    return (
      <p role="status" className="text-sm text-muted-foreground" data-testid="lines-filter-empty">
        {g.filterEmpty}
      </p>
    );
  }
  if (error || (grouped && summary.status === "error")) {
    return (
      <p role="alert" className="flex flex-wrap items-center gap-2 text-sm text-destructive">
        {error === "factsMissing"
          ? lf.factsMissing
          : error === "narrativeOr"
            ? lf.narrativeNeedsAnd
            : error === "narrativeSection"
              ? lf.narrativeNeedsSection
              : error === "refused"
                ? g.filterRefused
                : m.linesError}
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

  const whyOf = (action: LineEditAction) =>
    editing ? (busy ? undefined : reasonOf(whyNot(action, targets, editing.ctx), action)) : undefined;
  const focusedSlot = slotAt(focus.row);
  const shortcuts = canEdit
    ? ([
        "move",
        "cells",
        "edit",
        "type",
        "commit",
        "select",
        "fill",
        "reviewed",
        "billable",
        "filter",
        "cancel",
        "help",
      ] as const)
    : (["move", "cells", "filter", "help"] as const);

  return (
    <div className="flex min-h-0 min-w-0 flex-1 flex-col gap-1.5" ref={setRoot}>
      {confirmDialog}
      {instructionFor && (
        <SelectionInstructionDialog
          prebillId={prebillId}
          lineIds={instructionFor}
          onClose={() => setInstructionFor(null)}
          onDone={(text, error) => {
            setInstructionFor(null);
            setMessage({ text, error });
            // The panel reads its line's instructions again (the focused line may be one of them); its Narrative draft stays.
            setPanelRead((n) => n + 1);
          }}
        />
      )}
      <div className="@container flex shrink-0 flex-wrap items-center gap-2" data-tour="lines-toolbar">
        {editing && sectionWhy && (
          <p className="text-xs text-muted-foreground" data-testid="lines-read-only">
            {format(e.readOnly, { why: e[`why.${sectionWhy}`] })}
          </p>
        )}
        {!editing && (
          <p className="text-xs text-muted-foreground" data-testid="lines-read-only">
            {g.allLinesReadOnly}
          </p>
        )}
        {canEdit && editing && (
          <div
            role="toolbar"
            aria-label={selecting ? sm.bar : e.toolbar}
            className={cn(
              "flex min-w-0 flex-wrap items-center gap-1",
              selecting && "rounded-md border border-primary bg-secondary px-1.5 py-0.5",
            )}
            data-testid={selecting ? "selection-bar" : undefined}
            data-tour={selecting ? "selection-bar" : undefined}
          >
            {selecting ? (
              <span
                className="px-1 text-xs font-semibold whitespace-nowrap"
                title={sm.summaryHint}
                data-testid="lines-selected"
              >
                <span className="@min-[1100px]:hidden">{summaryShort}</span>
                <span className="hidden @min-[1100px]:inline">{summaryLong}</span>
              </span>
            ) : (
              <span className="px-1 text-xs text-muted-foreground" data-testid="lines-selected">
                {e.focusedLine}
              </span>
            )}
            {/* Read once the selection rests, so Shift + ↑ / ↓ doesn't chatter. */}
            <span role="status" className="sr-only" data-testid="selection-live">
              {selectionLive}
            </span>
            <ActButton
              text={sm.reviewed}
              label={labelOf(allReviewed ? "undo-review" : "mark-reviewed")}
              icon="task_alt"
              busy={busy}
              why={whyOf("mark-reviewed")}
              onClick={() => void toggleReviewed(targets)}
              testId="line-mark-reviewed"
              kbd={singleKeys ? "R" : undefined}
            />
            <ActButton
              text={allNonBillable ? sm.billable : sm.nonBillable}
              label={e[allNonBillable ? "action.set-billable.true" : "action.set-billable.false"]}
              icon="money_off"
              busy={busy}
              why={whyOf("set-billable")}
              onClick={() => void toggleBillable(targets)}
              testId="line-billable"
              kbd={singleKeys ? "N" : undefined}
            />
            <ActButton
              text={e["action.zero"]}
              icon="timer_off"
              busy={busy}
              why={whyOf("set-billable-time")}
              onClick={() => void zero(targets)}
              kbd={singleKeys ? sm.zeroKey : undefined}
              keys={singleKeys ? "Delete Backspace" : undefined}
              testId="line-zero"
            />
            {selecting && !narrowBar && (
              <>
                <ActButton
                  text={sm.activity}
                  icon="category"
                  busy={busy}
                  why={whyOf("set-activity-type")}
                  onClick={() => editFromMenu("set-activity-type")}
                  testId="selection-activity"
                  compact
                />
                <ActButton
                  text={sm.billedAs}
                  icon="badge"
                  busy={busy}
                  why={whyOf("set-billed-as")}
                  onClick={() => editFromMenu("set-billed-as")}
                  testId="selection-billed-as"
                  compact
                />
              </>
            )}
            {selecting && (
              <ActButton
                text={labelOf("restore-original")}
                iconOnly
                hint={singleKeys ? sm.restoreHint : labelOf("restore-original")}
                icon="settings_backup_restore"
                busy={busy}
                why={whyOf("restore-original")}
                onClick={() => void restore(targets)}
                testId="selection-restore"
                keys={singleKeys ? "O" : undefined}
              />
            )}
            <span data-tour="lines-more">
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button
                    variant="outline"
                    size="sm"
                    className="px-2"
                    disabled={busy}
                    aria-label={e.more}
                    data-testid="line-more"
                  >
                    <Icon name="more_horiz" size="sm" />
                    <span className={selecting ? "hidden @min-[880px]:inline" : undefined}>{sm.more}</span>
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent
                  onCloseAutoFocus={(ev) => {
                    // An action that opened a cell's editor keeps the focus there, not on this button.
                    if (toEditor.current) ev.preventDefault();
                    toEditor.current = false;
                  }}
                >
                  {(
                    [
                      "set-billable-time",
                      "edit-narrative",
                      "set-productive-time",
                      "set-day",
                      // On the selection bar itself while lines are checked, unless the bar is narrow.
                      ...(selecting && !narrowBar ? [] : (["set-activity-type", "set-billed-as"] as const)),
                    ] as const
                  ).map((action) => {
                    const why = reasonOf(whyNot(action, targets, editing.ctx), action);
                    return (
                      <DropdownMenuItem
                        key={action}
                        disabled={why !== undefined}
                        reason={why}
                        onSelect={() => editFromMenu(action)}
                        data-testid={`line-${action}`}
                      >
                        {labelOf(action)}
                      </DropdownMenuItem>
                    );
                  })}
                  <DropdownMenuItem
                    disabled={whyNot("undo-review", targets, editing.ctx) !== null}
                    reason={reasonOf(whyNot("undo-review", targets, editing.ctx), "undo-review")}
                    onSelect={() => run("undo-review", targets)}
                    data-testid="line-undo-review"
                  >
                    {labelOf("undo-review")}
                  </DropdownMenuItem>
                  {editing.editTotal && (
                    <>
                      <DropdownMenuItem
                        disabled={editing.editTotal.why("selection", [...selected.values()]) !== undefined}
                        reason={editing.editTotal.why("selection", [...selected.values()])}
                        onSelect={() => editing.editTotal?.open("selection", [...selected.values()])}
                        data-testid="line-edit-total-selection"
                        data-tour="lines-edit-total"
                      >
                        {et["menu.selection"]}
                      </DropdownMenuItem>
                      <DropdownMenuItem
                        disabled={editing.editTotal.why("line", targets) !== undefined}
                        reason={editing.editTotal.why("line", targets)}
                        onSelect={() => editing.editTotal?.open("line", targets)}
                        data-testid="line-edit-total-line"
                      >
                        {et["menu.line"]}
                      </DropdownMenuItem>
                    </>
                  )}
                  {!selecting && (
                    <DropdownMenuItem
                      disabled={whyNot("restore-original", targets, editing.ctx) !== null}
                      reason={reasonOf(whyNot("restore-original", targets, editing.ctx), "restore-original")}
                      onSelect={() => run("restore-original", targets)}
                      data-testid="line-restore-original"
                    >
                      {labelOf("restore-original")}
                    </DropdownMenuItem>
                  )}
                  {selecting && panel && (
                    <DropdownMenuItem
                      disabled={panel.instructionsWhy !== undefined}
                      reason={panel.instructionsWhy}
                      onSelect={() => setInstructionFor([...selected.keys()])}
                      data-testid="selection-instruction"
                      data-tour="selection-instruction"
                    >
                      {sm.instruction}
                    </DropdownMenuItem>
                  )}
                </DropdownMenuContent>
              </DropdownMenu>
            </span>
            {selecting && (
              <Button
                variant="ghost"
                size="icon"
                className="size-8"
                onClick={() => {
                  setSelected(new Map());
                  // The bar and this button go away: the focus goes back to the grid, not to the page.
                  grid.current?.focus();
                }}
                aria-label={sm.clear}
                title={sm.clearHint}
                aria-keyshortcuts="Escape"
                data-testid="selection-clear"
              >
                <Icon name="close" size="sm" />
              </Button>
            )}
          </div>
        )}
        <div className="ml-auto flex items-center gap-1">
          {narrow && (
            <span className="sr-only" data-testid="lines-narrow">
              {pm.narrowColumns}
            </span>
          )}
          {panel && (
            <Button
              variant={panel.open ? "secondary" : "ghost"}
              size="sm"
              aria-pressed={panel.open}
              aria-controls="workspace-detail-panel"
              aria-label={pm.toggle}
              title={narrow ? `${pm.toggleHint}. ${pm.narrowColumns}` : pm.toggleHint}
              onClick={panel.onToggle}
              data-testid="lines-details"
              data-tour="lines-details"
            >
              <Icon name="view_sidebar" size="sm" /> <span className="hidden xl:inline">{pm.toggle}</span>
              <kbd className="hidden text-[10px] text-muted-foreground xl:inline">I</kbd>
            </Button>
          )}
          <DensityMenu density={view.density} onChange={view.setDensity} tour="lines-density" />
          <ColumnsMenu
            columns={OPTIONAL.filter((c) => amounts || c !== "originalValue").map((c) => ({
              id: c,
              label: g[`col.${c}`],
            }))}
            shown={view.shown}
            onToggle={view.toggle}
            tour="lines-columns"
          />
          <Button
            variant="ghost"
            size="sm"
            aria-expanded={help}
            aria-controls="lines-shortcuts"
            onClick={() => setHelp((h) => !h)}
            data-tour="lines-shortcuts"
          >
            <Icon name="keyboard" size="sm" /> <span className="hidden xl:inline">{e.shortcuts}</span>
          </Button>
        </div>
      </div>
      {message && (
        <div className="flex shrink-0 items-start gap-2">
          <div role="status" className="min-w-0 flex-1" data-testid="lines-message">
            <Banner error={message.error}>{message.text}</Banner>
          </div>
          {message.undo && (
            <Button
              variant="outline"
              size="sm"
              onClick={() => {
                message.undo?.();
                // The notice and this button go away: the focus goes back to the grid, not to the page.
                grid.current?.focus();
              }}
              data-testid="lines-undo"
            >
              <Icon name="undo" size="sm" /> {e.undo}
            </Button>
          )}
        </div>
      )}
      {help && (
        <ul
          id="lines-shortcuts"
          className="shrink-0 list-disc pl-6 text-xs text-muted-foreground"
          data-testid="lines-shortcuts"
        >
          {shortcuts.map((k) => (
            <li key={k}>{e[`shortcut.${k}`]}</li>
          ))}
          {canEdit && singleKeys && (
            <>
              <li>{sm["shortcut.zero"]}</li>
              <li>{sm["shortcut.restore"]}</li>
            </>
          )}
          {canEdit && <li>{cm.shortcut}</li>}
        </ul>
      )}
      {loadingRows ? (
        <p className="text-sm text-muted-foreground" aria-busy>
          {gm.loadingRow}
        </p>
      ) : (
        <DataGrid
          id={`lines-${prebillId}`}
          label={label}
          columns={columns}
          rowCount={layout.count}
          rowAt={rowAt}
          density={view.density}
          focus={focusOn}
          onFocusChange={onFocusChange}
          onKeyDown={onKeyDown}
          onRange={handleRange}
          onView={handleView}
          rowProps={(line) => ({
            "data-testid": "prebill-line",
            "data-state": line.state,
            "data-edited": line.edited ? "" : undefined,
            "aria-selected": canEdit ? selected.has(line.id) : undefined,
            className: cn(
              line.edited && "border-l-[3px] border-l-[var(--ds-foreground-warning)]",
              selected.has(line.id) && "bg-secondary",
              editing && sectionWhy && "text-muted-foreground",
            ),
          })}
          onRowDoubleClick={(line, _index, at) => {
            const id = columns[at]?.id;
            if (editing && isCellField(id)) startEdit(line, id, null);
          }}
          totals={totals}
          totalsTour="lines-totals"
          multiselectable={canEdit}
          loadingLabel={m.loadingLines}
          handle={grid}
          data-testid="prebill-lines"
          data-tour="lines-grid"
        />
      )}
      <p className="shrink-0 text-xs text-muted-foreground" data-tour={canEdit ? "lines-edit-hint" : undefined}>
        {canEdit ? e.editHint : m.gridHelp}
      </p>
      {/* Where the view is, always on screen in the page's footer. */}
      {layout.totalLines > 0 && (
        <DataFooter>
          <GridPager
            total={layout.totalLines}
            top={layout.lineAt(viewRows.top)}
            bottom={layout.lineAt(viewRows.bottom)}
            focusedLine={focusedSlot?.kind === "row" ? focusedSlot.line : null}
            rangeText={(from, to, total) => format(counting ? g.rangeCounting : g.range, { from, to, total })}
            onGo={goToLine}
            tour="lines-pager"
            reach={
              viewApi
                ? {
                    // Under a filter or a view sort a page is read only after the one before it, or before the one after it
                    // from the section's end (step 8b2b): a jump reaches at most FILTER_REACH pages past those whose cursors
                    // are known, either way. Descrição, and a count still growing, read only forward.
                    can: (line) => {
                      const slot = layout.at(layout.indexOfLine(line));
                      if (slot?.kind !== "row") return true;
                      const position = sections[slot.group]!;
                      const page = Math.floor(slot.offset / LINES_PAGE);
                      const known = cursors.get(String(position));
                      const furthest = known ? Math.max(0, ...known.keys()) : 0;
                      if (page <= furthest + FILTER_REACH) return true;
                      const last = ends?.lastPage(position) ?? null;
                      if (last === null) return false;
                      const back = backs.get(String(position));
                      const nearest = back && back.size > 0 ? Math.min(last, ...back.keys()) : last;
                      return page >= nearest - FILTER_REACH;
                    },
                    why: narrative || counting ? g.filterReachNarrative : g.filterReach,
                  }
                : undefined
            }
          />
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
      {panel?.open &&
        panel.host &&
        editing &&
        createPortal(
          <LinePanel
            prebillId={prebillId}
            instructionsRead={panelRead}
            matterId={editing.matterId}
            line={focused ?? null}
            formats={formats}
            editing={editing.ctx}
            busy={busy}
            amounts={amounts}
            currency={currency}
            hours={hours}
            date={date}
            category={(id) => (id ? (categories.get(id)?.name ?? "—") : "—")}
            instructionsWhy={panel.instructionsWhy}
            onRestore={(fields) => focused && void restore([latest.current.get(focused.id) ?? focused], fields)}
            onNarrative={(text) =>
              focused
                ? commitValue(latest.current.get(focused.id) ?? focused, "narrative", { narrative: text })
                : Promise.resolve({ ok: false, quiet: true, message: "" })
            }
          />,
          panel.host,
        )}
    </div>
  );
}

const NONE: ReadonlySet<string> = new Set();

/** The grid's border and its vertical scrollbar, which the columns never get. */
const GRID_CHROME = 18;

/**
 * The columns that fit `width` (null: no limit, the panel is closed or over the grid): the fewest steps of `fit` (see ColumnContext)
 * whose columns' widths add up to no more than the width. Below the last step's width the grid scrolls, which only a very narrow
 * workspace reaches (the page opens the panel as a dialog then).
 */
function fitColumns<T extends { width: number }>(
  at: (fit: number) => T[],
  width: number | null,
): { columns: T[]; fit: number } {
  let columns = at(0);
  if (width === null || width <= 0) return { columns, fit: 0 };
  for (let fit = 0; fit <= 4; fit++) {
    columns = fit === 0 ? columns : at(fit);
    if (columns.reduce((sum, c) => sum + c.width, 0) + GRID_CHROME <= width) return { columns, fit };
  }
  return { columns, fit: 4 };
}

/** The justification of a cut, asked under its cell (§4.2, `timeExpense.justifyBillableCuts`): Enter saves both, Esc drops the cut. */
function JustifyPrompt({
  e,
  onSave,
  onCancel,
}: {
  e: EditMessages;
  onSave: (justification: string) => void;
  onCancel: () => void;
}) {
  const [text, setText] = useState("");
  return (
    <div className="flex w-72 flex-col gap-1">
      <p>{e.justifyTitle}</p>
      <Input
        aria-label={e.justifyLabel}
        aria-description={e.justifyHint}
        placeholder={e.justifyLabel}
        className="h-7 text-xs"
        value={text}
        maxLength={2000}
        autoFocus
        onChange={(ev) => setText(ev.target.value)}
        onKeyDown={(ev) => {
          if (ev.key === "Enter" && text.trim()) {
            ev.preventDefault();
            onSave(text.trim());
          } else if (ev.key === "Escape") {
            ev.preventDefault();
            onCancel();
          }
        }}
        data-testid="cell-justification"
      />
      <p className="text-muted-foreground">{e.justifyHint}</p>
    </div>
  );
}

/** A toolbar act; disabled, it says why (as a tooltip and to screen readers). */
/**
 * One act of the toolbar or selection bar: a short visible label (or only its icon, with a tooltip) and the full act as its accessible
 * name; the key that does the same is a chip beside the label once the bar has room (a container query on the toolbar, so the panel
 * beside the grid counts), hidden from screen readers, which get it as `aria-keyshortcuts`. Disabled, the reason is its tooltip and
 * its description.
 */
function ActButton({
  text,
  label = text,
  icon,
  busy,
  why,
  onClick,
  testId,
  kbd,
  keys = kbd,
  iconOnly = false,
  compact = false,
  hint,
}: {
  text: string;
  /** The accessible name, when the label is short. */
  label?: string;
  icon: string;
  busy: boolean;
  why: string | undefined;
  onClick: () => void;
  testId: string;
  /** The key, as the chip shows it. */
  kbd?: string;
  /** The keys for `aria-keyshortcuts` (default: the chip). */
  keys?: string;
  iconOnly?: boolean;
  /** Only the icon (and the label as tooltip) while the toolbar is under 880 px. */
  compact?: boolean;
  /** The tooltip when enabled (an icon-only button always has one). */
  hint?: string;
}) {
  const whyId = useId();
  return (
    <>
      <Button
        variant="outline"
        size={iconOnly ? "icon" : "sm"}
        className={iconOnly ? "size-8" : "px-2"}
        disabled={busy || why !== undefined}
        title={why ?? hint ?? (compact ? label : undefined)}
        aria-label={label}
        aria-keyshortcuts={keys}
        aria-describedby={why ? whyId : undefined}
        onClick={onClick}
        data-testid={testId}
      >
        <Icon name={icon} size="sm" />
        {!iconOnly && <span className={compact ? "hidden @min-[880px]:inline" : undefined}>{text}</span>}
        {kbd && !iconOnly && (
          <kbd aria-hidden className="hidden text-[10px] text-muted-foreground @min-[960px]:inline">
            {kbd}
          </kbd>
        )}
      </Button>
      {why && (
        <span id={whyId} hidden>
          {why}
        </span>
      )}
    </>
  );
}

/** `value` once it has stayed the same for `ms` (a live region that speaks when the selection rests). */
/** How many pages past the furthest one read a jump may go under a filter (each one request, in order). */
const FILTER_REACH = 5;

/** The grid's sortable columns and the view-sort field each sorts by (line-filter.ts `LINE_SORTS`). */
const GRID_SORT: Record<string, string> = {
  day: "day",
  worked: "workedHours",
  billable: "billableHours",
  value: "value",
  situation: "state",
};

/** `path` with more query parameters (`extra`, already encoded), or as it is when there are none. */
function withQuery(path: string, extra: string): string {
  return extra ? `${path}${path.includes("?") ? "&" : "?"}${extra}` : path;
}

function useSettledValue(value: string, ms: number): string {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(value), ms);
    return () => clearTimeout(timer);
  }, [value, ms]);
  return settled;
}

type ColumnContext = {
  /** A sortable column's header as a sort button (a section's view sort, step 8b1); absent: plain headers. */
  sortHeader?: (column: string, header: ReactNode, label: string) => ReactNode;
  g: GridLineMessages;
  m: PrebillMessages;
  e: EditMessages;
  format: (text: string, values: Record<string, string>) => string;
  date: (iso: string) => string;
  longDate: (iso: string) => string;
  money: (value: number, currency: string) => string;
  number: (value: number, digits?: number) => string;
  hours: (minutes: number) => string;
  amounts: boolean;
  currency: string;
  categories: ReadonlyMap<string, Category>;
  shown: ReadonlySet<string>;
  /**
   * How far the columns give way to the detail panel (§2.4; 0 with it closed): 1 hides the optional ones, 2 Cat. and Taxa too, 3 Trab.
   * and Situação too (the panel shows them for the focused line; a non-billable line stays struck through), 4 narrows the text columns.
   */
  fit: number;
  selectable: boolean;
  matterCode: (position: number) => string;
  offsetOf: (index: number) => number;
  selection: { has: (id: string) => boolean; toggle: (line: PrebillLine) => void; disabled: boolean };
  editable: (line: PrebillLine) => boolean;
  /** An editable column's cell: its editor while editing, what is saving, a refusal or a question under it; else `view`. */
  edit: (line: PrebillLine, index: number, field: CellField, view: ReactNode) => ReactNode;
  /** "Original: …" when the line's field in this column differs from its original (ux-v2 §8). */
  was: (line: PrebillLine, column: string) => string | undefined;
  /** The edited mark of a line: what changed, and the ↺ per field. */
  marks: (line: PrebillLine) => ReactNode;
};

/**
 * A partial page's continuation added to what the page already holds: a line an edit moved in the view's sort between the two
 * requests can come back in both, so it is kept once (the first time).
 */
function appendNew(have: readonly PrebillLine[], more: readonly PrebillLine[]): PrebillLine[] {
  const seen = new Set(have.map((l) => l.id));
  return [...have, ...more.filter((l) => !seen.has(l.id))];
}

const struck = (line: PrebillLine) => (line.state === "NonBillable" ? "line-through text-muted-foreground" : undefined);

/** The grid's columns in the order of §3, with the optional ones the User turned on. */
function buildColumns(c: ColumnContext): GridColumn<PrebillLine>[] {
  const { g, m, e, format, hours, money, number } = c;
  const lineCurrency = (line: PrebillLine) => line.rateCurrency ?? c.currency;
  // An editable cell says so to the pointer (a text cursor) and hovers like a field.
  const editableClass = (line: PrebillLine, extra?: string) =>
    cn(extra, c.editable(line) && "cursor-text hover:bg-secondary/60") || undefined;
  const time = (minutes: number | null) => (minutes === null ? "" : hours(minutes));

  const columns: (ChangedColumn<PrebillLine> | false)[] = [
    c.selectable && {
      id: "sel",
      header: <span className="sr-only">{g["col.sel"]}</span>,
      title: g["col.sel"],
      width: 26,
      align: "center",
      cell: (line) => (
        <Checkbox
          aria-label={format(e.selectLine, { day: c.longDate(line.day) })}
          checked={c.selection.has(line.id)}
          disabled={c.selection.disabled || line.kind !== "Time"}
          onChange={() => c.selection.toggle(line)}
          className="size-3.5"
          data-testid="line-select"
        />
      ),
    },
    {
      id: "ord",
      header: g["col.ord"],
      title: g["col.ord.title"],
      width: 44,
      align: "end",
      cell: (_line, index) => <span className="text-muted-foreground">{c.offsetOf(index) + 1}</span>,
    },
    {
      id: "marks",
      header: (
        <span aria-hidden data-tour="lines-marks">
          ●
        </span>
      ),
      title: g["col.marks.title"],
      width: 34,
      align: "center",
      cell: (line) => (
        <span className="flex gap-0.5">
          {line.edited && c.marks(line)}
          {reviewStates(line.reviewState).billingReview === "Reviewed" && (
            <span className="font-bold text-success" title={g.markReviewed} data-testid="line-reviewed">
              <span aria-hidden>✓</span>
              <span className="sr-only">{g.markReviewed}</span>
            </span>
          )}
        </span>
      ),
    },
    c.shown.has("matter") && {
      id: "matter",
      header: g["col.matter"],
      width: 90,
      cell: (line) => <span className="truncate">{c.matterCode(line.matterPosition)}</span>,
    },
    {
      id: "day",
      header: c.sortHeader?.("day", g["col.day"], g["col.day"]) ?? g["col.day"],
      width: 62,
      cellClassName: (line) => editableClass(line),
      cell: (line, index) => c.edit(line, index, "day", c.date(line.day)),
      cellTitle: (line) => c.longDate(line.day),
      changed: (line) => c.was(line, "day"),
    },
    {
      id: "billedAs",
      header: g["col.billedAs"],
      title: g["col.billedAs.title"],
      width: c.fit >= 4 ? 96 : 118,
      flex: 1,
      cellClassName: (line) => editableClass(line),
      cell: (line, index) => {
        if (!line.billedAs) return c.edit(line, index, "billedAs", "");
        const [initials, ...rest] = line.billedAs.split(" · ");
        const other = line.workedBy && line.professionalId && line.professionalId !== line.billedAsId;
        return c.edit(
          line,
          index,
          "billedAs",
          <span className="truncate" data-testid="line-billed-as">
            <b>{initials}</b> {rest.join(" · ")}
            {other && (
              <span className="ml-1 text-[10px] text-muted-foreground" data-testid="line-worked-by">
                {format(g.workedBy, { initials: line.workedBy!.split(" · ")[0]! })}
              </span>
            )}
          </span>,
        );
      },
      cellTitle: (line) =>
        line.billedAs && line.workedBy && line.professionalId !== line.billedAsId
          ? format(g.workedByTitle, { billedAs: line.billedAs, worker: line.workedBy })
          : (line.billedAs ?? undefined),
      changed: (line) => c.was(line, "billedAs"),
    },
    c.fit < 2 && {
      id: "cat",
      header: g["col.cat"],
      title: g["col.cat.title"],
      width: 50,
      cell: (line) => (line.categoryId ? (c.categories.get(line.categoryId)?.code ?? "") : ""),
      cellTitle: (line) => (line.categoryId ? c.categories.get(line.categoryId)?.name : undefined),
    },
    {
      id: "activity",
      header: g["col.activity"],
      width: c.fit >= 4 ? 96 : 118,
      flex: 1,
      cellClassName: (line) => editableClass(line),
      cell: (line, index) =>
        c.edit(
          line,
          index,
          "activity",
          <span className="truncate" data-testid="line-activity">
            {line.activityType ?? ""}
          </span>,
        ),
      cellTitle: (line) => line.activityType ?? undefined,
      changed: (line) => c.was(line, "activity"),
    },
    {
      id: "narrative",
      header: g["col.narrative"],
      width: c.fit >= 4 ? 120 : 170,
      flex: 2,
      wrap: true,
      cellClassName: (line) => editableClass(line, struck(line)),
      cell: (line, index) => {
        const text = line.kind === "Time" ? (line.narrative ?? "") : kindLabel(line, m, format, c.longDate);
        const correction = c.amounts ? correctionOf(line.instalment) : null;
        return c.edit(
          line,
          index,
          "narrative",
          <span className="flex min-w-0 items-center gap-1" data-testid="line-narrative">
            <span data-wrap className="block min-w-0 truncate">
              {text}
            </span>
            {correction && (
              <CorrectionMemory correction={correction} currency={correction.currency ?? lineCurrency(line)} />
            )}
          </span>,
        );
      },
      cellTitle: (line) => (line.kind === "Time" ? (line.narrative ?? undefined) : undefined),
      changed: (line) => c.was(line, "narrative"),
    },
    c.fit < 3 && {
      id: "worked",
      header: c.sortHeader?.("worked", g["col.worked"], g["col.worked.title"]) ?? g["col.worked"],
      title: g["col.worked.title"],
      width: 50,
      align: "end",
      cell: (line) => time(line.workedMinutes),
    },
    {
      id: "billable",
      header: c.sortHeader?.("billable", g["col.billable"], g["col.billable.title"]) ?? g["col.billable"],
      title: g["col.billable.title"],
      width: 58,
      align: "end",
      cellClassName: (line) => editableClass(line, struck(line)),
      cell: (line, index) => {
        const above = line.minutes !== null && line.workedMinutes !== null && line.minutes > line.workedMinutes;
        return c.edit(
          line,
          index,
          "billable",
          <span className={cn(above && "font-semibold text-destructive")} data-testid="line-minutes">
            {above && <span aria-hidden>▲</span>}
            {line.minutes === null ? "—" : hours(line.minutes)}
          </span>,
        );
      },
      cellTitle: (line) =>
        line.minutes !== null && line.workedMinutes !== null && line.minutes > line.workedMinutes
          ? format(g.aboveWorked, { worked: hours(line.workedMinutes) })
          : undefined,
      changed: (line) => c.was(line, "billable"),
    },
    {
      id: "productive",
      header: g["col.productive"],
      title: g["col.productive.title"],
      width: 50,
      align: "end",
      cellClassName: (line) => editableClass(line),
      cell: (line, index) =>
        c.edit(line, index, "productive", <span data-testid="line-productive">{time(line.productiveMinutes)}</span>),
      changed: (line) => c.was(line, "productive"),
    },
    c.amounts &&
      c.fit < 2 && {
        id: "rate",
        header: g["col.rate"],
        title: g["col.rate.title"],
        width: 62,
        align: "end",
        cell: (line) => (line.rate === null ? "" : number(line.rate, 2)),
        cellTitle: (line) => (line.rate === null ? undefined : money(line.rate, lineCurrency(line))),
      },
    c.amounts && {
      id: "value",
      header: c.sortHeader?.("value", g["col.value"], g["col.value"]) ?? g["col.value"],
      width: 80,
      align: "end",
      cellClassName: struck,
      cell: (line) =>
        line.value === null
          ? ""
          : lineCurrency(line) !== c.currency
            ? money(line.value, lineCurrency(line))
            : number(line.value, 2),
      cellTitle: (line) => {
        if (line.value === null) return undefined;
        const parts = [money(line.value, lineCurrency(line))];
        if (line.factor !== 1 && lineCurrency(line) !== c.currency)
          parts.push(
            format(m.lineConverted, {
              rate: String(line.factor),
              amount: money(convertedValue(line.value, line.factor), c.currency),
            }),
          );
        return parts.join(" · ");
      },
      changed: (line) => c.was(line, "value"),
    },
    c.fit < 3 && {
      id: "situation",
      header: c.sortHeader?.("situation", g["col.situation"], g["col.situation"]) ?? g["col.situation"],
      width: 72,
      cell: (line) =>
        line.state === "NonBillable" ? (
          <Badge tone="neutral" className="px-1.5 py-0 text-[10px]" title={g.nonBillable}>
            <span aria-hidden>{g.nonBillableShort}</span>
            <span className="sr-only">{g.nonBillable}</span>
          </Badge>
        ) : (
          <span className="text-muted-foreground">{g.billable}</span>
        ),
      changed: (line) => c.was(line, "situation"),
    },
    c.shown.has("worker") && {
      id: "worker",
      header: g["col.worker"],
      width: 140,
      cell: (line) => <span className="truncate">{line.workedBy ?? ""}</span>,
      cellTitle: (line) => line.workedBy ?? undefined,
    },
    c.shown.has("invoiceCategory") && {
      id: "invoiceCategory",
      header: g["col.invoiceCategory"],
      width: 110,
      cell: (line) => (line.invoiceCategoryId ? (c.categories.get(line.invoiceCategoryId)?.code ?? "") : ""),
      cellTitle: (line) => (line.invoiceCategoryId ? c.categories.get(line.invoiceCategoryId)?.name : undefined),
    },
    c.shown.has("approval") && {
      id: "approval",
      header: g["col.approval"],
      width: 90,
      cell: (line) => {
        const value = reviewStates(line.reviewState).approval;
        return value ? reviewLabel(m, "approval", value) : "";
      },
    },
    c.shown.has("billingReview") && {
      id: "billingReview",
      header: g["col.billingReview"],
      width: 120,
      cell: (line) => {
        const value = reviewStates(line.reviewState).billingReview;
        return value ? reviewLabel(m, "billingReview", value) : "";
      },
    },
    c.amounts &&
      c.shown.has("originalValue") && {
        id: "originalValue",
        header: g["col.originalValue"],
        width: 90,
        align: "end",
        cell: (line) => {
          const value = line.edited && line.originalValue !== null ? line.originalValue : line.value;
          return value === null ? "" : number(value, 2);
        },
      },
    c.shown.has("id") && {
      id: "id",
      header: g["col.id"],
      width: 80,
      cell: (line) => <span className="truncate font-mono text-[10px]">{line.id.slice(0, 8)}</span>,
      cellTitle: (line) => line.id,
    },
  ];
  return columns.filter((x): x is ChangedColumn<PrebillLine> => x !== false).map(markChanged);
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
    const text = a?.late
      ? m.kindMinimumLate
      : line.value !== null && line.value < 0
        ? a?.variant === "MinimumDiscount"
          ? m.kindMinimumDiscount
          : m.kindMinimumAdjustment
        : line.value !== null || a?.variant === "Plain"
          ? m.kindMinimumComplement
          : m.kindMinimumAdjustment;
    return format(text, { period: period(a?.period ?? null) });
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

/** "1 lançamento" or "{n} lançamentos", in the totals row or a Matter's title row. */
function linesText(
  g: GridLineMessages,
  format: (text: string, values: Record<string, string>) => string,
  count: (value: number) => string,
  n: number,
  where: "totals" | "group",
): string {
  if (n === 1) return where === "totals" ? g.totalsLinesOne : g.groupLinesOne;
  return format(where === "totals" ? g.totalsLines : g.groupLines, { n: count(n) });
}
