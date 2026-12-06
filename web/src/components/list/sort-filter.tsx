import { useId, useRef, useState, type ReactNode } from "react";

import { useApiClient } from "@/api/http";
import { RecordPicker } from "@/components/record-picker";
import { DateInput } from "@/components/ui/date-input";
import { Button } from "@/components/ui/button";
import { Checkbox, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Th } from "@/components/ui/table";
import { exportTracker } from "@/features/exports/export-tracker";
import { openDownload, problemCode, useExportLimits, type ExportView } from "@/features/exports/exports";
import { exportMessages } from "@/features/exports/messages";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import {
  isComplete,
  nextSort,
  operatorsFor,
  takesNoValue,
  type Condition,
  type FilterField,
  type Operator,
  type SortKey,
} from "./list-query";
import { listMessages } from "./messages";
import { useConditionText } from "./use-list-url";

/**
 * A column header that sorts the list: a click sorts by it (ascending, descending, then the default); Shift+click adds it as
 * another sort key. The button is keyboard accessible (Enter, Space; Shift+Enter adds) and `aria-sort` tells screen readers the
 * order of the main sort column.
 */
export function SortableTh({
  field,
  label,
  sort,
  onSort,
  align = "left",
  className,
  isDefault = false,
  title,
}: {
  field: string;
  label: string;
  sort: SortKey[];
  onSort: (keys: SortKey[]) => void;
  /** `sort` is the list's default order (none in the URL). */
  isDefault?: boolean;
  align?: "left" | "right";
  className?: string;
  /** What the column means (the header's tooltip), when it needs saying. */
  title?: string;
}) {
  const at = sort.findIndex((k) => k.field === field);
  const key = at >= 0 ? sort[at] : undefined;
  return (
    <Th
      aria-sort={at === 0 ? (key!.descending ? "descending" : "ascending") : "none"}
      className={cn("p-0", className)}
      data-sort-field={field}
    >
      <SortButton
        field={field}
        label={label}
        sort={sort}
        onSort={onSort}
        isDefault={isDefault}
        title={title}
        inHeader
        className={cn("w-full px-3 py-2", align === "right" ? "justify-end text-right" : "text-left")}
      />
    </Th>
  );
}

/**
 * The sorting button of a column, also on its own where a list has no table header (the Pre-bill navigator): a click sorts by
 * the column, again reverses it, a third time clears it; Shift+click adds it as the next sort key. The arrow shows the direction
 * and, with several keys, the number its place. `disabledReason` disables it and says why (a tooltip and the accessible name).
 */
export function SortButton({
  field,
  label,
  sort,
  onSort,
  isDefault = false,
  className,
  title,
  disabledReason,
  text,
  quiet = false,
  inHeader = false,
}: {
  /**
   * Inside a table header that already carries `aria-sort` (`SortableTh`): the header says the order, so the button is a plain
   * button, with no pressed state or description of its own that would say it twice.
   */
  inHeader?: boolean;
  /** What shows instead of `label` (a narrow column's abbreviation); `label` stays the accessible name. */
  text?: ReactNode;
  /** No idle arrow (a narrow grid header): the arrow shows only once the column sorts. */
  quiet?: boolean;
  field: string;
  label: string;
  sort: SortKey[];
  onSort: (keys: SortKey[]) => void;
  isDefault?: boolean;
  className?: string;
  title?: string;
  disabledReason?: string;
}) {
  const { m, format } = useI18n(listMessages);
  const at = sort.findIndex((k) => k.field === field);
  const key = at >= 0 ? sort[at] : undefined;
  const hint = disabledReason ?? (title ? `${title} ${m.sortHint}` : m.sortHint);
  // The active key and its direction are said in words (WCAG 4.1.2): outside a table header there is no aria-sort to carry them.
  const described = useId();
  return (
    <button
      type="button"
      title={hint}
      aria-pressed={inHeader ? undefined : key ? true : false}
      aria-describedby={key && !inHeader ? described : undefined}
      aria-label={format(m.sortBy, { name: label }) + (disabledReason ? ` (${disabledReason})` : "")}
      aria-disabled={disabledReason ? true : undefined}
      data-sort-button={field}
      onClick={(e) => {
        if (!disabledReason) onSort(nextSort(sort, field, e.shiftKey, isDefault));
      }}
      className={cn(
        "flex items-center gap-1 font-semibold outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring focus-visible:ring-inset",
        key && "text-foreground",
        disabledReason && "cursor-not-allowed opacity-60 hover:text-inherit",
        className,
      )}
    >
      <span aria-hidden="true">{text ?? label}</span>
      {(key || !quiet) && (
        <Icon
          name={key ? (key.descending ? "arrow_downward" : "arrow_upward") : "unfold_more"}
          size="sm"
          className={key ? undefined : "opacity-50"}
        />
      )}
      {key && sort.length > 1 && (
        <span className="text-[10px] tabular-nums" aria-hidden="true">
          {at + 1}
        </span>
      )}
      {key && !inHeader && (
        <span id={described} className="sr-only">
          {key.descending ? m.sortedDescending : m.sortedAscending}
          {sort.length > 1 ? `, ${format(m.sortOrder, { n: at + 1 })}` : ""}
        </span>
      )}
    </button>
  );
}

