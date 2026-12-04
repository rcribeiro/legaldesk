import { useId, useRef, useState, type ReactNode } from "react";

import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Td } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import type { Condition, FilterField } from "./list-query";
import { DataFooter } from "./data-page";
import { useScrollDataToTop } from "./data-page-context";
import { listMessages } from "./messages";
import { AdvancedFilterPanel } from "./sort-filter";
import { useConditionText } from "./use-list-url";

/**
 * A filter behind "Mais filtros": a field and its values. Applied ones show as removable chips. A `chipOnly` filter is
 * set elsewhere (a link, a picker) and only shows its chip.
 */
export type FilterDefinition = {
  key: string;
  label: string;
  options: { value: string; label: string }[];
  chipOnly?: boolean;
  /**
   * The choice adds an advanced-filter condition (`key` is one of `advanced.fields`, "is one of" the option) instead of a URL
   * parameter: for fields only the advanced filter knows, such as a Reference List entry (Office, Practice Group).
   */
  asCondition?: boolean;
};

/**
 * One search box (with clear), "Mais filtros", "Filtro avançado" and the applied filters as chips
 * (docs/ux/reference-patterns.md, docs/ux/list-parity.md). `values` are the current URL parameters; `onChange` writes them
 * back and, when given, the advanced filter's new conditions.
 */
