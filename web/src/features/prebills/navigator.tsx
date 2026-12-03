import { Link } from "react-router";

import { Input, Select } from "@/components/ui/form";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import {
  inSegment,
  isOpenSection,
  navProgress,
  SEGMENTS,
  type NavRow,
  type NavSegment,
  type NavSort,
  type SectionNav,
} from "./api";
import { workspaceMessages } from "./workspace-messages";

/**
 * The workspace's navigator (docs/specs/prebill-review-ux-v2.md §2.1): every Matter of the Pre-bill, read once, with the segments
 * Meus / A revisar / Concluídos / Todos and their counts, the User's progress, the sort and the search, all in the browser over that
 * one list. Only its list scrolls. Each row says its state, its reviewer ("você" when it is the User), its lines and hours and,
 * with amounts, its net.
 */
export function Navigator({
  nav,
  list,
  current,
  segment,
  sort,
  search,
  currency,
  hrefOf,
  allHref,
  onSegment,
  onSort,
  onSearch,
  onPick,
}: {
  nav: SectionNav;
  /** The rows to show: the segment, the search and the sort applied. */
  list: readonly NavRow[];
  /** The open section's Matter, or null on "Todos os casos". */
  current: string | null;
  segment: NavSegment;
  sort: NavSort;
  search: string;
  currency: string;
  hrefOf: (matterId: string) => string;
  allHref: string;
  onSegment: (segment: NavSegment) => void;
  onSort: (sort: NavSort) => void;
  onSearch: (text: string) => void;
  /** After a row or "Todos os casos" is chosen (the phone closes its drawer). */
  onPick?: () => void;
}) {
  const { m, format, count, money, locale } = useI18n(workspaceMessages);
  const amounts = nav.items.some((r) => r.net !== null);
  const progress = navProgress(nav.items);
  const reviewers = new Map(nav.reviewers.map((r) => [r.id, r]));
  const counts = Object.fromEntries(
    SEGMENTS.map((s) => [s, nav.items.filter((r) => inSegment(r, s)).length]),
  ) as Record<NavSegment, number>;
  const emptyText =
    search.trim() !== ""
      ? format(m.navEmptySearch, { q: search.trim() })
      : segment === "mine"
        ? m.navEmptyMine
        : m.navEmpty;

  return (
    <nav aria-label={m.navLabel} className="flex min-h-0 flex-1 flex-col gap-2" data-tour="workspace-navigator">
      <div className="flex shrink-0 flex-col gap-2 px-2 pt-2">
        <label className="sr-only" htmlFor="nav-search">
          {m.navSearch}
        </label>
        <Input
          id="nav-search"
          type="search"
          value={search}
          placeholder={m.navSearchPlaceholder}
          onChange={(e) => onSearch(e.target.value)}
          className="h-7 text-xs"
          data-tour="workspace-nav-search"
        />
        <div
          role="radiogroup"
          aria-label={m.segLabel}
          className="grid grid-cols-4 gap-0.5 rounded-sm bg-muted p-0.5"
          data-tour="workspace-nav-segments"
        >
          {SEGMENTS.map((s) => (
            <button
              key={s}
              type="button"
              role="radio"
              aria-checked={segment === s}
              title={m[`segHelp.${s}`]}
              onClick={() => onSegment(s)}
              data-testid={`nav-seg-${s}`}
              className={cn(
                "flex flex-col items-center rounded-sm px-1 py-0.5 text-[11px] leading-tight",
                segment === s
                  ? "bg-background font-semibold text-foreground shadow-xs"
                  : "text-muted-foreground hover:bg-background/60",
              )}
            >
              <span>{m[`seg.${s}`]}</span>
              <span className="tabular-nums">{count(counts[s])}</span>
            </button>
          ))}
        </div>
        {progress.total > 0 && (
          <div
            className="flex flex-col gap-1 text-xs"
            data-testid="nav-progress"
            data-tour="workspace-nav-progress"
            title={m.progressHelp}
          >
            <span>{format(m.progress, { done: count(progress.done), total: count(progress.total) })}</span>
            <div
              role="progressbar"
              aria-label={m.progressHelp}
              aria-valuemin={0}
              aria-valuemax={progress.total}
              aria-valuenow={progress.done}
              className="h-1.5 overflow-hidden rounded-full bg-muted"
            >
              <div className="h-full bg-primary" style={{ width: `${(progress.done * 100) / progress.total}%` }} />
            </div>
          </div>
        )}
        <div className="flex items-center gap-2 text-xs">
          <label htmlFor="nav-sort" className="text-muted-foreground">
            {m.sortLabel}
          </label>
          <Select
            id="nav-sort"
            value={sort}
            onChange={(e) => onSort(e.target.value as NavSort)}
            className="h-7 flex-1 text-xs"
          >
            <option value="code">{m["sort.code"]}</option>
            {amounts && <option value="net">{m["sort.net"]}</option>}
            <option value="lines">{m["sort.lines"]}</option>
          </Select>
        </div>
      </div>

      <ul className="min-h-0 flex-1 overflow-auto border-t" data-testid="nav-list">
        <li>
          <Link
            to={allHref}
            onClick={onPick}
            aria-current={current === null ? "page" : undefined}
            data-testid="nav-all"
            className={cn(
              "flex flex-col border-b px-3 py-1.5 text-xs hover:bg-muted",
              current === null && "border-l-[3px] border-l-primary bg-secondary",
            )}
          >
            <span className="font-semibold">{m.allSections}</span>
            <span className="text-muted-foreground">{m.allSectionsHint}</span>
          </Link>
        </li>
        {list.map((r) => {
          const who = r.reviewerId ? reviewers.get(r.reviewerId) : undefined;
          const mineNow = r.mine === "current";
          return (
            <li key={r.matterId}>
              <Link
                to={hrefOf(r.matterId)}
                onClick={onPick}
                aria-current={current === r.matterId ? "page" : undefined}
                data-testid="nav-row"
                data-matter={r.matterId}
                className={cn(
                  "grid grid-cols-[auto_1fr_auto] items-baseline gap-x-1.5 border-b px-3 py-1 text-xs hover:bg-muted",
                  current === r.matterId && "border-l-[3px] border-l-primary bg-secondary",
                )}
              >
                <StateDot state={r.state} />
                <span className="truncate font-semibold tabular-nums">{r.code}</span>
                <span
                  className={cn(
                    "truncate text-right",
                    mineNow ? "font-semibold text-[var(--ds-foreground-brand)]" : "text-muted-foreground",
                  )}
                  title={who?.name ?? undefined}
                >
                  {mineNow ? m.you : who ? (who.initials ?? who.name) : m.noReviewer}
                </span>
                <span />
                <span className="truncate text-muted-foreground" title={r.title}>
                  {r.title}
                </span>
                <span className="text-right tabular-nums">{r.net !== null ? money(r.net, currency) : ""}</span>
                <span />
                <span className="col-span-2 text-[11px] text-muted-foreground tabular-nums">
                  {format(m.rowMeta, { lines: count(r.lines), hours: formatDecimalHours(r.minutes, locale) })}
                </span>
              </Link>
            </li>
          );
        })}
        {list.length === 0 && (
          <li className="px-3 py-3 text-xs text-muted-foreground" data-testid="nav-empty">
            {emptyText}
          </li>
        )}
      </ul>
      <p className="shrink-0 px-2 pb-1 text-[11px] text-muted-foreground">{m.navKeys}</p>
    </nav>
  );
}

/** A section's state as a coloured dot with its name for screen readers (never colour alone: the badge in the bar says it too). */
export function StateDot({ state }: { state: NavRow["state"] }) {
  const { m } = useI18n(workspaceMessages);
  const done = !isOpenSection(state);
  return (
    <span
      aria-hidden
      className={cn(
        "inline-block size-2 rounded-full",
        done
          ? "bg-[var(--ds-foreground-success)]"
          : state === "Returned"
            ? "bg-destructive"
            : state === "InReview"
              ? "bg-[var(--ds-foreground-warning)]"
              : "bg-muted-foreground",
      )}
      title={done ? m.concluded : undefined}
    />
  );
}
