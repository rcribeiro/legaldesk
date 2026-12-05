import { Dialog as Radix } from "radix-ui";
import { useEffect, useState, type ReactNode } from "react";

import { useApiClient } from "@/api/http";
import type { CellOutcome } from "@/components/grid/use-cell-commit";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { reviewStates, type LineHistoryChange, type LineHistoryRow, type PrebillLine } from "./api";
import { changeMessages } from "./change-messages";
import { editMessages } from "./edit-messages";
import { gridLineMessages } from "./grid-messages";
import type { PrebillInstruction } from "./instructions";
import { changeIn, originalText, restoreFieldWhyNot, type OriginalFormats, type RestoreField } from "./line-changes";
import { whyNot, type EditContext } from "./line-edits";
import { prebillMessages } from "./messages";
import { actionLabel, fieldLabel, historyValue, sourceLabel } from "./line-history";
import { panelMessages } from "./panel-messages";
import { useAppendPages } from "./use-keyset";

/** The Narrative's limit, the Time Entry's (`TimeEntry.NarrativeMaxLength`). */
const NARRATIVE_MAX = 4000;

/**
 * How long the focus must rest on a line before the panel reads its instructions and history (#320 review): holding ↓ through the grid
 * then costs nothing on the server, whatever the key repeat; the fields come from the grid and show at once.
 */
const SETTLE_MS = 200;

/** False until `ms` have passed since the component mounted (it remounts per line), so a line passed over is never read. */
function useSettled(ms: number): boolean {
  const [settled, setSettled] = useState(false);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(true), ms);
    return () => clearTimeout(timer);
  }, [ms]);
  return settled;
}

/** The two tabs of the panel (docs/specs/prebill-review-ux-v2.md §2.4). */
export type PanelTab = "line" | "case";

/** Puts focus back on the Detalhes toggle the panel came from (WCAG 2.4.3), after the panel has gone. */
function focusToggle() {
  requestAnimationFrame(() => document.querySelector<HTMLElement>("[data-tour='lines-details']")?.focus());
}

/**
 * The review workspace's detail panel (docs/specs/prebill-review-ux-v2.md §2.4): 320 px on the right of the grid, beside it and never
 * instead of it (§9.8), so the grid keeps its place, focus and selection. Two tabs: **Lançamento** (the focused line, filled by the grid
 * through `lineHost`) and **Caso** (`caseContent`). Its body scrolls on its own, as the navigator; the page never scrolls. When the
 * workspace is too narrow for both (`modal`), it is a dialog on the right instead: focus moves into it and stays there, Esc or ✕ close
 * it, and focus goes back to Detalhes.
 */