function blank(field: FilterField): Condition {
  const op = operatorsFor(field)[0];
  return { field: field.key, op, value: field.type === "boolean" ? "true" : "" };
}

/**
 * The advanced filter's panel: one row per condition (field, operator, value), all of which must hold. Opened from the filter
 * bar; "Aplicar filtro" writes the conditions to the URL, where they show as chips.
 */
/** How an advanced filter joins its conditions: every one (E) or any one (OU). */
export type Join = "and" | "or";

export function AdvancedFilterPanel({
  id,
  fields,
  conditions,
  onApply,
  onCancel,
  join,
}: {
  id: string;
  fields: FilterField[];
  conditions: Condition[];
  /** `join`: the conditions' E/OU as applied (only where the list offers OU, e.g. the Pre-bill's entries); it comes back with them. */
  onApply: (conditions: Condition[], join: Join) => void;
  onCancel: () => void;
  /** Offers "every condition (E)" or "any condition (OU)", one level (prebill-review-ux-v2 §6); absent: every condition. */
  join?: Join;
}) {
  const { m, format } = useI18n(listMessages);
  const { opLabel } = useConditionText(fields);
  const first = fields[0]!; // the filter bar offers the panel only with fields
  const known = conditions.filter((c) => fields.some((f) => f.key === c.field));
  const [drafts, setDrafts] = useState<Condition[]>(known.length ? known : [blank(first)]);
  const [error, setError] = useState(false);
  const [joined, setJoined] = useState<Join>(join ?? "and");
  const baseId = useId();
  const update = (i: number, change: Partial<Condition>) =>
    setDrafts((d) => d.map((c, j) => (j === i ? { ...c, ...change } : c)));

  return (
    <form
      id={id}
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      aria-label={m.advancedFilter}
      noValidate
      data-tour="advanced-filter-panel"
      onSubmit={(e) => {
        e.preventDefault();
        if (!drafts.every(isComplete)) return setError(true);
        onApply(drafts, joined);
      }}
      onKeyDown={(e) => {
        if (e.key === "Escape") onCancel();
      }}
    >
      {join === undefined ? (
        <p className="text-xs text-muted-foreground">{m.allConditions}</p>
      ) : (
        <div
          role="radiogroup"
          aria-label={m.joinLabel}
          className="flex flex-wrap items-center gap-3 text-xs"
          data-testid="filter-join"
        >
          <span className="text-muted-foreground">{m.joinLabel}</span>
          {(["and", "or"] as const).map((j) => (
            <label key={j} className="flex items-center gap-1">
              <input type="radio" name={`${baseId}-join`} checked={joined === j} onChange={() => setJoined(j)} />
              {j === "and" ? m.joinAll : m.joinAny}
            </label>
          ))}
        </div>
      )}
      {drafts.map((c, i) => {
        const field = fields.find((f) => f.key === c.field) ?? first;
        const rowId = `${baseId}-${i}`;
        const values = c.value.split(",");
        const label = (part: string) => `${format(m.condition, { n: i + 1 })}: ${part}`;
        const input = (value: string, onChange: (v: string) => void, part: string) =>
          field.type === "date" ? (
            <DateInput
              aria-label={label(part)}
              className="w-44"
              value={value}
              aria-invalid={error && !value.trim()}
              onChange={(e) => onChange(e.target.value)}
            />
          ) : (
            <Input
              aria-label={label(part)}
              className="w-44"
              type={field.type === "number" ? "number" : "text"}
              step={field.type === "number" ? "any" : undefined}
              maxLength={field.type === "text" || field.type === "longText" || field.type === "code" ? 200 : undefined}
              value={value}
              aria-invalid={error && !value.trim()}
              onChange={(e) => onChange(e.target.value)}
            />
          );
        return (
          <fieldset key={i} className="flex flex-wrap items-center gap-2" data-condition={i}>
            <legend className="sr-only">{format(m.condition, { n: i + 1 })}</legend>
            {i > 0 && <span className="w-6 text-xs text-muted-foreground">{joined === "or" ? m.or : m.and}</span>}
            <Select
              aria-label={label(m.field)}
              className="w-48"
              value={field.key}
              onChange={(e) => update(i, blank(fields.find((f) => f.key === e.target.value) ?? first))}
            >
              {fields.map((f) => (
                <option key={f.key} value={f.key}>
                  {f.label}
                </option>
              ))}
            </Select>
            <Select
              aria-label={label(m.operator)}
              className="w-48"
              value={c.op}
              onChange={(e) => {
                const op = e.target.value as Operator;
                update(i, { op, value: takesNoValue(op) || op === "between" || c.op === "between" ? "" : c.value });
              }}
            >
              {operatorsFor(field).map((op) => (
                <option key={op} value={op}>
                  {opLabel(field, op)}
                </option>
              ))}
            </Select>
            {takesNoValue(c.op) ? null : field.type === "boolean" ? (
              <Select
                aria-label={label(m.value)}
                className="w-28"
                value={c.value}
                onChange={(e) => update(i, { value: e.target.value })}
              >
                <option value="true">{m.yes}</option>
                <option value="false">{m.no}</option>
              </Select>
            ) : field.search ? (
              <SearchedValues
                field={field}
                values={values.filter(Boolean)}
                label={label(m.value)}
                onChange={(next) => update(i, { value: next.join(",") })}
              />
            ) : field.options ? (
              <div
                role="group"
                aria-label={label(m.value)}
                className="flex max-w-xl flex-wrap gap-x-3 gap-y-1 rounded-sm border px-2 py-1"
              >
                {field.options.map((o) => {
                  const chosen = values.includes(o.value);
                  return (
                    <label key={o.value} className="flex items-center gap-1 text-sm" htmlFor={`${rowId}-${o.value}`}>
                      <Checkbox
                        id={`${rowId}-${o.value}`}
                        checked={chosen}
                        onChange={() =>
                          update(i, {
                            value: (chosen
                              ? values.filter((v) => v !== o.value)
                              : [...values.filter(Boolean), o.value]
                            ).join(","),
                          })
                        }
                      />
                      {o.label}
                    </label>
                  );
                })}
              </div>
            ) : c.op === "between" ? (
              <>
                {input(values[0] ?? "", (v) => update(i, { value: `${v},${values[1] ?? ""}` }), m.from)}
                <span className="text-xs text-muted-foreground">{m.and}</span>
                {input(values[1] ?? "", (v) => update(i, { value: `${values[0] ?? ""},${v}` }), m.to)}
              </>
            ) : (
              input(c.value, (v) => update(i, { value: v }), m.value)
            )}
            <Button
              type="button"
              variant="ghost"
              size="sm"
              aria-label={format(m.removeCondition, { n: i + 1 })}
              onClick={() => setDrafts((d) => d.filter((_, j) => j !== i))}
            >
              <Icon name="close" size="sm" />
            </Button>
          </fieldset>
        );
      })}
      {error && !drafts.every(isComplete) && (
        <p role="alert" className="text-xs text-destructive">
          {m.incomplete}
        </p>
      )}
      <div className="flex flex-wrap items-center gap-2">
        <Button type="button" variant="outline" size="sm" onClick={() => setDrafts((d) => [...d, blank(first)])}>
          <Icon name="add" size="sm" /> {m.addCondition}
        </Button>
        <span className="flex-1" />
        <Button type="button" variant="ghost" onClick={onCancel}>
          {m.cancel}
        </Button>
        <Button type="submit">
          <Icon name="filter_alt" /> {m.apply}
        </Button>
      </div>
    </form>
  );
}