export function FilterBar({
  search,
  placeholder,
  filters,
  values,
  onChange,
  tour,
  advanced,
}: {
  /** Omit (with `placeholder`) on lists without a text search. */
  search?: string;
  placeholder?: string;
  filters: FilterDefinition[];
  values: Record<string, string>;
  onChange: (changes: Record<string, string>, conditions?: Condition[]) => void;
  tour?: string;
  /** The fields "Filtro avançado" offers and the conditions in the URL (useListUrl). */
  advanced?: { fields: FilterField[]; conditions: Condition[] };
}) {
  const { m, format } = useI18n(listMessages);
  const [text, setText] = useState(search ?? "");
  const [open, setOpen] = useState(false);
  const advancedButton = useRef<HTMLButtonElement>(null);
  const searchBox = useRef<HTMLInputElement>(null);
  // After the panel closes or a chip goes away, focus returns to "Filtro avançado" (or the search box), never to the page top.
  const refocus = () =>
    requestAnimationFrame(() => (advancedButton.current ?? searchBox.current)?.focus({ preventScroll: true }));
  const conditionText = useConditionText(advanced?.fields ?? []);
  const panelId = useId();
  const conditions = advanced?.conditions ?? [];
  const applied = filters.filter((f) => !f.asCondition && values[f.key]);
  const menu = filters.filter((f) => !f.chipOnly);
  // The applied filters in words, as the chips say them: an Export keeps them for its Filtros column (ExportButton).
  const labels = [
    ...(search ? [`${m.search}: “${search}”`] : []),
    ...applied.map((f) => `${f.label}: ${f.options.find((o) => o.value === values[f.key])?.label ?? values[f.key]}`),
    ...conditions.map((c) => conditionText.text(c)),
  ];
  return (
    <div className="flex flex-col gap-2" data-tour={tour} data-filter-labels={JSON.stringify(labels)}>
      <form
        role="search"
        className="flex flex-wrap items-center gap-2"
        onSubmit={(e) => {
          e.preventDefault();
          onChange({ search: text.trim(), page: "1" });
        }}
      >
        {search !== undefined && (
          <div className="relative w-full max-w-md">
            <Input
              ref={searchBox}
              type="search"
              aria-label={placeholder}
              placeholder={placeholder}
              value={text}
              onChange={(e) => setText(e.target.value)}
              className="pr-16"
            />
            {text && (
              <button
                type="button"
                aria-label={m.clear}
                className="absolute top-1/2 right-9 -translate-y-1/2 text-muted-foreground hover:text-foreground"
                onClick={() => {
                  setText("");
                  onChange({ search: "", page: "1" });
                }}
              >
                <Icon name="close" size="sm" />
              </button>
            )}
            <button
              type="submit"
              aria-label={m.search}
              className="absolute top-1/2 right-2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
            >
              <Icon name="search" />
            </button>
          </div>
        )}
        {menu.length > 0 && (
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button type="button" variant="outline">
                <Icon name="filter_list" /> {m.moreFilters}
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="start">
              {menu.flatMap((f) =>
                f.options.map((o) => (
                  <DropdownMenuItem
                    key={`${f.key}=${o.value}`}
                    onSelect={() =>
                      f.asCondition
                        ? onChange({ page: "1" }, [
                            ...conditions.filter((c) => c.field !== f.key),
                            { field: f.key, op: "in", value: o.value },
                          ])
                        : onChange({ [f.key]: o.value, page: "1" })
                    }
                  >
                    <span className="text-muted-foreground">{f.label}:</span> {o.label}
                  </DropdownMenuItem>
                )),
              )}
            </DropdownMenuContent>
          </DropdownMenu>
        )}
        {advanced && advanced.fields.length > 0 && (
          <Button
            ref={advancedButton}
            type="button"
            variant="outline"
            aria-expanded={open}
            aria-controls={panelId}
            data-tour="advanced-filter"
            onClick={() => setOpen((o) => !o)}
          >
            <Icon name="tune" />{" "}
            {conditions.length ? format(m.advancedFilterCount, { count: conditions.length }) : m.advancedFilter}
          </Button>
        )}
      </form>
      {open && advanced && (
        <AdvancedFilterPanel
          id={panelId}
          fields={advanced.fields}
          conditions={conditions}
          onCancel={() => {
            setOpen(false);
            refocus();
          }}
          onApply={(next) => {
            setOpen(false);
            onChange({ page: "1" }, next);
            refocus();
          }}
        />
      )}
      {(applied.length > 0 || search || conditions.length > 0) && (
        <div className="flex flex-wrap items-center gap-2 text-xs">
          {applied.map((f) => (
            <span
              key={f.key}
              className="inline-flex items-center gap-1 rounded-[var(--ds-radius-pill)] border px-2 py-0.5"
            >
              {f.label}: {f.options.find((o) => o.value === values[f.key])?.label ?? values[f.key]}
              <button
                type="button"
                aria-label={format(m.removeFilter, { name: f.label })}
                onClick={() => {
                  onChange({ [f.key]: "", page: "1" });
                  refocus();
                }}
              >
                <Icon name="close" size="sm" />
              </button>
            </span>
          ))}
          {conditions.map((c, i) => {
            const label = conditionText.text(c);
            return (
              <span
                key={`${i}-${c.field}-${c.op}-${c.value}`}
                data-condition-chip={c.field}
                className="inline-flex items-center gap-1 rounded-[var(--ds-radius-pill)] border border-primary px-2 py-0.5"
              >
                {label}
                <button
                  type="button"
                  aria-label={format(m.removeFilter, { name: label })}
                  onClick={() =>
                    onChange(
                      { page: "1" },
                      conditions.filter((_, j) => j !== i),
                    )
                  }
                >
                  <Icon name="close" size="sm" />
                </button>
              </span>
            );
          })}
          <button
            type="button"
            className="inline-flex items-center gap-1 text-[var(--ds-foreground-brand)] hover:underline"
            onClick={() => {
              setText("");
              setOpen(false);
              onChange(
                { search: "", page: "1", ...Object.fromEntries(filters.map((f) => [f.key, ""])) },
                advanced ? [] : undefined,
              );
            }}
          >
            <Icon name="delete_sweep" size="sm" /> {m.clearFilters}
          </button>
        </div>
      )}
    </div>
  );
}