export function DetailPanel({
  modal,
  tab,
  onTab,
  onClose,
  lineHost,
  caseContent,
}: {
  modal: boolean;
  tab: PanelTab;
  onTab: (tab: PanelTab) => void;
  onClose: () => void;
  /** The element the grid fills with the Lançamento tab (a portal, so the grid keeps owning the line and its saves). */
  lineHost: (element: HTMLDivElement | null) => void;
  caseContent: ReactNode;
}) {
  const { m: p } = useI18n(panelMessages);
  const close = () => {
    onClose();
    focusToggle();
  };
  const body = (
    <>
      <div className="flex shrink-0 items-center gap-1 border-b px-2">
        <div role="tablist" aria-label={p.tabs} className="flex flex-1">
          {(["line", "case"] as const).map((t) => (
            <button
              key={t}
              type="button"
              role="tab"
              id={`detail-tab-${t}`}
              aria-selected={tab === t}
              aria-controls={`detail-tabpanel-${t}`}
              className={cn(
                "-mb-px border-b-2 px-3 py-1.5 text-sm",
                tab === t
                  ? "border-primary font-semibold text-foreground"
                  : "border-transparent text-muted-foreground hover:text-foreground",
              )}
              onClick={() => onTab(t)}
              data-testid={`detail-tab-${t}`}
              data-tour={t === "case" ? "detail-tab-case" : "detail-tab-line"}
            >
              {t === "line" ? p.tabLine : p.tabCase}
            </button>
          ))}
        </div>
        <Button
          variant="ghost"
          size="sm"
          onClick={close}
          aria-label={p.close}
          title={p.close}
          data-testid="detail-close"
        >
          <Icon name="close" size="sm" />
        </Button>
      </div>
      <div
        id={`detail-tabpanel-${tab}`}
        role="tabpanel"
        aria-labelledby={`detail-tab-${tab}`}
        className="min-h-0 flex-1 overflow-y-auto px-3 py-2"
      >
        {tab === "line" ? <div ref={lineHost} /> : caseContent}
      </div>
    </>
  );
  if (modal) {
    return (
      <Radix.Root open onOpenChange={(open) => !open && onClose()}>
        <Radix.Portal>
          <Radix.Overlay className="fixed inset-0 z-50 bg-[color-mix(in_srgb,var(--ds-background-backdrop)_30%,transparent)]" />
          <Radix.Content
            id="workspace-detail-panel"
            aria-describedby={undefined}
            className="fixed inset-y-0 right-0 z-50 flex w-full max-w-sm flex-col border-l bg-background shadow-lg"
            data-testid="detail-panel"
            data-tour="detail-panel"
            data-modal=""
            onCloseAutoFocus={(e) => {
              e.preventDefault();
              focusToggle();
            }}
          >
            <Radix.Title className="sr-only">{p.label}</Radix.Title>
            {body}
          </Radix.Content>
        </Radix.Portal>
      </Radix.Root>
    );
  }
  return (
    <aside
      id="workspace-detail-panel"
      aria-label={p.label}
      className="flex min-h-0 w-80 shrink-0 flex-col border-l bg-background"
      data-testid="detail-panel"
      data-tour="detail-panel"
      onKeyDown={(e) => {
        if (e.key === "Escape" && !(e.target as HTMLElement).closest("textarea, input, select, [role=combobox]")) {
          e.preventDefault();
          close();
        }
      }}
    >
      {body}
    </aside>
  );
}

/** What the Lançamento tab needs from the grid: the line, how originals read, and the grid's own saves. */
export type LinePanelProps = {
  prebillId: string;
  matterId: string;
  line: PrebillLine | null;
  formats: OriginalFormats;
  /** The section's edit rules; null when the grid is read-only. */
  editing: EditContext | null;
  busy: boolean;
  amounts: boolean;
  currency: string;
  hours: (minutes: number) => string;
  date: (iso: string) => string;
  category: (id: string | null) => string;
  /** Why the User can't write this section's instructions (undefined: they can). */
  instructionsWhy: string | undefined;
  /** Bumped when instructions were added elsewhere (the selection bar's Instrução…): the list is read again, nothing else resets. */
  instructionsRead?: number;
  onRestore: (fields?: RestoreField[]) => void;
  /** Saves the Narrative through the line's queue, as its cell does. */
  onNarrative: (text: string) => Promise<CellOutcome>;
};

/**
 * The Lançamento tab (§2.4): each field with its current value and, when it differs, "era {original}" with a ↺ that puts that field
 * back (replacing LegalDesk 12's "Histórico de edição"); the whole Narrative to edit (Ctrl+Enter saves); the line's instructions with
 * an add box; its history, 20 at a time. Every amount only with `billing.view-amounts`.
 */
export function LinePanel(props: LinePanelProps) {
  const { line } = props;
  const { m: p } = useI18n(panelMessages);
  if (!line) {
    return (
      <p className="text-sm text-muted-foreground" data-testid="detail-no-line">
        {p.noLine}
      </p>
    );
  }
  // A new line, or the same line saved again: the editors start from what the server answered.
  return <LineDetails key={line.id} {...props} line={line} />;
}