/**
 * "Exportar" (ADR-0048, Spec exports §4.1): starts an Export of the list with the page's filters and sort (`query`, the list's own
 * query string). Up to the inline limit the file is ready at once and downloads straight to disk; above it, a dialog with the row
 * count asks to export in the background, and a toast follows the progress. `count` is the row count the page already shows.
 */
export function ExportButton({
  list,
  query,
  count,
  label,
}: {
  list: string;
  query: string;
  count: number | null;
  /** The button's text when "Exportar" doesn't say enough (e.g. the Migration Report's rows left behind). */
  label?: string;
}) {
  const api = useApiClient();
  const { m } = useI18n(listMessages);
  const { m: em, format, count: formatCount } = useI18n(exportMessages);
  const [state, setState] = useState<"idle" | "busy" | "done" | "started" | "failed">("idle");
  const [error, setError] = useState<string | null>(null);
  const { confirm, dialog } = useConfirm();
  const limits = useExportLimits();
  const anchor = useRef<HTMLSpanElement>(null);

  /**
   * The list's filters as its screen shows them (the status tab, the search and the chips of the FilterBar beside this button),
   * so My Exports can say "Situação: Ativo" rather than the query string. Read from the page, like the help panel's field help.
   */
  function shownFilters(): string[] {
    // The nearest section around the button that has a filter bar (a page may nest its list in an inner section).
    let page: Element | null | undefined = anchor.current?.closest("section");
    while (page && !page.querySelector("[data-filter-labels]")) page = page.parentElement?.closest("section");
    page ??= document.querySelector("main");
    const tab = page?.querySelector<HTMLElement>("[data-selected-tab]")?.dataset.selectedTab;
    let chips: string[] = [];
    try {
      chips = JSON.parse(
        page?.querySelector<HTMLElement>("[data-filter-labels]")?.dataset.filterLabels ?? "[]",
      ) as string[];
    } catch {
      // no filter bar
    }
    return [...(tab ? [tab] : []), ...chips];
  }

  async function start() {
    setState("busy");
    setError(null);
    const started = await api.post<ExportView>("/api/exports", { list, query, format: "csv", filters: shownFilters() });
    if (!started.ok) {
      const code = problemCode(started);
      setError(code && `error.${code}` in em ? em[`error.${code}` as keyof typeof em] : m.exportFailed);
      return setState("failed");
    }
    if (started.data.state !== "Ready") {
      exportTracker.track(started.data);
      return setState("started");
    }
    const link = await api.post<{ url: string }>(`/api/exports/${started.data.id}/download`);
    if (!link.ok) {
      setError(m.exportFailed);
      return setState("failed");
    }
    openDownload(link.data.url);
    setState("done");
  }

  function onClick() {
    if (count !== null && count > limits.safetyLimit) {
      setError(em["error.export-too-large"]);
      return setState("failed");
    }
    if (count !== null && count > limits.inlineRowLimit) {
      void confirm({
        title: em.exportTitle,
        description: format(em.exportBackground, { count: formatCount(count) }),
        confirmLabel: em.exportConfirm,
        cancelLabel: em.exportCancel,
      }).then((yes) => {
        if (yes) void start();
      });
      return;
    }
    void start();
  }

  return (
    <span ref={anchor} className="inline-flex items-center gap-2" data-tour="list-export">
      {(state === "done" || state === "started") && (
        <span role="status" className="text-xs text-success">
          {state === "done" ? m.exported : em.started}
        </span>
      )}
      {state === "failed" && (
        <span role="alert" className="text-xs text-destructive">
          {error ?? m.exportFailed}
        </span>
      )}
      <Button type="button" variant="outline" title={m.exportHint} disabled={state === "busy"} onClick={onClick}>
        <Icon name="download" /> {state === "busy" ? m.exporting : (label ?? m.export)}
      </Button>
      {dialog}
    </span>
  );
}

