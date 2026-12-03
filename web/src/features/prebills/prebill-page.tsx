import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { DataPage, DataRegion } from "@/components/list/data-page";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { ExportButton } from "@/components/list/sort-filter";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table } from "@/components/ui/table";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { usePreferences } from "@/shell/preferences-context";

import {
  isOpenPrebill,
  isOpenSection,
  navList,
  nextOwn,
  patchNav,
  payorLabel,
  stepInList,
  type NavSegment,
  type NavSort,
  type Prebill,
  type PrebillBatch,
  type PrebillPage as PrebillListPage,
  type PrebillSectionDetail,
  type SectionAction,
  type SectionNav,
  SEGMENTS,
} from "./api";
import { CancelPrebillDialog } from "./cancel-dialog";
import { ExchangeRatesPanel } from "./exchange-rates";
import { GenerateDialog } from "./generate-dialog";
import { instructionMessages } from "./instruction-messages";
import { InstructionsPanel } from "./instructions";
import { LinesGrid } from "./lines-grid";
import { prebillMessages } from "./messages";
import { Navigator } from "./navigator";
import { HistoryTab, PayorsTab, ProfessionalsTab, SectionsTab } from "./prebill-tabs";
import { reviewMessages } from "./review-messages";
import { reviewedLabel, type ActDone } from "./review";
import { SectionBar } from "./section-bar";
import { SectionDetails } from "./section-details";
import { useGet } from "./use-get";
import { workspaceMessages } from "./workspace-messages";

const TABS = ["review", "professionals", "payors", "instructions", "history"] as const;
type Tab = (typeof TABS)[number];
const SORTS: readonly NavSort[] = ["code", "net", "lines"];

/** The User Preference that turns the auto-advance off (docs/specs/prebill-review-ux-v2.md §13.3: on unless "off"). */
export const AUTO_ADVANCE_PREFERENCE = "prebills.autoAdvance";

/** The acts after which the workspace opens the User's next section by itself (§5.3). */
const ADVANCING: readonly SectionAction[] = ["conclude", "next-reviewer", "previous-reviewer", "delegate"];

type Message = { text: string; error: boolean; undo?: { matterId: string; code: string; contentVersion: number } };

/**
 * The Pre-bill review workspace (docs/specs/prebill-review-ux-v2.md §2, §5), at `/prebills/:id` and
 * `/prebills/:id/matters/:matterId`: one viewport-filling page that never scrolls. A header line with the Pre-bill's KPIs and
 * views; the navigator of its Matters on the left (read once, ≤ 500); in the centre either one section (the pinned section bar
 * with its reviewer flow and acts, its banners, and its lines) or "Todos os casos" (the summary and the bulk acts over sections).
 * A reviewer lands straight on their first open section; after Concluir, Passar, Devolver or Delegar their next one opens by
 * itself (a User Preference turns that off). Every amount is the server's; amounts only with `billing.view-amounts`.
 */