function LineDetails({
  prebillId,
  matterId,
  line,
  formats,
  editing,
  busy,
  amounts,
  currency,
  hours,
  date,
  category,
  instructionsWhy,
  instructionsRead = 0,
  onRestore,
  onNarrative,
}: LinePanelProps & { line: PrebillLine }) {
  const { m: p, format } = useI18n(panelMessages);
  const { m, money } = useI18n(prebillMessages);
  const { m: c } = useI18n(changeMessages);
  const { m: e } = useI18n(editMessages);
  const { m: g } = useI18n(gridLineMessages);
  const time = line.kind === "Time" || line.kind === "TimeInFixedFee";
  const settled = useSettled(SETTLE_MS);
  const states = reviewStates(line.reviewState);
  const label = (kind: "approval" | "billingReview", value: string | null) => {
    if (!value) return "—";
    const key = `${kind}.${value}` as keyof typeof m;
    return key in m ? m[key] : value;
  };
  const minutes = (value: number | null) => (value === null ? "—" : hours(value));
  const fields: { column: string; label: string; value: string; testId: string }[] = [
    { column: "day", label: c["field.day"], value: date(line.day), testId: "day" },
    { column: "billedAs", label: g["col.billedAs"], value: line.billedAs ?? "—", testId: "billedAs" },
    ...(line.workedBy && line.professionalId !== line.billedAsId
      ? [{ column: "worker", label: p.workedBy, value: line.workedBy, testId: "worker" }]
      : []),
    { column: "cat", label: p.category, value: category(line.categoryId), testId: "category" },
    { column: "activity", label: c["field.activityType"], value: line.activityType ?? "—", testId: "activity" },
    { column: "worked", label: g["col.worked.title"], value: minutes(line.workedMinutes), testId: "worked" },
    { column: "billable", label: c["field.billableMinutes"], value: minutes(line.minutes), testId: "billable" },
    {
      column: "productive",
      label: c["field.productiveMinutes"],
      value: minutes(line.productiveMinutes),
      testId: "productive",
    },
    ...(amounts
      ? [
          {
            column: "rate",
            label: g["col.rate.title"],
            value: line.rate === null ? "—" : money(line.rate, line.rateCurrency ?? currency),
            testId: "rate",
          },
          {
            column: "value",
            label: c["field.value"],
            value: line.value === null ? "—" : money(line.value, currency),
            testId: "value",
          },
        ]
      : []),
    {
      column: "situation",
      label: p.state,
      value: line.state === "NonBillable" ? c.nonBillable : c.billable,
      testId: "situation",
    },
  ];
  const whole = editing ? whyNot("restore-original", [line], editing) : "not-reviewer";
  return (
    <div className="flex flex-col gap-4 text-sm" data-testid="detail-line">
      <section aria-labelledby="detail-line-fields" className="flex flex-col gap-1">
        <h3 id="detail-line-fields" className="text-xs font-semibold text-muted-foreground uppercase">
          {format(p.lineOf, { day: date(line.day) })}
        </h3>
        {!time && <p className="text-xs text-muted-foreground">{p.notTime}</p>}
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5" data-tour="detail-fields">
          {fields.map((f) => {
            const change = changeIn(line, f.column);
            const why = change ? (editing ? restoreFieldWhyNot(line, change, editing) : "not-reviewer") : null;
            const reason =
              why === null ? undefined : why === "follows-fields" ? c["why.follows-fields"] : e[`why.${why}`];
            return (
              <div key={f.column} className="contents" data-testid={`detail-field-${f.testId}`}>
                <dt className="text-xs text-muted-foreground">{f.label}</dt>
                <dd className={cn("min-w-0 tabular-nums", change && "text-[var(--ds-foreground-warning)]")}>
                  <span className="break-words">{f.value}</span>
                  {change && (
                    <span className="flex flex-wrap items-center gap-1 text-xs text-muted-foreground">
                      <span data-testid="detail-was">
                        {format(p.was, { value: originalText(line, change.field, formats) })}
                      </span>
                      {change.restore && (
                        <Button
                          variant="ghost"
                          size="sm"
                          className="h-5 px-1"
                          disabled={busy || why !== null}
                          title={reason ?? c.restoreFieldHint}
                          aria-label={format(p.restoreField, { field: f.label })}
                          onClick={() => change.restore && onRestore([change.restore])}
                          data-testid="detail-restore-field"
                        >
                          <Icon name="undo" size="sm" />
                        </Button>
                      )}
                    </span>
                  )}
                </dd>
              </div>
            );
          })}
          {time && (
            <>
              <dt className="text-xs text-muted-foreground">{p.approval}</dt>
              <dd data-testid="detail-approval">{label("approval", states.approval)}</dd>
              <dt className="text-xs text-muted-foreground">{p.billingReview}</dt>
              <dd data-testid="detail-billing-review">{label("billingReview", states.billingReview)}</dd>
            </>
          )}
        </dl>
        {line.edited ? (
          <span title={whole ? e[`why.${whole}`] : undefined} className="self-start">
            <Button
              variant="outline"
              size="sm"
              className="mt-1"
              disabled={busy || whole !== null}
              onClick={() => onRestore()}
              data-testid="detail-restore-line"
              data-tour="detail-restore-line"
            >
              <Icon name="restart_alt" size="sm" /> {c.restoreLine} <kbd className="text-[10px]">O</kbd>
            </Button>
          </span>
        ) : (
          time && <p className="text-xs text-muted-foreground">{p.unchanged}</p>
        )}
      </section>

      {time && (
        <NarrativeEditor
          line={line}
          why={editing ? whyNot("edit-narrative", [line], editing) : "not-reviewer"}
          onSave={onNarrative}
        />
      )}
      {time && (
        <LineInstructions
          prebillId={prebillId}
          matterId={matterId}
          lineId={line.id}
          why={instructionsWhy}
          settled={settled}
          read={instructionsRead}
        />
      )}
      {time && (
        // Read again after every save of the entry (its version moves), newest first.
        <LineHistory
          key={line.entryVersion ?? ""}
          prebillId={prebillId}
          lineId={line.id}
          hours={hours}
          date={date}
          settled={settled}
        />
      )}
    </div>
  );
}