/** Status tabs with counts that act as the status filter (e.g. Em andamento 120 · Encerrado 8 · Todos 128). */
export function StatusTabs({
  tabs,
  value,
  onChange,
}: {
  /** `disabled` tabs say why in `title` (disabled actions say why, docs/ux/reference-patterns.md). */
  tabs: {
    value: string;
    label: string;
    count?: number;
    /** The count was bounded (a broad search counts at most 1,000): shown as "1.000+". */
    atLeast?: boolean;
    tone?: "success" | "neutral";
    disabled?: boolean;
    title?: string;
  }[];
  value: string;
  onChange: (value: string) => void;
}) {
  const { count } = useI18n(listMessages);
  return (
    <div
      role="tablist"
      className="grid auto-cols-fr grid-flow-col overflow-hidden rounded-sm border"
      data-tour="status-tabs"
      data-selected-tab={value ? tabs.find((t) => t.value === value)?.label : undefined}
    >
      {tabs.map((t) => (
        <button
          key={t.value || "all"}
          type="button"
          role="tab"
          aria-selected={value === t.value}
          disabled={t.disabled}
          title={t.title}
          onClick={() => onChange(t.value)}
          className={cn(
            "flex flex-col items-center gap-0.5 border-b-[3px] px-3 py-2 text-xs text-muted-foreground hover:bg-muted disabled:cursor-not-allowed disabled:opacity-60",
            value === t.value ? "border-primary bg-muted font-semibold text-foreground" : "border-transparent",
          )}
        >
          {t.label}
          {t.count !== undefined && (
            <span
              className={cn(
                "text-base font-semibold tabular-nums",
                t.tone === "success" ? "text-success" : "text-[var(--ds-foreground-brand)]",
              )}
            >
              {count(t.count)}
              {t.atLeast && "+"}
            </span>
          )}
        </button>
      ))}
    </div>
  );
}

/**
 * "Por página", the position ("1–50 de 90.000") and previous/next, kept in the URL by the caller. On a data page it sits in the
 * footer, always on screen (docs/ux/reference-patterns.md, "One scroll level").
 */
export function Pagination({
  page,
  pageSize,
  total,
  onChange,
}: {
  page: number;
  pageSize: number;
  total: number;
  onChange: (changes: Record<string, string>) => void;
}) {
  const { m, format, count } = useI18n(listMessages);
  const id = useId();
  const toTop = useScrollDataToTop();
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1;
  const to = Math.min(page * pageSize, total);
  if (total === 0) return null; // an empty list: its empty state says what to do
  return (
    <DataFooter>
      <nav
        className="flex flex-wrap items-center justify-end gap-2 text-sm"
        aria-label={format(m.page, { page, pages })}
        data-testid="pager"
      >
        <span className="mr-auto text-xs text-muted-foreground tabular-nums" data-testid="pager-position">
          {format(m.range, { from: count(from), to: count(to), total: count(total) })}
        </span>
        <label className="flex items-center gap-1 text-xs text-muted-foreground">
          {m.perPage}
          <Select
            className="h-7 w-20"
            value={String(pageSize)}
            onChange={(e) => {
              onChange({ pageSize: e.target.value, page: "1" });
              toTop();
            }}
          >
            {[10, 25, 50, 100].map((n) => (
              <option key={n} value={n}>
                {n}
              </option>
            ))}
          </Select>
        </label>
        {/* A disabled button gets no pointer events: the wrapper's title shows why, a hidden text tells screen readers. */}
        <span title={page <= 1 ? m.onFirstPage : undefined}>
          <Button
            variant="outline"
            size="sm"
            disabled={page <= 1}
            aria-describedby={page <= 1 ? `${id}-first` : undefined}
            onClick={() => {
              onChange({ page: String(page - 1) });
              toTop();
            }}
          >
            {m.previous}
          </Button>
        </span>
        <span>{format(m.page, { page, pages })}</span>
        <span title={page >= pages ? m.onLastPage : undefined}>
          <Button
            variant="outline"
            size="sm"
            disabled={page >= pages}
            aria-describedby={page >= pages ? `${id}-last` : undefined}
            onClick={() => {
              onChange({ page: String(page + 1) });
              toTop();
            }}
          >
            {m.next}
          </Button>
        </span>
        <span id={`${id}-first`} className="sr-only">
          {m.onFirstPage}
        </span>
        <span id={`${id}-last`} className="sr-only">
          {m.onLastPage}
        </span>
      </nav>
    </DataFooter>
  );
}