export function PrebillPage() {
  const { id = "", matterId = null } = useParams();
  const api = useApiClient();
  const navigate = useNavigate();
  const { can, access } = useAccess();
  const preferences = usePreferences();
  const { m, format, date, dateTime, money, locale, count } = useI18n(prebillMessages);
  const { m: r } = useI18n(reviewMessages);
  const { m: im } = useI18n(instructionMessages);
  const { m: w } = useI18n(workspaceMessages);
  const [reload, setReload] = useState(0);
  const [navVersion, setNavVersion] = useState(0);
  const [sectionVersion, setSectionVersion] = useState(0);
  const result = useGet<Prebill>(`/api/prebills/${id}`, reload, true);
  const navResult = useGet<SectionNav>(`/api/prebills/${id}/sections/nav`, navVersion, true);
  // A section act's answer patches the navigator at once; the next read from the server replaces the patch.
  const navRead = navResult.status === "ok" ? navResult.data : null;
  const [navPatch, setNavPatch] = useState<{ base: SectionNav; patched: SectionNav } | null>(null);
  const nav = navPatch && navPatch.base === navRead ? navPatch.patched : navRead;
  const detailResult = useGet<PrebillSectionDetail>(
    matterId ? `/api/prebills/${id}/matters/${matterId}` : null,
    sectionVersion,
    true,
  );
  const detail =
    matterId && detailResult.status === "ok" && detailResult.data.section.matterId === matterId
      ? detailResult.data
      : null;
  const prebill = result.status === "ok" ? result.data : null;
  const seesArrangements = can("billing-arrangements.view") || can("billing-arrangements.edit");
  const reviewAny = can("prebills.review-edit");
  const [search, setSearch] = useSearchParams();
  const tab: Tab = TABS.find((t) => t === search.get("tab")) ?? "review";
  const [query, setQuery] = useState(search.get("q") ?? "");
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [message, setMessage] = useState<Message | null>(null);
  // "Você terminou" belongs to the section it was said on; opening another one hides it.
  const [finishedOn, setFinishedOn] = useState<string | null>(null);
  const finished = finishedOn !== null && finishedOn === matterId;
  const [dialog, setDialog] = useState<"cancel" | "regenerate" | "retry" | null>(null);
  const [regenerateKey] = useState(() => crypto.randomUUID());
  const [retry, setRetry] = useState<string | null>(null);
  const [navHidden, setNavHidden] = useState(false);
  const [navDrawer, setNavDrawer] = useState(false);
  // The section's details start closed on every section.
  const [detailsFor, setDetailsFor] = useState<string | null>(null);
  const detailsOpen = detailsFor !== null && detailsFor === matterId;
  const autoAdvance = preferences.values[AUTO_ADVANCE_PREFERENCE] !== "off";

  const hasOwn = nav?.items.some((row) => row.mine === "current") ?? false;
  const segment: NavSegment =
    SEGMENTS.find((s) => s === search.get("seg")) ?? (hasOwn ? "mine" : reviewAny ? "open" : "all");
  const sort: NavSort = SORTS.find((s) => s === search.get("sort")) ?? "code";
  const list = useMemo(() => (nav ? navList(nav.items, segment, query, sort) : []), [nav, segment, query, sort]);

  /** The navigator's state (segment, sort, search) stays in the address, so a link reproduces the view. */
  const keep = useMemo(() => {
    const kept = new URLSearchParams();
    for (const k of ["seg", "sort", "q"]) {
      const v = search.get(k);
      if (v) kept.set(k, v);
    }
    const text = kept.toString();
    return text ? `?${text}` : "";
  }, [search]);
  const hrefOf = (matter: string) => `/prebills/${id}/matters/${matter}${keep}`;
  const allHref = `/prebills/${id}?${new URLSearchParams([...new URLSearchParams(keep.slice(1)), ["view", "all"]])}`;

  function setParam(name: string, value: string | null) {
    const next = new URLSearchParams(search);
    if (value) next.set(name, value);
    else next.delete(name);
    setSearch(next, { replace: true });
  }

  // Minhas revisões straight to the work (§5.1): /prebills/:id opens the reviewer's first open section; "Todos os casos" says
  // view=all so it stays.
  const landed = useRef(false);
  useEffect(() => {
    if (landed.current || matterId || !nav || tab !== "review" || search.get("view") === "all") return;
    landed.current = true;
    const first = nav.items.find((row) => row.mine === "current");
    if (first) navigate(hrefOf(first.matterId), { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps -- once, when the navigator first arrives
  }, [nav, matterId, tab]);

  // Alt+↓ / Alt+↑ move through the navigator's list (§2.1); `[` shows or hides it. Never while typing. On the window, in the
  // capture phase, so the lines grid (which moves its own focus with ↑/↓) never sees these keys. Subscribed again on every
  // render, so the handler always sees the current list.
  useEffect(() => {
    function onKeys(e: globalThis.KeyboardEvent) {
      const target = e.target as HTMLElement | null;
      if (e.altKey && !e.ctrlKey && !e.metaKey && (e.key === "ArrowDown" || e.key === "ArrowUp")) {
        if (target?.closest("textarea, [role=dialog]") || tab !== "review") return;
        e.preventDefault();
        e.stopPropagation();
        const to = stepInList(list, matterId, e.key === "ArrowDown" ? 1 : -1);
        if (to) navigate(hrefOf(to.matterId));
        return;
      }
      if (e.key === "[" && !e.ctrlKey && !e.altKey && !e.metaKey) {
        if (target?.closest("input, textarea, select, [contenteditable=true], [role=dialog]")) return;
        e.preventDefault();
        if (window.matchMedia?.("(min-width: 1024px)").matches === false) setNavDrawer((o) => !o);
        else setNavHidden((h) => !h);
      }
    }
    window.addEventListener("keydown", onKeys, true);
    return () => window.removeEventListener("keydown", onKeys, true);
  });

  if (result.status === "error" && result.httpStatus === 403) return <EmptyState icon="lock" title={m.noAccess} />;
  if (result.status === "error") return <EmptyState icon="search_off" title={m.notFound} />;
  if (detailResult.status === "error" && matterId) return <EmptyState icon="search_off" title={m.sectionNotFound} />;
  if (!prebill) {
    return (
      <Table>
        <tbody>
          <SkeletonRows columns={4} />
        </tbody>
      </Table>
    );
  }

  const canCancel = can("prebills.cancel");
  const canRun = can("prebill-batches.run");
  const inReview = isOpenPrebill(prebill.state);
  const stateLabel =
    reviewedLabel(r, prebill.state) ?? (prebill.state === "Canceled" ? m.stateCanceled : m.stateInReview);
  const amounts = prebill.totals !== null;
  const amount = (value: number | null, currency = prebill.currency) =>
    value === null ? m.hidden : money(value, currency);
  const hours = (minutes: number) => formatDecimalHours(minutes, locale);
  const me = nav?.me ?? null;
  const shared = { prebill, amount, hours, me };
  const tabLabel: Record<Tab, string> = {
    review: w.tabReview,
    professionals: m.tabProfessionals,
    payors: m.tabPayors,
    instructions: im.tab,
    history: m.tabHistory,
  };
  const cancelDisabledReason = !canCancel ? m.noCancelPermission : !inReview ? m.alreadyCanceled : undefined;
  const regenerateReason =
    !canCancel || !canRun
      ? m.regenerateNeeds
      : !inReview
        ? m.alreadyCanceled
        : !prebill.arrangement?.active
          ? m.regenerateNoArrangement
          : undefined;
  const seesBatch = prebill.generatedBy === access?.login || can("prebill-batches.view-all");
  const concluded = nav ? nav.items.filter((row) => !isOpenSection(row.state)).length : null;
  const nextInList = matterId ? stepInList(list, matterId, 1) : (list[0] ?? null);
  const ownLeft = nav ? nav.items.filter((row) => row.mine === "current").length : 0;
  const nextOwnRow = nav && matterId ? nextOwn(list, nav.items, matterId) : null;

  function go(matter: string | null) {
    navigate(matter ? hrefOf(matter) : allHref);
  }

  /** A section act came back: patch the navigator, then open the User's next section (§5.3) or say what happened. */
  function acted(action: SectionAction, done: ActDone, label: string) {
    if (!nav || !detail || !prebill) return;
    const code = detail.section.matterCode;
    const patched = patchNav(nav, detail.section.matterId, done.review, action);
    if (navRead) setNavPatch({ base: navRead, patched });
    setNavVersion((v) => v + 1);
    if (done.prebillState !== prebill.state) setReload((v) => v + 1);
    const rolled = done.prebillState !== prebill.state ? reviewedLabel(r, done.prebillState) : null;
    const undo =
      action === "conclude"
        ? { matterId: detail.section.matterId, code, contentVersion: done.review.contentVersion }
        : undefined;
    const stillMine = patched.items.some((row) => row.matterId === detail.section.matterId && row.mine === "current");
    if (autoAdvance && ADVANCING.includes(action) && !stillMine) {
      const target = nextOwn(navList(patched.items, segment, query, sort), patched.items, detail.section.matterId);
      if (target) {
        setMessage({ text: format(w.opening, { action: label, code, next: target.code }), error: false, undo });
        go(target.matterId);
        return;
      }
      if (patched.items.some((row) => row.mine !== null)) setFinishedOn(detail.section.matterId);
    }
    setMessage({
      text: rolled ? format(r.rolledUp, { state: rolled }) : format(r.saved, { action: label, code }),
      error: false,
      undo,
    });
    setSectionVersion((v) => v + 1);
  }

  /** Desfazer a conclusion: reopen that section and go back to it. */
  async function undoConclude(target: NonNullable<Message["undo"]>) {
    const res = await api.post<ActDone>(
      `/api/prebills/${id}/sections/${target.matterId}/reopen`,
      { contentVersion: target.contentVersion },
      { "Idempotency-Key": crypto.randomUUID() },
    );
    setNavVersion((v) => v + 1);
    setReload((v) => v + 1);
    if (!res.ok) {
      setMessage({ text: r["error.generic"], error: true });
      return;
    }
    setFinishedOn(null);
    setMessage({ text: format(w.undone, { code: target.code }), error: false });
    if (target.matterId === matterId) setSectionVersion((v) => v + 1);
    else go(target.matterId);
  }

  async function nextPrebill() {
    const res = await api.get<PrebillListPage>("/api/prebills?tab=mine-to-review&pageSize=25");
    const other = res.ok ? res.data.items.find((p) => p.id !== id && isOpenPrebill(p.state)) : undefined;
    if (!other) {
      setMessage({ text: w.noNextPrebill, error: false });
      return;
    }
    landed.current = false;
    navigate(`/prebills/${other.id}`);
  }

  async function regenerate(outcome: "ok" | "changed" | "error") {
    setDialog(null);
    if (outcome !== "ok" || !prebill) {
      setBanner({ kind: "error", text: outcome === "changed" ? m.changed : m.actionError });
      setReload((n) => n + 1);
      return;
    }
    setReload((n) => n + 1);
    if (!prebill.arrangement) return; // never reached: the action is disabled without an active arrangement
    const res = await api.post<PrebillBatch>(
      "/api/prebill-batches",
      {
        arrangementIds: [prebill.arrangement.id],
        feesFrom: prebill.feesFrom,
        feesTo: prebill.feesTo,
        itemKinds: ["Fees"],
      },
      { "Idempotency-Key": regenerateKey },
    );
    if (!res.ok) {
      const text = format(m.regenerateFailed, {
        number: String(prebill.number),
        reason: res.status === 409 ? m.inBatch : m.actionError,
      });
      setBanner({ kind: "error", text });
      setRetry(text);
      return;
    }
    navigate(`/prebill-batches/${res.data.id}`, {
      state: {
        started: res.data.number,
        banner: format(m.regenerated, { number: String(prebill.number), batch: String(res.data.number) }),
      },
    });
  }

  const navigator = nav ? (
    <Navigator
      nav={nav}
      list={list}
      current={matterId}
      segment={segment}
      sort={sort}
      search={query}
      currency={prebill.currency}
      hrefOf={hrefOf}
      allHref={allHref}
      onSegment={(s) => setParam("seg", s)}
      onSort={(s) => setParam("sort", s === "code" ? null : s)}
      onSearch={(text) => {
        setQuery(text);
        setParam("q", text.trim() || null);
      }}
      onPick={() => setNavDrawer(false)}
    />
  ) : (
    <ul className="flex flex-col gap-2 p-3" aria-busy>
      {[0, 1, 2, 3, 4].map((i) => (
        <li key={i} className="h-8 animate-pulse rounded-sm bg-muted" />
      ))}
    </ul>
  );

  const kpis: [string, ReactNode, string?][] = [
    ...(prebill.totals
      ? ([
          [w.kpiGross, money(prebill.totals.feesGross, prebill.currency)],
          [w.kpiDiscounts, money(prebill.totals.discounts, prebill.currency)],
          [w.kpiNet, money(prebill.totals.feesNet, prebill.currency)],
          [w.kpiTotal, money(prebill.totals.total, prebill.currency)],
        ] as [string, ReactNode][])
      : []),
    [w.kpiLines, count(prebill.lines)],
    [w.kpiHours, hours(prebill.minutes)],
    [
      w.kpiConcluded,
      concluded === null ? "…" : format(w.kpiConcludedValue, { done: count(concluded), all: count(prebill.matters) }),
      "prebill-concluded",
    ],
  ];

  return (
    <DataPage aria-labelledby="prebill-heading" className="gap-2">
      <header className="flex shrink-0 flex-col gap-1">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
          <Link to="/prebills" className="text-xs text-[var(--ds-foreground-brand)] hover:underline" title={m.title}>
            <Icon name="arrow_back" size="sm" /> <span className="sr-only sm:not-sr-only">{m.title}</span>
          </Link>
          <h1 id="prebill-heading" className="flex items-center gap-2 text-base font-semibold">
            {format(m.prebillTitle, { number: String(prebill.number) })}
            <Badge
              tone={prebill.state === "InReview" ? "warning" : prebill.state === "Canceled" ? "neutral" : "success"}
              data-testid="prebill-state"
            >
              {stateLabel}
            </Badge>
          </h1>
          <p className="flex min-w-0 flex-wrap gap-x-2 text-xs text-muted-foreground" data-tour="prebill-header">
            <span className="truncate" title={m.client}>
              {prebill.client ? `${prebill.client.code} · ${prebill.client.name}` : "—"}
            </span>
            <span aria-hidden>·</span>
            <span title={m.arrangement}>
              {prebill.arrangement ? (
                seesArrangements ? (
                  <Link
                    to={`/billing-arrangements/${prebill.arrangement.id}`}
                    className="text-[var(--ds-foreground-brand)] hover:underline"
                  >
                    {prebill.arrangement.code}
                  </Link>
                ) : (
                  prebill.arrangement.code
                )
              ) : (
                "—"
              )}
            </span>
            <span aria-hidden>·</span>
            <span title={m.period}>
              {prebill.feesFrom
                ? format(m.periodFromTo, { from: date(prebill.feesFrom), to: date(prebill.feesTo) })
                : format(m.periodUpTo, { to: date(prebill.feesTo) })}
            </span>
          </p>
          <dl
            className="flex flex-wrap gap-x-4 gap-y-0.5 text-xs md:ml-auto"
            data-testid="prebill-counts"
            data-tour="prebill-totals"
          >
            {kpis.map(([label, value, testId]) => (
              <div key={label} className="flex items-baseline gap-1">
                <dt className="text-muted-foreground">{label}</dt>
                <dd className="font-semibold tabular-nums" data-testid={testId}>
                  {value}
                </dd>
              </div>
            ))}
          </dl>
        </div>
        <div className="flex flex-wrap items-end gap-2 border-b" data-tour="prebill-tabs">
          <Button
            variant="outline"
            size="sm"
            className="mb-1 lg:hidden"
            onClick={() => setNavDrawer(true)}
            aria-expanded={navDrawer}
            aria-controls="workspace-nav-drawer"
            data-testid="nav-open"
          >
            <Icon name="menu" size="sm" /> {w.openNav}
          </Button>
          <Button
            variant="ghost"
            size="sm"
            className="mb-1 hidden lg:inline-flex"
            onClick={() => setNavHidden((h) => !h)}
            aria-pressed={!navHidden}
            title={w.toggleNav}
            aria-label={w.toggleNav}
            aria-keyshortcuts="["
          >
            <Icon name={navHidden ? "menu_open" : "menu_open"} size="sm" />
          </Button>
          <div role="tablist" aria-label={m.tabsLabel} className="mr-auto flex flex-wrap">
            {TABS.map((t) => (
              <button
                key={t}
                type="button"
                role="tab"
                id={`prebill-tab-${t}`}
                aria-selected={tab === t}
                aria-controls="prebill-tab-panel"
                tabIndex={tab === t ? 0 : -1}
                onClick={() => setParam("tab", t === "review" ? null : t)}
                onKeyDown={(e) => {
                  const at = TABS.indexOf(t);
                  const to =
                    e.key === "ArrowRight"
                      ? TABS[(at + 1) % TABS.length]
                      : e.key === "ArrowLeft"
                        ? TABS[(at + TABS.length - 1) % TABS.length]
                        : e.key === "Home"
                          ? TABS[0]
                          : e.key === "End"
                            ? TABS[TABS.length - 1]
                            : undefined;
                  if (!to) return;
                  e.preventDefault();
                  setParam("tab", to === "review" ? null : to);
                  document.getElementById(`prebill-tab-${to}`)?.focus();
                }}
                className={cn(
                  "-mb-px border-b-[3px] px-3 py-1.5 text-sm hover:bg-muted",
                  tab === t
                    ? "border-primary font-semibold text-foreground"
                    : "border-transparent text-muted-foreground",
                )}
              >
                {tabLabel[t]}
              </button>
            ))}
          </div>
          <span data-tour="prebill-export" className="pb-1">
            <ExportButton
              list="prebill-lines"
              query={`prebillId=${prebill.id}`}
              count={prebill.lines}
              label={m.exportLines}
            />
          </span>
          <span className="pb-1" data-tour="prebill-cancel">
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <Button
                  variant="outline"
                  size="sm"
                  data-testid="prebill-more"
                  aria-label={w.headerMore}
                  title={w.headerMore}
                >
                  <Icon name="more_horiz" size="sm" />
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end">
                <DropdownMenuItem
                  disabled={!!cancelDisabledReason}
                  reason={cancelDisabledReason}
                  onSelect={() => {
                    setBanner(null);
                    setDialog("cancel");
                  }}
                  data-testid="prebill-cancel"
                >
                  <Icon name="cancel" size="sm" /> {m.actionCancel}
                </DropdownMenuItem>
                <DropdownMenuItem
                  disabled={!prebill.batchId || !seesBatch}
                  reason={prebill.batchId ? m.batchHidden : m.noBatch}
                  onSelect={() => prebill.batchId && navigate(`/prebill-batches/${prebill.batchId}`)}
                >
                  <Icon name="dynamic_feed" size="sm" /> {m.actionBatch}
                </DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
          </span>
        </div>
        {cancelDisabledReason && tab === "review" && !matterId && (
          <p className="text-right text-xs text-muted-foreground" data-testid="prebill-cancel-reason">
            {cancelDisabledReason}
          </p>
        )}
      </header>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
          {retry === banner.text && prebill.arrangement && canRun && (
            <Button variant="outline" size="sm" className="ml-3" onClick={() => setDialog("retry")}>
              <Icon name="replay" size="sm" /> {m.retryGenerate}
            </Button>
          )}
        </p>
      )}
      {prebill.canceledAt && (
        <p className="shrink-0 text-sm text-muted-foreground">
          {format(m.canceledInfo, {
            date: dateTime(prebill.canceledAt),
            by: prebill.canceledBy ?? "",
            reason: prebill.cancelReason ?? "",
          })}
        </p>
      )}
      {prebill.valuesChanged && (
        <div
          role="status"
          data-testid="values-changed"
          className="flex shrink-0 flex-wrap items-center gap-3 rounded-sm border border-[var(--ds-border-warning-base)] bg-[var(--ds-background-warning-emphasis)] px-3 py-1.5 text-sm text-[var(--ds-foreground-warning)]"
        >
          <Icon name="warning" />
          <p className="mr-auto">
            <span className="font-semibold">
              {prebill.valuesChangedBy === null
                ? m.valuesChangedNoAmount
                : format(m.valuesChanged, { amount: money(prebill.valuesChangedBy, prebill.currency) })}
            </span>{" "}
            {m.valuesChangedHelp}
          </p>
          <span title={regenerateReason}>
            <Button variant="outline" size="sm" disabled={!!regenerateReason} onClick={() => setDialog("regenerate")}>
              <Icon name="refresh" size="sm" /> {m.regenerate}
            </Button>
          </span>
        </div>
      )}

      <div className="flex min-h-0 flex-1">
        {!navHidden && (
          <aside className="hidden min-h-0 w-64 shrink-0 flex-col border-r lg:flex" data-testid="workspace-nav">
            {navigator}
          </aside>
        )}
        {navDrawer && (
          <div
            id="workspace-nav-drawer"
            role="dialog"
            aria-modal="true"
            aria-label={w.navLabel}
            className="fixed inset-0 z-40 flex flex-col bg-background lg:hidden"
            onKeyDown={(e) => e.key === "Escape" && setNavDrawer(false)}
          >
            <div className="flex shrink-0 items-center justify-between border-b px-3 py-2">
              <span className="text-sm font-semibold">{w.navLabel}</span>
              <Button variant="ghost" size="sm" onClick={() => setNavDrawer(false)} aria-label={w.closeNav} autoFocus>
                <Icon name="close" size="sm" />
              </Button>
            </div>
            {navigator}
          </div>
        )}

        <div
          id="prebill-tab-panel"
          role="tabpanel"
          aria-labelledby={`prebill-tab-${tab}`}
          className="flex min-h-0 min-w-0 flex-1 flex-col gap-1.5 lg:pl-3"
          data-tour="prebill-sections"
        >
          {message && (
            <p
              role={message.error ? "alert" : "status"}
              data-testid="workspace-message"
              className={cn(
                "flex shrink-0 flex-wrap items-center gap-2 text-sm",
                message.error ? "text-destructive" : "text-success",
              )}
            >
              {message.text}
              {message.undo && (
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => void undoConclude(message.undo!)}
                  data-testid="workspace-undo"
                >
                  <Icon name="undo" size="sm" /> {w.undo}
                </Button>
              )}
            </p>
          )}
          {finished && (
            <div
              role="status"
              data-testid="workspace-finished"
              className="flex shrink-0 flex-wrap items-center gap-2 rounded-sm border bg-secondary px-3 py-1.5 text-sm"
            >
              <Icon name="task_alt" size="sm" />
              <span className="mr-auto font-semibold">{w.finished}</span>
              <Button size="sm" onClick={() => void nextPrebill()}>
                {w.nextPrebill}
              </Button>
              <Button variant="outline" size="sm" onClick={() => navigate("/prebills?state=Mine")}>
                {w.backToMine}
              </Button>
            </div>
          )}

          {tab === "review" && matterId && !detail && (
            <p className="text-sm text-muted-foreground" aria-busy>
              {w.sectionLoading}
            </p>
          )}
          {tab === "review" && detail && detail.section.review && (
            <>
              <SectionBar
                prebillId={prebill.id}
                prebillState={prebill.state}
                section={detail.section}
                review={detail.section.review}
                flow={detail.flow}
                me={me}
                next={nextInList ? { code: nextInList.code } : null}
                autoAdvance={autoAdvance}
                onAutoAdvance={(on) => preferences.set(AUTO_ADVANCE_PREFERENCE, on ? null : "off")}
                onNext={() => nextInList && go(nextInList.matterId)}
                onActed={acted}
                onStale={() => {
                  setSectionVersion((v) => v + 1);
                  setNavVersion((v) => v + 1);
                }}
              />
              {detail.section.review.reviewerId !== null &&
                detail.section.review.reviewerId === me &&
                isOpenSection(detail.section.review.state) &&
                inReview && (
                  <p
                    role="note"
                    className="shrink-0 rounded-sm border-l-[3px] border-primary bg-secondary px-3 py-1 text-xs"
                    data-testid="workspace-your-turn"
                    data-tour="workspace-your-turn"
                  >
                    {format(w.yourTurn, { n: count(ownLeft) })}
                    {nextOwnRow && <> {format(w.yourTurnNext, { code: nextOwnRow.code })}</>}
                    {autoAdvance && <> {w.yourTurnAuto}</>}
                  </p>
                )}
              {detail.section.review.state === "Returned" && detail.section.review.returnInstruction && (
                <p
                  role="note"
                  className="shrink-0 rounded-sm border-l-[3px] border-destructive px-3 py-1 text-xs text-destructive"
                  data-testid="workspace-returned"
                >
                  {format(r.returnedBanner, {
                    by: detail.returnedBy ?? "",
                    instruction: detail.section.review.returnInstruction,
                  })}
                </p>
              )}
              {detail.section.review.state === "ConcludedWithRestrictions" && detail.section.review.restriction && (
                <p role="note" className="shrink-0 px-3 py-1 text-xs text-[var(--ds-foreground-warning)]">
                  {format(r.restrictionBanner, { restriction: detail.section.review.restriction })}
                </p>
              )}
              {/* The details and the lines scroll as one region; the grid's header sticks to its top and its position sits in
                  the footer (one scroll level). The side panel of build step 6 takes the details over. */}
              <DataRegion className="flex flex-col gap-2">
                <div className="flex shrink-0">
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-expanded={detailsOpen}
                    aria-controls="section-details"
                    onClick={() => setDetailsFor(detailsOpen ? null : matterId)}
                    data-testid="section-details-toggle"
                    data-tour="section-details-toggle"
                  >
                    <Icon name={detailsOpen ? "expand_less" : "expand_more"} size="sm" /> {w.details}
                  </Button>
                </div>
                {detailsOpen && (
                  <div id="section-details">
                    <SectionDetails
                      prebill={prebill}
                      detail={detail}
                      sectionReviewer={
                        isOpenSection(detail.section.review.state) &&
                        me !== null &&
                        detail.section.review.reviewerId === me
                      }
                    />
                  </div>
                )}
                <section aria-label={m.linesTitle} className="flex flex-col gap-2" data-tour="section-lines">
                  <LinesGrid
                    key={`${prebill.id}-${detail.section.position}`}
                    prebillId={prebill.id}
                    position={detail.section.position}
                    total={detail.lineRows}
                    currency={prebill.currency}
                    amounts={amounts}
                    label={format(m.gridLabel, { code: detail.section.matterCode })}
                    hours={hours}
                    editing={{
                      matterId: detail.section.matterId,
                      contentVersion: detail.section.review.contentVersion,
                      ctx: { prebillState: prebill.state, review: detail.section.review, me, reviewAny, can },
                      feesGross: detail.section.feesGross,
                      onEdited: () => {
                        setSectionVersion((v) => v + 1);
                        setNavVersion((v) => v + 1);
                        setReload((v) => v + 1);
                      },
                    }}
                  />
                </section>
              </DataRegion>
            </>
          )}

          {tab === "review" && !matterId && (
            <DataRegion className="flex flex-col gap-4">
              <h2 className="sr-only">{w.allSections}</h2>
              <p className="text-sm text-muted-foreground">{w.allIntro}</p>
              <div className="flex flex-wrap items-start gap-3">
                {prebill.topPayors.length > 0 && (
                  <section
                    aria-labelledby="prebill-top-payors"
                    className="min-w-64 flex-1 rounded-sm border p-3 text-sm"
                    data-tour="prebill-top-payors"
                  >
                    <h3 id="prebill-top-payors" className="text-xs font-semibold text-muted-foreground uppercase">
                      {amounts ? m.topPayorsTitle : m.firstPayorsTitle}
                    </h3>
                    <ol className="mt-1 flex flex-col gap-0.5" data-testid="prebill-top-payors">
                      {prebill.topPayors.map((p) => (
                        <li key={p.payorId} className="flex gap-3">
                          <span className="mr-auto truncate">
                            {payorLabel(p, (n) => format(m.payorN, { n: String(n) }))}
                          </span>
                          {amounts && <span className="tabular-nums">{amount(p.net)}</span>}
                        </li>
                      ))}
                    </ol>
                    {prebill.payors > prebill.topPayors.length && (
                      <button
                        type="button"
                        className="mt-1 text-xs text-[var(--ds-foreground-brand)] hover:underline"
                        onClick={() => setParam("tab", "payors")}
                      >
                        {format(m.morePayors, { n: count(prebill.payors - prebill.topPayors.length) })}
                      </button>
                    )}
                  </section>
                )}
                <ExchangeRatesPanel prebillId={prebill.id} />
                <p className="text-xs text-muted-foreground">
                  {format(m.generatedInfo, { date: dateTime(prebill.generatedAt), by: prebill.generatedBy })}
                  {prebill.batchId && seesBatch && (
                    <>
                      {" · "}
                      <Link
                        to={`/prebill-batches/${prebill.batchId}`}
                        className="text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {m.actionBatch}
                      </Link>
                    </>
                  )}
                  {prebill.billingIssueIds.length > 0 && prebill.batchId && (
                    <>
                      {" · "}
                      <Link
                        to={`/billing-issues?state=All&batchId=${prebill.batchId}${prebill.arrangement ? `&arrangementId=${prebill.arrangement.id}` : ""}`}
                        className="text-[var(--ds-foreground-brand)] hover:underline"
                      >
                        {m.issuesLink}
                      </Link>
                    </>
                  )}
                </p>
              </div>
              <SectionsTab {...shared} onChanged={() => setNavVersion((v) => v + 1)} />
            </DataRegion>
          )}

          {tab !== "review" && (
            <DataRegion className="flex flex-col gap-3">
              {tab === "professionals" && <ProfessionalsTab {...shared} />}
              {tab === "payors" && <PayorsTab {...shared} />}
              {tab === "instructions" && <InstructionsPanel prebillId={prebill.id} inReview={inReview} />}
              {tab === "history" && <HistoryTab prebill={prebill} version={reload} />}
            </DataRegion>
          )}
        </div>
      </div>

      {dialog === "cancel" && (
        <CancelPrebillDialog
          prebill={prebill}
          onClose={() => setDialog(null)}
          onDone={(outcome) => {
            setDialog(null);
            setBanner(
              outcome === "ok"
                ? { kind: "ok", text: format(m.canceled, { number: String(prebill.number) }) }
                : { kind: "error", text: outcome === "changed" ? m.changed : m.actionError },
            );
            setReload((n) => n + 1);
          }}
        />
      )}
      {dialog === "retry" && prebill.arrangement && (
        <GenerateDialog
          open
          onOpenChange={(open) => !open && setDialog(null)}
          arrangement={{
            id: prebill.arrangement.id,
            label: `${prebill.arrangement.code} · ${prebill.arrangement.name}`,
          }}
          period={{ from: prebill.feesFrom, to: prebill.feesTo }}
        />
      )}
      {dialog === "regenerate" && (
        <CancelPrebillDialog
          prebill={prebill}
          title={format(m.regenerateTitle, { number: String(prebill.number) })}
          description={m.regenerateBody}
          confirmLabel={m.regenerate}
          initialReason={m.regenerateReason}
          onClose={() => setDialog(null)}
          onDone={(outcome) => void regenerate(outcome)}
        />
      )}
    </DataPage>
  );
}