/** The whole Narrative in a box (§2.4): Ctrl+Enter or the button saves it through the line's queue, as its cell does. */
function NarrativeEditor({
  line,
  why,
  onSave,
}: {
  line: PrebillLine;
  why: ReturnType<typeof whyNot> | "not-reviewer";
  onSave: (text: string) => Promise<CellOutcome>;
}) {
  const { m: p, format, count } = useI18n(panelMessages);
  const { m: e } = useI18n(editMessages);
  // The draft survives a save of the line by anyone (the line's version moves): it follows the saved text only while untouched.
  const saved = line.narrative ?? "";
  const [base, setBase] = useState(saved);
  const [text, setText] = useState(saved);
  if (saved !== base) {
    setBase(saved);
    if (text === base) setText(saved);
  }
  const [state, setState] = useState<{ saving: boolean; error: string | null }>({ saving: false, error: null });
  const reason = why ? e[`why.${why}`] : undefined;
  const changed = text.trim() !== (line.narrative ?? "").trim();
  async function save() {
    if (!changed || reason || state.saving || !text.trim()) return;
    setState({ saving: true, error: null });
    const outcome = await onSave(text.trim());
    setState({ saving: false, error: outcome.ok || outcome.quiet ? null : outcome.message });
  }
  return (
    <section aria-labelledby="detail-narrative" className="flex flex-col gap-1" data-tour="detail-narrative">
      <label
        id="detail-narrative"
        htmlFor="detail-narrative-text"
        className="text-xs font-semibold text-muted-foreground uppercase"
      >
        {p.narrative}
      </label>
      <Textarea
        id="detail-narrative-text"
        rows={5}
        maxLength={NARRATIVE_MAX}
        value={text}
        readOnly={reason !== undefined}
        aria-describedby="detail-narrative-hint"
        onChange={(ev) => setText(ev.target.value)}
        // Leaving the box saves, as a grid cell does, so moving to another line or tab never drops what was typed.
        onBlur={() => void save()}
        onKeyDown={(ev) => {
          if (ev.key === "Enter" && (ev.ctrlKey || ev.metaKey)) {
            ev.preventDefault();
            ev.stopPropagation();
            void save();
          }
        }}
        data-testid="detail-narrative"
      />
      <p id="detail-narrative-hint" className="text-xs text-muted-foreground">
        {reason ?? p.narrativeHint}{" "}
        <span className="tabular-nums">
          {format(p.narrativeCount, { n: count(text.length), max: count(NARRATIVE_MAX) })}
        </span>
      </p>
      {state.error && (
        <p role="alert" className="text-xs text-destructive" data-testid="detail-narrative-error">
          {state.error}
        </p>
      )}
      {!reason && (
        <Button
          size="sm"
          className="self-start"
          disabled={!changed || !text.trim() || state.saving}
          onClick={() => void save()}
          data-testid="detail-narrative-save"
        >
          {p.narrativeSave}
        </Button>
      )}
    </section>
  );
}