/** Says the list went back to its first page because the page in the link could no longer be read (`useCursorRecovery`). */
export function KeysetRestartNotice({ show }: { show: boolean }) {
  const { m } = useI18n(listMessages);
  return show ? (
    <p role="status" className="text-sm text-muted-foreground" data-testid="keyset-restarted">
      {m.pageRestarted}
    </p>
  ) : null;
}

/**
 * Previous/next over keyset pages (never OFFSET, ADR-0048) with the position: "51–100 de 90.000" when the total is known,
 * "51–100" otherwise. On a data page it sits in the footer, always on screen.
 */
export function KeysetPager({
  from,
  shown,
  total,
  hasPrevious,
  hasNext,
  onPrevious,
  onNext,
  previousLabel,
  nextLabel,
  label,
  pageSize,
  onPageSize,
}: {
  /** The first row's place (1-based); `shown` rows from there. */
  from: number;
  shown: number;
  total?: number | null;
  hasPrevious: boolean;
  hasNext: boolean;
  onPrevious: () => void;
  onNext: () => void;
  previousLabel?: string;
  nextLabel?: string;
  label: string;
  /** With `onPageSize`: the "Por página" choice, as on `Pagination` (a new size starts again at the first page). */
  pageSize?: number;
  onPageSize?: (size: number) => void;
}) {
  const { m, format, count } = useI18n(listMessages);
  const id = useId();
  const toTop = useScrollDataToTop();
  const to = from + Math.max(0, shown) - 1;
  if (shown === 0 && !hasPrevious && !hasNext) return null; // an empty list: its empty state says what to do
  const position =
    shown === 0
      ? ""
      : total !== undefined && total !== null
        ? format(m.range, { from: count(from), to: count(to), total: count(total) })
        : format(m.rangeOpen, { from: count(from), to: count(to) });
  return (
    <DataFooter>
      <nav className="flex flex-wrap items-center justify-end gap-2 text-sm" aria-label={label} data-testid="pager">
        <span className="mr-auto text-xs text-muted-foreground tabular-nums" data-testid="pager-position">
          {position}
        </span>
        {pageSize !== undefined && onPageSize && (
          <label className="flex items-center gap-1 text-xs text-muted-foreground">
            {m.perPage}
            <Select
              className="h-7 w-20"
              value={String(pageSize)}
              onChange={(e) => {
                onPageSize(Number(e.target.value));
                toTop();
              }}
            >
              {[10, 25, 50, 100].map((n) => (
                <option key={n} value={n}>
                  {n}
                </option>
              ))}
            </Select>
          </label>
        )}
        <span title={hasPrevious ? undefined : m.onFirstPage}>
          <Button
            variant="outline"
            size="sm"
            disabled={!hasPrevious}
            aria-describedby={hasPrevious ? undefined : `${id}-first`}
            onClick={() => {
              onPrevious();
              toTop();
            }}
          >
            {previousLabel ?? m.previous}
          </Button>
        </span>
        <span title={hasNext ? undefined : m.onLastPage}>
          <Button
            variant="outline"
            size="sm"
            disabled={!hasNext}
            aria-describedby={hasNext ? undefined : `${id}-last`}
            onClick={() => {
              onNext();
              toTop();
            }}
          >
            {nextLabel ?? m.next}
          </Button>
        </span>
        <span id={`${id}-first`} className="sr-only">
          {m.onFirstPage}
        </span>
        <span id={`${id}-last`} className="sr-only">
          {m.onLastPage}
        </span>
      </nav>
    </DataFooter>
  );
}