/**
 * The values of a searched reference field (`FilterField.search`): the chosen ones as checkboxes (uncheck to remove) and a
 * search box that adds one more. Labels come from the field's resolved options, or from the search that found them.
 */
function SearchedValues({
  field,
  values,
  label,
  onChange,
}: {
  field: FilterField;
  values: string[];
  label: string;
  onChange: (values: string[]) => void;
}) {
  const { m } = useI18n(listMessages);
  const [found, setFound] = useState<Record<string, string>>({});
  const baseId = useId();
  const text = (value: string) => found[value] ?? field.options?.find((o) => o.value === value)?.label ?? "…";
  const search = async (typed: string) =>
    (await field.search!(typed)).filter((o) => !values.includes(o.value)).map((o) => ({ id: o.value, label: o.label }));
  return (
    <div role="group" aria-label={label} className="flex max-w-xl flex-col gap-1 rounded-sm border px-2 py-1">
      {values.map((v) => (
        <label key={v} className="flex items-center gap-1 text-sm" htmlFor={`${baseId}-${v}`}>
          <Checkbox id={`${baseId}-${v}`} checked onChange={() => onChange(values.filter((x) => x !== v))} />
          {text(v)}
        </label>
      ))}
      <div className="min-w-60">
        <RecordPicker
          value={null}
          search={search}
          placeholder={m.searchToAdd}
          clearLabel={m.clear}
          onChange={(o) => {
            if (!o) return;
            setFound((f) => ({ ...f, [o.id]: o.label }));
            onChange([...values, o.id]);
          }}
        />
      </div>
    </div>
  );
}