/** The line's billing instructions (§2.4; prebill-review §3.7, level Line), oldest first, with a box to add one. */
function LineInstructions({
  prebillId,
  matterId,
  lineId,
  why,
  settled,
  read,
}: {
  prebillId: string;
  matterId: string;
  lineId: string;
  why: string | undefined;
  /** The focus rested on the line: read its instructions (§11). */
  settled: boolean;
  /** Instructions added from elsewhere: read the list again. */
  read: number;
}) {
  const api = useApiClient();
  const { m: p, format, dateTime } = useI18n(panelMessages);
  const { m } = useI18n(prebillMessages);
  const [version, setVersion] = useState(0);
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<{ error: boolean; text: string } | null>(null);
  const path = `/api/prebills/${prebillId}/instructions?matterId=${matterId}&lineId=${lineId}&level=Line`;
  return (
    <section aria-labelledby="detail-instructions" className="flex flex-col gap-1" data-tour="detail-instructions">
      <h3 id="detail-instructions" className="text-xs font-semibold text-muted-foreground uppercase">
        {p.instructions}
      </h3>
      <InstructionList
        key={`${version}-${read}`}
        path={settled ? path : null}
        empty={p.instructionsEmpty}
        by={(i) => format(p.instructionBy, { by: i.createdBy, at: dateTime(i.createdAt) })}
        loadMore={m.loadMore}
      />
      {why ? (
        <p className="flex items-center gap-1 text-xs text-muted-foreground" data-testid="detail-instructions-why">
          <Icon name="lock" size="sm" /> {why}
        </p>
      ) : (
        <>
          <label htmlFor="detail-instruction-text" className="sr-only">
            {p.instructionLabel}
          </label>
          <Textarea
            id="detail-instruction-text"
            rows={2}
            maxLength={4000}
            placeholder={p.instructionLabel}
            value={text}
            onChange={(ev) => setText(ev.target.value)}
            data-testid="detail-instruction-text"
          />
          <Button
            variant="outline"
            size="sm"
            className="self-start"
            disabled={busy || !text.trim()}
            onClick={async () => {
              setBusy(true);
              const r = await api.post<PrebillInstruction[]>(
                `/api/prebills/${prebillId}/instructions`,
                { level: "Line", kind: "Instruction", lineIds: [lineId], text: text.trim() },
                { "Idempotency-Key": crypto.randomUUID() },
              );
              setBusy(false);
              setNote({ error: !r.ok, text: r.ok ? p.instructionSaved : p.instructionFailed });
              if (r.ok) {
                setText("");
                setVersion((v) => v + 1);
              }
            }}
            data-testid="detail-instruction-add"
          >
            <Icon name="add" size="sm" /> {p.instructionAdd}
          </Button>
        </>
      )}
      {note && (
        <p
          role={note.error ? "alert" : "status"}
          className={cn("text-xs", note.error ? "text-destructive" : "text-success")}
        >
          {note.text}
        </p>
      )}
    </section>
  );
}

function InstructionList({
  path,
  empty,
  by,
  loadMore,
}: {
  /** Null until the focus settles: nothing is read yet. */
  path: string | null;
  empty: string;
  by: (i: PrebillInstruction) => string;
  loadMore: string;
}) {
  const pages = useAppendPages<PrebillInstruction>(path);
  if (path === null || (pages.loading && pages.items.length === 0))
    return (
      <p className="text-xs text-muted-foreground" aria-busy>
        …
      </p>
    );
  if (pages.items.length === 0) return <p className="text-xs text-muted-foreground">{empty}</p>;
  return (
    <>
      <ul className="flex flex-col gap-1" data-testid="detail-instructions">
        {pages.items.map((i) => (
          <li key={i.id} className="rounded-sm border-l-[3px] border-primary bg-secondary px-2 py-1">
            <span className="block whitespace-pre-wrap">{i.text}</span>
            <span className="text-xs text-muted-foreground">{by(i)}</span>
          </li>
        ))}
      </ul>
      {pages.hasMore && (
        <Button variant="ghost" size="sm" className="self-start" disabled={pages.loading} onClick={pages.more}>
          {loadMore}
        </Button>
      )}
    </>
  );
}