/** Grey placeholder rows while a list loads. */
export function SkeletonRows({ columns, rows = 5 }: { columns: number; rows?: number }) {
  const { m } = useI18n(listMessages);
  return (
    <>
      {Array.from({ length: rows }, (_, r) => (
        <tr key={r} aria-hidden={r > 0}>
          {Array.from({ length: columns }, (_, c) => (
            <Td key={c}>
              <span className="block h-3 animate-pulse rounded-xs bg-muted">
                {r === 0 && c === 0 && <span className="sr-only">{m.loading}</span>}
              </span>
            </Td>
          ))}
        </tr>
      ))}
    </>
  );
}

/** First-use or no-results state: an icon, a sentence and the next step. */
export function EmptyState({
  icon,
  title,
  body,
  action,
}: {
  icon: string;
  title: string;
  body?: string;
  action?: ReactNode;
}) {
  return (
    <div className="flex flex-col items-center gap-2 rounded-sm border border-dashed px-6 py-10 text-center">
      <Icon name={icon} size="lg" className="text-[var(--ds-foreground-brand)]" />
      <p className="font-semibold">{title}</p>
      {body && <p className="max-w-md text-sm text-muted-foreground">{body}</p>}
      {action}
    </div>
  );
}

/** The row "Ações" menu trigger. */
export function RowActionsTrigger() {
  const { m } = useI18n(listMessages);
  return (
    <DropdownMenuTrigger asChild>
      <Button variant="outline" size="sm">
        {m.actions} <Icon name="expand_more" size="sm" />
      </Button>
    </DropdownMenuTrigger>
  );
}

/**
 * What a list page shows instead of its filters, tabs, table and export when the API refuses the list (403): the User's
 * Profile may not see these records. Use with `isForbidden` (list-query.ts) to leave the rest of the page out.
 */
export function NoAccess() {
  const { m } = useI18n(listMessages);
  return (
    <div role="alert" data-testid="no-access">
      <EmptyState icon="lock" title={m.noAccessTitle} body={m.noAccessBody} />
    </div>
  );
}

/**
 * A list that failed to load. A link with a filter or sort the API refuses (400) says so in words and offers "Limpar filtros",
 * which leaves only the page itself. A list the User may not see (403) shows {@link NoAccess}.
 */
export function ListError({
  message,
  problems,
  onClear,
}: {
  message: string;
  /** The API's problems with the request: one it has words for (e.g. a phone filter without digits) is shown instead. */
  problems?: { code: string; message: string; params?: Record<string, string> | null }[];
  onClear: () => void;
}) {
  const { m } = useI18n(listMessages);
  const { m: pm, date } = useI18n(problemMessages);
  if (message.includes("HTTP 403")) return <NoAccess />;
  const known = (problems ?? []).filter((p) => p.code in pm).map((p) => problemText(p, pm, date));
  return (
    <div role="alert" className="flex flex-wrap items-center gap-2">
      <p>{known.length > 0 ? [...new Set(known)].join(" ") : message.includes("HTTP 400") ? m.badList : message}</p>
      <Button type="button" variant="outline" size="sm" onClick={onClear}>
        <Icon name="delete_sweep" size="sm" /> {m.clearFilters}
      </Button>
    </div>
  );
}

/** How many records the list holds with these filters, announced to screen readers when sorting or filtering changes it. */
/** "25 registros"; with `atLeast` (a bounded count) "1.000+ registros". */
export function ResultCount({ count, atLeast = false }: { count: number | null; atLeast?: boolean }) {
  const { m, format, count: formatCount } = useI18n(listMessages);
  return (
    <p role="status" className="text-xs text-muted-foreground" data-testid="result-count">
      {count === null
        ? ""
        : count === 1 && !atLeast
          ? m.oneResult
          : format(m.results, { count: formatCount(count) + (atLeast ? "+" : "") })}
    </p>
  );
}