/** The line's history (§2.4), newest first, 20 at a time: who changed what, from what to what, on which Pre-bill. */
const isApproval = (status: string): status is "Pending" | "Approved" | "Rejected" =>
  status === "Pending" || status === "Approved" || status === "Rejected";

function LineHistory({
  prebillId,
  lineId,
  hours,
  date,
  settled,
}: {
  prebillId: string;
  lineId: string;
  hours: (minutes: number) => string;
  date: (iso: string) => string;
  /** The focus rested on the line: read its history (§11). */
  settled: boolean;
}) {
  const { m: p, format, dateTime } = useI18n(panelMessages);
  const { m: c } = useI18n(changeMessages);
  const { m } = useI18n(prebillMessages);
  const pages = useAppendPages<LineHistoryRow>(settled ? `/api/prebills/${prebillId}/lines/${lineId}/history` : null);
  const valueOf = (change: LineHistoryChange, side: "before" | "after") =>
    historyValue(change, side, { p, hours, date, billable: c.billable, nonBillable: c.nonBillable });
  return (
    <section aria-labelledby="detail-history" className="flex flex-col gap-1" data-tour="detail-history">
      <h3 id="detail-history" className="text-xs font-semibold text-muted-foreground uppercase">
        {p.history}
      </h3>
      {pages.error && <p className="text-xs text-destructive">{p.historyError}</p>}
      {!settled && (
        <p className="text-xs text-muted-foreground" aria-busy>
          …
        </p>
      )}
      {settled && !pages.loading && !pages.error && pages.items.length === 0 && (
        <p className="text-xs text-muted-foreground">{p.historyEmpty}</p>
      )}
      <ol className="flex flex-col gap-1.5" data-testid="detail-history">
        {pages.items.map((h, n) => (
          <li key={`${h.changedAt}-${n}`} className="border-b pb-1 last:border-b-0" data-testid="detail-history-row">
            <span className="font-semibold">{actionLabel(p, h.action)}</span>
            {h.prebillNumber !== null && (
              <span className="text-muted-foreground">
                {" "}
                {format(p.historyOnPrebill, { number: String(h.prebillNumber) })}
              </span>
            )}
            {h.source && <span className="text-muted-foreground"> {sourceLabel(p, h.source)}</span>}
            <span className="block text-xs text-muted-foreground">
              {h.changedByName ?? h.changedBy} · {dateTime(h.changedAt)}
              {h.kind === "Quality" && isApproval(h.status) && (
                <>
                  {" "}
                  · <Badge className="px-1 py-0">{m[`approval.${h.status}`]}</Badge>
                </>
              )}
            </span>
            {h.changes.length > 0 && (
              <ul className="text-xs">
                {h.changes.map((ch) => (
                  <li key={ch.field} className="break-words">
                    {format(p.historyChange, {
                      field: fieldLabel(p, ch.field),
                      before: valueOf(ch, "before"),
                      after: valueOf(ch, "after"),
                    })}
                  </li>
                ))}
              </ul>
            )}
            {h.reasons && <span className="block text-xs">{h.reasons}</span>}
            {h.text && <span className="block text-xs whitespace-pre-wrap text-muted-foreground">{h.text}</span>}
          </li>
        ))}
      </ol>
      {pages.hasMore && (
        <Button
          variant="ghost"
          size="sm"
          className="self-start"
          disabled={pages.loading}
          onClick={pages.more}
          data-testid="detail-history-more"
        >
          {m.loadMore}
        </Button>
      )}
    </section>
  );
}
