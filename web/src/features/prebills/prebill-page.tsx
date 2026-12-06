import { useEffect, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type ReactNode } from "react";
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
import type { TimeEntrySettings } from "@/features/time-entries/api";
import { formatDecimalHours } from "@/features/time-entries/duration";
import { SINGLE_KEY_PREFERENCE } from "@/help/types";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { usePreferences } from "@/shell/preferences-context";

import {
  isCancellablePrebill,
  isOpenPrebill,
  isOpenSection,
  NAV_PAGE,
  navList,
  nextOwn,
  patchNav,
  patchNavTotals,
  payorLabel,
  stepInList,
  type NavRow,
  type EditChoices,
  type NavSegment,
  type Prebill,
  type BatchReadiness,
  type PrebillBatch,
  type PrebillLine,
  type PrebillPage as PrebillListPage,
  type PrebillSectionDetail,
  type SectionAction,
  type SectionNav,
  SEGMENTS,
} from "./api";
import { BillingOfficeLabel } from "./billing-office";
import { CancelPrebillDialog } from "./cancel-dialog";
import { editTotalWhyNot, type EditTotalScope, type EditTotalWhy } from "./edit-total";
import { EditTotalDialog, type EditTotalApplied } from "./edit-total-dialog";
import { editTotalMessages } from "./edit-total-messages";
import { EditTotalHeaderButton } from "./edit-total-trigger";
import type { ReviewEditResult } from "./line-edits";
import { IssuePanel } from "./issue-panel";
import { ExchangeRatesPanel } from "./exchange-rates";
import { GenerateDialog } from "./generate-dialog";
import { instructionMessages } from "./instruction-messages";
import { InstructionsPanel } from "./instructions";
import { gridLineMessages } from "./grid-messages";
import { LinesGrid } from "./lines-grid";
import { prebillMessages } from "./messages";
import { Navigator } from "./navigator";
import { HistoryTab, PayorsTab, SectionsTab } from "./prebill-tabs";
import { ProfessionalsTab } from "./professionals-tab";
import { reviewMessages } from "./review-messages";
import { prebillTone, reviewedLabel, type ActDone } from "./review";
import { SectionBar } from "./section-bar";
import { DetailPanel, type PanelTab } from "./detail-panel";
import { useWidth } from "./use-width";
import { panelMessages } from "./panel-messages";
import { SectionDetails } from "./section-details";
import { useGet } from "./use-get";
import { useGridQuery } from "./grid-query";
import { linesApi } from "./line-filter";
import { LinesFilterBar } from "./lines-filter-bar";
import { navArrange, navFields, navNames } from "./nav-query";
import { useSectionNav } from "./use-section-nav";
import { workspaceMessages } from "./workspace-messages";

const TABS = ["review", "professionals", "payors", "instructions", "history"] as const;
type Tab = (typeof TABS)[number];

/** The User Preference that turns the auto-advance off (docs/specs/prebill-review-ux-v2.md §13.3: on unless "off"). */
export const AUTO_ADVANCE_PREFERENCE = "prebills.auto-advance";

/** The User Preference that remembers the detail panel open ("on") or closed ("off"); unset: open on screens of 1500 px or more (§2). */
export const DETAIL_PANEL_PREFERENCE = "prebills.detail-panel";

/** At or above this width the panel is open by default (§2). */
const WIDE = "(min-width: 1500px)";

/**
 * The panel sits beside the grid only when the workspace leaves the grid this much next to it (its 320 px included): the core columns
 * at their narrowest (lines-grid `fitColumns`). Narrower, it opens as a dialog over the workspace, for this visit only.
 */
const DOCKED_MIN = 320 + 700;

/** Whether the screen is at least 1500 px wide, followed as the window is resized. */
function useWide(): boolean {
  const [wide, setWide] = useState(() => typeof window !== "undefined" && window.matchMedia?.(WIDE).matches === true);
  useEffect(() => {
    const query = window.matchMedia?.(WIDE);
    if (!query) return;
    const onChange = () => setWide(query.matches);
    query.addEventListener("change", onChange);
    return () => query.removeEventListener("change", onChange);
  }, []);
  return wide;
}

/** The acts after which the workspace opens the User's next section by itself (§5.3). */
const ADVANCING: readonly SectionAction[] = [
  "conclude",
  "next-reviewer",
  "previous-reviewer",
  "delegate",
  "second-review",
];

type Message = {
  text: string;
  error: boolean;
  undo?: { matterId: string; code: string; contentVersion: number };
  /** An act Desfazer undoes on the server (Edit Total, §3.8.7). */
  undoAct?: { eventId: string };
};

/** The Edit Total dialog open: its scope and its title (the dialog reads the current total from the server). */
type EditTotalOpen = { scope: EditTotalScope; title: string };

/**
 * The Pre-bill review workspace (docs/specs/prebill-review-ux-v2.md §2, §5), at `/prebills/:id` and
 * `/prebills/:id/matters/:matterId`: one viewport-filling page that never scrolls. A header line with the Pre-bill's KPIs and
 * views; the navigator of its Matters on the left (read once up to 400, page by page above, `useSectionNav`); in the centre either one section (the pinned section bar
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
  const { m: gl } = useI18n(gridLineMessages);
  const { m: et } = useI18n(editTotalMessages);
  const { m: pm } = useI18n(panelMessages);
  const [reload, setReload] = useState(0);
  // Edit Total and its undo change lines the grid holds: a new grid reads them again.
  const [gridEpoch, setGridEpoch] = useState(0);
  const [editTotal, setEditTotal] = useState<EditTotalOpen | null>(null);
  const [navVersion, setNavVersion] = useState(0);
  const [sectionVersion, setSectionVersion] = useState(0);
  // The header alone is polled while the entries' status is applied; the tabs and panels follow `reload`.
  const [headerPoll, setHeaderPoll] = useState(0);
  const result = useGet<Prebill>(`/api/prebills/${id}`, reload + headerPoll, true);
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
  // The entries' status is still being applied after an act (docs/specs/invoices.md §3.4.1): show how far and read the header again every
  // 5 s (only the header: the visible tab may be a 1,000,000-line grid); once it is done, everything is read again once.
  const marking = prebill?.itemStatus?.progress ?? null;
  const wasMarking = useRef(false);
  useEffect(() => {
    if (marking === null) {
      if (wasMarking.current) {
        wasMarking.current = false;
        setReload((n) => n + 1);
      }
      return;
    }
    wasMarking.current = true;
    const timer = setTimeout(() => setHeaderPoll((n) => n + 1), 5000);
    return () => clearTimeout(timer);
  }, [marking, headerPoll]);
  const seesArrangements = can("billing-arrangements.view") || can("billing-arrangements.edit");
  const reviewAny = can("prebills.review-edit");
  // The Section Reviewer acts on their sections only with "Revisar pré-faturas dos meus casos" (owner decision 2026-12-04).
  const reviewOwn = reviewAny || can("prebills.review-own");
  const [search, setSearch] = useSearchParams();
  const tab: Tab = TABS.find((t) => t === search.get("tab")) ?? "review";
  const [query, setQuery] = useState(search.get("q") ?? "");
  const segParam = SEGMENTS.find((s) => s === search.get("seg")) ?? null;
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [message, setMessage] = useState<Message | null>(null);
  // "Você terminou" belongs to the section it was said on; opening another one hides it.
  const [finishedOn, setFinishedOn] = useState<string | null>(null);
  const finished = finishedOn !== null && finishedOn === matterId;
  const [dialog, setDialog] = useState<"cancel" | "regenerate" | "retry" | null>(null);
  const [regenerateKey] = useState(() => crypto.randomUUID());
  const [retry, setRetry] = useState<string | null>(null);
  // null: the navigator follows the panel (folded while the detail panel sits beside the grid, so the grid keeps its width);
  // true/false once the User hides or shows it ([ or the menu button).
  const [navChoice, setNavChoice] = useState<boolean | null>(null);
  const [navDrawer, setNavDrawer] = useState(false);
  // The detail panel (§2.4). Beside the grid when the workspace is wide enough: remembered per User, and unset, open on screens of
  // 1500 px or more. Otherwise a dialog over the workspace, opened for this visit only, so a choice made on a wide screen never covers
  // a small one. Its Lançamento tab is filled by the grid (a portal).
  const wide = useWide();
  const [workspace, setWorkspace] = useState<HTMLDivElement | null>(null);
  const workspaceWidth = useWidth(workspace);
  const docked = workspaceWidth >= DOCKED_MIN;
  const panelPreference = preferences.values[DETAIL_PANEL_PREFERENCE];
  const [sheetOpen, setSheetOpen] = useState(false);
  const panelOpen = docked ? panelPreference === "on" || (panelPreference !== "off" && wide) : sheetOpen;
  const [panelTab, setPanelTab] = useState<PanelTab>("line");
  const [lineHost, setLineHost] = useState<HTMLDivElement | null>(null);
  const navHidden = navChoice ?? (panelOpen && docked);
  const togglePanel = () => {
    if (docked) preferences.set(DETAIL_PANEL_PREFERENCE, panelOpen ? "off" : "on");
    else setSheetOpen(!panelOpen);
  };
  const autoAdvance = preferences.values[AUTO_ADVANCE_PREFERENCE] !== "off";
  const singleKeys = preferences.values[SINGLE_KEY_PREFERENCE] !== "off";
  const drawerOpener = useRef<HTMLButtonElement>(null);
  const drawer = useRef<HTMLDivElement>(null);
  // Focus goes into the grid when a section opens by landing or by auto-advance (§5.1), so the keys work at once.
  const focusGrid = useRef(false);
  // Todos os casos shows the listed sections' lines grouped by section (§2.1), or the sections themselves (show=matters).
  const allView: "lines" | "matters" = search.get("show") === "matters" ? "matters" : "lines";
  // The Tenant's Categories, read once for the grid's Cat. column (a short list; any signed-in User reads it).
  const categoriesResult = useGet<{ id: string; code: string; name: string }[]>("/api/professional-categories");
  const categories = useMemo(
    () => new Map(categoriesResult.status === "ok" ? categoriesResult.data.map((c) => [c.id, c]) : []),
    [categoriesResult],
  );
  const categoriesList = useMemo(() => [...categories.values()], [categories]);

  // The grid's combobox choices and the Billing Increment (↑/↓ in a time cell), read once per Pre-bill when a section opens.
  // Also the entries' filter's billed-as choices in Todos os casos › Lançamentos (≤ 2,000, read once per Pre-bill).
  const choicesResult = useGet<EditChoices>(
    matterId || (tab === "review" && allView === "lines") ? `/api/prebills/${id}/edit-choices` : null,
  );
  const lineQuery = useGridQuery("l");
  const lineFilter = useMemo(
    () => linesApi(lineQuery.conditions, lineQuery.join),
    [lineQuery.conditions, lineQuery.join],
  );
  const lineSort = useMemo(() => linesApi([], "and", lineQuery.sort), [lineQuery.sort]);
  const openLineFilter = useRef<(() => void) | null>(null);
  const timeSettings = useGet<TimeEntrySettings>(matterId ? "/api/time-entries/settings" : null);

  // The segment waits for the first answer when the address doesn't name one (Meus for a reviewer, A revisar for review-edit).
  const [firstSegment, setFirstSegment] = useState<NavSegment | null>(null);
  const segment: NavSegment = segParam ?? firstSegment ?? "all";
  // The navigator's column sort and filter (ux-v2 §6 "Other grids"): in the address; the browser applies them up to 400 sections,
  // the server above.
  const navQuery = useGridQuery("n");
  const navState = useSectionNav(id, navVersion, segment, query, navQuery.api);
  const nav = navState.nav;
  const partial = navState.partial;
  if (nav && navState.counts && firstSegment === null) {
    setFirstSegment(navState.counts.mine > 0 ? "mine" : reviewAny ? "open" : "all"); // once, from the first answer
  }
  const names = useMemo(() => navNames(navState.reviewers, navState.clients), [navState.reviewers, navState.clients]);
  const arrange = useMemo(
    () => navArrange(navQuery.sort, navQuery.conditions, navFields(names)),
    [navQuery.sort, navQuery.conditions, names],
  );
  // Up to 400 sections the browser filters, searches and sorts; above that the rows are the server's, in its order.
  const list = useMemo<NavRow[] | null>(
    () => (partial ? navState.serverRows : nav ? navList(nav.items, segment, query, arrange) : null),
    [partial, navState.serverRows, nav, segment, query, arrange],
  );
  const rows = list ?? [];
  // Todos os casos › Lançamentos groups the listed sections' lines: the first page of the list (≤ 400 sections), whose summary is
  // one request (§11); on a larger Pre-bill a narrower segment or a search reaches the others.
  const grouped = useMemo(() => (list ?? []).slice(0, NAV_PAGE), [list]);
  const allMatters = useMemo(
    () => grouped.map((row) => ({ id: row.matterId, label: `${row.code} · ${row.title}` })),
    [grouped],
  );
  /** Every row the browser holds: the whole Pre-bill up to 400 sections, the rows read so far above. */
  const held = partial ? rows : (nav?.items ?? []);

  /** The navigator's state (segment, sort, search) stays in the address, so a link reproduces the view. */
  const keep = useMemo(() => {
    const kept = new URLSearchParams();
    // The navigator's view and the entries' filter follow the User from section to section (the entries' sort is a section's own).
    for (const k of ["seg", "nsort", "q", "ljoin"]) {
      const v = search.get(k);
      if (v) kept.set(k, v);
    }
    for (const v of search.getAll("nf")) kept.append("nf", v);
    for (const v of search.getAll("lf")) kept.append("lf", v);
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
    if (landed.current || matterId || !nav || list === null || tab !== "review" || search.get("view") === "all") return;
    if ((segParam ?? firstSegment) === null) return; // the default segment comes with the first answer
    landed.current = true;
    const first = held.find((row) => row.mine === "current");
    if (first) {
      focusGrid.current = true;
      navigate(hrefOf(first.matterId), { replace: true });
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- once, when the navigator first arrives
  }, [nav, list, matterId, tab, firstSegment]);

  // Alt+↓ / Alt+↑ move through the navigator's list (§2.1); `[` shows or hides it. Never while typing, and never in a native
  // list or combobox, where Alt+↓ opens the options. On the window, in the capture phase, so the lines grid (which moves its own
  // focus with ↑/↓) never sees these keys. `[` is a one-key shortcut (§13.1, WCAG 2.1.4): it acts only while focus is in the
  // workspace (the grid, the navigator, the section bar) and not at all when the User turned one-key shortcuts off in Help.
  // Subscribed again on every render, so the handler always sees the current list.
  useEffect(() => {
    function onKeys(e: globalThis.KeyboardEvent) {
      const target = e.target as HTMLElement | null;
      if (e.altKey && !e.ctrlKey && !e.metaKey && (e.key === "ArrowDown" || e.key === "ArrowUp")) {
        if (target?.closest("textarea, select, [role=combobox], [role=listbox], [role=dialog]") || tab !== "review")
          return;
        e.preventDefault();
        e.stopPropagation();
        const to = stepInList(rows, matterId, e.key === "ArrowDown" ? 1 : -1);
        if (to) navigate(hrefOf(to.matterId));
        return;
      }
      if (e.key === "[" && !e.ctrlKey && !e.altKey && !e.metaKey && singleKeys) {
        if (!target?.closest("[data-workspace]")) return;
        if (target.closest("input, textarea, select, [contenteditable=true], [role=combobox]")) return;
        if (target.closest("[role=dialog]") && !target.closest("#workspace-nav-drawer")) return;
        e.preventDefault();
        if (window.matchMedia?.("(min-width: 1024px)").matches === false) toggleDrawer(!navDrawer);
        else setNavChoice(!navHidden);
      }
    }
    window.addEventListener("keydown", onKeys, true);
    return () => window.removeEventListener("keydown", onKeys, true);
  });

  // The phone's drawer is a modal dialog: Tab stays inside it, and closing it returns focus to the "Casos" button.
  function toggleDrawer(open: boolean) {
    setNavDrawer(open);
    if (!open) requestAnimationFrame(() => drawerOpener.current?.focus());
  }
  function trapDrawer(e: ReactKeyboardEvent<HTMLDivElement>) {
    if (e.key === "Escape") {
      e.preventDefault();
      toggleDrawer(false);
      return;
    }
    if (e.key !== "Tab" || !drawer.current) return;
    const focusable = [
      ...drawer.current.querySelectorAll<HTMLElement>(
        "a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex='-1'])",
      ),
    ];
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (!first || !last) return;
    if (e.shiftKey && document.activeElement === first) {
      e.preventDefault();
      last.focus();
    } else if (!e.shiftKey && document.activeElement === last) {
      e.preventDefault();
      first.focus();
    }
  }

  // A section opened by landing or auto-advance gets focus in its grid once its lines are on screen.
  const openedMatter = matterId && detailResult.status === "ok" ? detailResult.data.section.matterId : null;
  useEffect(() => {
    if (!focusGrid.current || !openedMatter || openedMatter !== matterId) return;
    const t = setTimeout(() => {
      const grid = document.querySelector<HTMLElement>('#prebill-tab-panel [data-tour="lines-grid"]');
      if (grid) {
        focusGrid.current = false;
        grid.focus();
      }
    }, 0);
    return () => clearTimeout(t);
  }, [openedMatter, matterId]);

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
  // "too-large" names the scope's line count, so the User sees why (owner, 2026-12-05).
  const totalWhy = (why: EditTotalWhy | null, lines?: number) =>
    why ? format(et[`why.${why}`], { n: lines === undefined ? "" : count(lines) }) : undefined;
  const sectionCtx = detail?.section.review
    ? { prebillState: prebill.state, review: detail.section.review, me: nav?.me ?? null, reviewAny, can }
    : null;
  const prebillTotalWhy = totalWhy(
    editTotalWhyNot({ scope: "prebill", prebillState: prebill.state, can, count: prebill.lines }),
    prebill.lines,
  );
  const inReview = isOpenPrebill(prebill.state);
  const stateLabel =
    reviewedLabel(r, prebill.state) ?? (prebill.state === "Canceled" ? m.stateCanceled : m.stateInReview);
  const amounts = prebill.totals !== null;
  const amount = (value: number | null, currency = prebill.currency) =>
    value === null ? m.hidden : money(value, currency);
  const hours = (minutes: number) => formatDecimalHours(minutes, locale);
  const me = nav?.me ?? null;
  const shared = { prebill, amount, hours, me };
  /** The User is the open section's reviewer, on their turn: they write its instructions (prebill-review §3.7). */
  const sectionReviewer = (d: PrebillSectionDetail) =>
    d.section.review !== null &&
    isOpenSection(d.section.review.state) &&
    reviewOwn &&
    me !== null &&
    d.section.review.reviewerId === me;
  const tabLabel: Record<Tab, string> = {
    review: w.tabReview,
    professionals: m.tabProfessionals,
    payors: m.tabPayors,
    instructions: im.tab,
    history: m.tabHistory,
  };
  const cancelDisabledReason = !canCancel
    ? m.noCancelPermission
    : prebill.state === "Canceled"
      ? m.alreadyCanceled
      : !isCancellablePrebill(prebill.state)
        ? m.cancelDraftsFirst
        : undefined;
  const regenerateReason =
    !canCancel || !canRun
      ? m.regenerateNeeds
      : !isCancellablePrebill(prebill.state)
        ? (cancelDisabledReason ?? m.alreadyCanceled)
        : !prebill.arrangement?.active
          ? m.regenerateNoArrangement
          : undefined;
  const seesBatch = prebill.generatedBy === access?.login || can("prebill-batches.view-all");
  const counts = navState.counts;
  const concluded = counts ? counts.done : null;
  const nextInList = matterId ? stepInList(rows, matterId, 1) : (rows[0] ?? null);
  const ownLeft = counts ? counts.mine : 0;
  const nextOwnRow = nav && matterId ? nextOwn(rows, held, matterId) : null;

  function go(matter: string | null) {
    navigate(matter ? hrefOf(matter) : allHref);
  }

  /**
   * A section act came back: patch the navigator's row from the answer (§11), then open the User's next section (§5.3) or say
   * what happened. The navigator is read again only when the answer can't say it all: a large Pre-bill (its counts are the
   * server's) or a reviewer the navigator doesn't name yet.
   */
  async function acted(action: SectionAction, done: ActDone, label: string) {
    if (!nav || !detail || !prebill) return;
    const code = detail.section.matterCode;
    const from = detail.section.matterId;
    const patch = (n: SectionNav) => patchNav(n, from, done.review, action);
    navState.patch(patch);
    const unknownReviewer =
      done.review.reviewerId !== null && !navState.reviewers.some((x) => x.id === done.review.reviewerId);
    if (partial || unknownReviewer) setNavVersion((v) => v + 1);
    if (done.prebillState !== prebill.state) setReload((v) => v + 1);
    const rolled = done.prebillState !== prebill.state ? reviewedLabel(r, done.prebillState) : null;
    const undo =
      action === "conclude"
        ? { matterId: detail.section.matterId, code, contentVersion: done.review.contentVersion }
        : undefined;
    const shown = patch({ ...nav, items: rows }).items;
    const all = partial ? shown : patch(nav).items;
    const stillMine = all.some((row) => row.matterId === from && row.mine === "current");
    if (autoAdvance && ADVANCING.includes(action) && !stillMine) {
      let target: { matterId: string; code: string } | null = nextOwn(
        partial ? shown : navList(all, segment, query, arrange),
        all,
        from,
      );
      if (!target && partial && counts && counts.mine > 1) {
        // A large Pre-bill: the User's next section may not be among the rows read; ask for the first of Meus.
        const res = await api.get<SectionNav>(`/api/prebills/${id}/sections/nav?segment=mine`);
        target = res.ok ? (res.data.items.find((row) => row.matterId !== from) ?? null) : null;
      }
      if (target) {
        setMessage({ text: format(w.opening, { action: label, code, next: target.code }), error: false, undo });
        focusGrid.current = true;
        go(target.matterId);
        return;
      }
      if (all.some((row) => row.mine !== null) || (counts?.myTotal ?? 0) > 0) setFinishedOn(from);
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

  /** Everything an Edit Total or its undo changed: the header, the section, the grid's lines, the navigator's rows. */
  function refreshAfterTotal(sections?: ReviewEditResult["sections"]) {
    setReload((v) => v + 1);
    setSectionVersion((v) => v + 1);
    setGridEpoch((v) => v + 1);
    if (sections && sections.length > 0) navState.patch((n) => patchNavTotals(n, sections));
    else setNavVersion((v) => v + 1);
  }

  /** Edit Total over the grid's checked lines, or its focused one (the value of one line). */
  function openLinesTotal(scope: "line" | "selection", lines: readonly PrebillLine[], matter: string) {
    const ids = lines.map((l) => l.id);
    setEditTotal({
      scope:
        scope === "line"
          ? { scope: "line", matterId: matter, lineIds: [ids[0]!] }
          : { scope: "selection", matterId: matter, lineIds: ids },
      title: scope === "line" ? et["title.line"] : format(et["title.selection"], { n: String(ids.length) }),
    });
  }

  function editTotalApplied(applied: EditTotalApplied) {
    setEditTotal(null);
    refreshAfterTotal(applied.result.sections);
    setMessage({
      text: applied.text,
      error: false,
      undoAct: applied.result.eventId ? { eventId: applied.result.eventId } : undefined,
    });
  }

  /** Desfazer an Edit Total (§3.8.7): refused, nothing saved, when a later act changed the same entries. */
  async function undoAct(eventId: string) {
    setMessage(null);
    const res = await api.post<ReviewEditResult>(
      `/api/prebills/${id}/acts/${eventId}/undo`,
      {},
      { "Idempotency-Key": crypto.randomUUID() },
    );
    if (!res.ok) {
      const lines = Array.isArray(res.body?.lines) ? res.body.lines.length : 0;
      const text =
        res.code === "undo-conflict" || res.code === "undo-refused"
          ? format(et[`error.${res.code}`], { n: String(lines) })
          : res.code === "stale" || res.code === "prebill-not-in-review"
            ? et[`error.${res.code}`]
            : et["error.generic"];
      setMessage({ text, error: true });
      if (res.code === "stale") refreshAfterTotal();
      return;
    }
    refreshAfterTotal(res.data.sections);
    setMessage({ text: et.undone, error: false });
  }

  /** The next Pre-bill on Minhas revisões that still has sections for the User to review (mineOpen > 0), skipping finished ones. */
  async function nextPrebill() {
    const res = await api.get<PrebillListPage>("/api/prebills?tab=mine-to-review&pageSize=100");
    const other = res.ok
      ? res.data.items.find((p) => p.id !== id && isOpenPrebill(p.state) && (p.mineOpen ?? 0) > 0)
      : undefined;
    if (!other) {
      setMessage({ text: w.noNextPrebill, error: false });
      return;
    }
    landed.current = false;
    navigate(`/prebills/${other.id}`);
  }

  // ADR-0060 §3: the new batch would be refused without a Default Pre-bill Reviewer who may review, so ask before cancelling anything.
  async function askRegenerate() {
    const ready = await api.get<BatchReadiness>("/api/prebill-batches/readiness");
    const code = ready.ok ? ready.data.refusal?.code : undefined;
    if (code) {
      setBanner({
        kind: "error",
        text: code === "default-reviewer-ineligible" ? m.defaultReviewerIneligible : m.defaultReviewerRequired,
      });
      return;
    }
    setDialog("regenerate");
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
        reason:
          res.status === 409
            ? m.inBatch
            : res.problems.some((p) => p.code === "default-reviewer-required")
              ? m.defaultReviewerRequired
              : res.problems.some((p) => p.code === "default-reviewer-ineligible")
                ? m.defaultReviewerIneligible
                : m.actionError,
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

  const navigator =
    nav && counts ? (
      <Navigator
        nav={nav}
        list={list}
        counts={counts}
        reviewers={navState.reviewers}
        partial={partial}
        more={navState.more}
        loadingMore={navState.loadingMore}
        onMore={navState.loadMore}
        refused={navState.refused}
        sectionNames={prebill.sectionNames ?? false}
        current={matterId}
        segment={segment}
        sort={navQuery.sort}
        conditions={navQuery.conditions}
        names={names}
        search={query}
        currency={prebill.currency}
        hrefOf={hrefOf}
        allHref={allHref}
        onSegment={(s) => setParam("seg", s)}
        onSort={navQuery.setSort}
        onConditions={navQuery.setConditions}
        onClearView={navQuery.clear}
        onSearch={(text) => {
          setQuery(text);
          setParam("q", text.trim() || null);
        }}
        onPick={() => navDrawer && toggleDrawer(false)}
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
            <Badge tone={prebillTone(prebill.state)} data-testid="prebill-state">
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
            {/* The separator wraps with the label, never alone on a line of its own (a phone). */}
            <span className="inline-flex items-center gap-x-2">
              <span aria-hidden>·</span>
              <BillingOfficeLabel officeId={prebill.billingOfficeId} />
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
            ref={drawerOpener}
            variant="outline"
            size="sm"
            className="mb-1 lg:hidden"
            onClick={() => toggleDrawer(true)}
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
            onClick={() => setNavChoice(!navHidden)}
            aria-pressed={!navHidden}
            title={navHidden ? w.toggleNavShow : w.toggleNavHide}
            aria-label={navHidden ? w.toggleNavShow : w.toggleNavHide}
            aria-keyshortcuts={singleKeys ? "[" : undefined}
            data-testid="nav-toggle"
          >
            <Icon name={navHidden ? "menu" : "menu_open"} size="sm" />
          </Button>
          {/* One line at any width: on a phone the tabs scroll sideways in their strip rather than wrap, so the lines keep their room. */}
          <div
            role="tablist"
            aria-label={m.tabsLabel}
            className="mr-auto flex max-w-full min-w-0 overflow-x-auto overflow-y-hidden"
          >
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
                  "-mb-px shrink-0 border-b-[3px] px-3 py-1.5 text-sm whitespace-nowrap hover:bg-muted",
                  tab === t
                    ? "border-primary font-semibold text-foreground"
                    : "border-transparent text-muted-foreground",
                )}
              >
                {tabLabel[t]}
              </button>
            ))}
          </div>
          <span data-tour="prebill-edit-total" className="pb-1">
            <EditTotalHeaderButton
              why={prebillTotalWhy}
              onOpen={() => setEditTotal({ scope: { scope: "prebill" }, title: et["title.prebill"] })}
            >
              <Icon name="calculate" size="sm" /> <span className="hidden xl:inline">{et.headerButton}</span>
              <span className="sr-only xl:hidden">{et["menu.prebill"]}</span>
            </EditTotalHeaderButton>
          </span>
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
            <Button variant="outline" size="sm" disabled={!!regenerateReason} onClick={() => void askRegenerate()}>
              <Icon name="refresh" size="sm" /> {m.regenerate}
            </Button>
          </span>
        </div>
      )}

      {marking !== null && (
        <div
          role="status"
          data-testid="items-marking"
          className="flex shrink-0 items-center gap-2 rounded-sm border px-3 py-1.5 text-sm text-muted-foreground"
        >
          <Icon name="sync" size="sm" />
          {format(m.itemsMarking, { progress: String(marking) })}
        </div>
      )}

      <IssuePanel prebill={prebill} version={reload} onChanged={() => setReload((n) => n + 1)} />

      <div className="flex min-h-0 flex-1" data-workspace ref={setWorkspace}>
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
            ref={drawer}
            className="fixed inset-0 z-40 flex flex-col bg-background lg:hidden"
            onKeyDown={trapDrawer}
          >
            <div className="flex shrink-0 items-center justify-between border-b px-3 py-2">
              <span className="text-sm font-semibold">{w.navLabel}</span>
              <Button variant="ghost" size="sm" onClick={() => toggleDrawer(false)} aria-label={w.closeNav} autoFocus>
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
              {message.undoAct && (
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => void undoAct(message.undoAct!.eventId)}
                  data-testid="workspace-undo-act"
                >
                  <Icon name="undo" size="sm" /> {et.undo}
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
                origin={detail.reviewerOrigin}
                me={me}
                next={nextInList ? { code: nextInList.code } : null}
                autoAdvance={autoAdvance}
                onAutoAdvance={(on) => preferences.set(AUTO_ADVANCE_PREFERENCE, on ? null : "off")}
                onNext={() => nextInList && go(nextInList.matterId)}
                onActed={(action, done, label) => void acted(action, done, label)}
                onStale={() => {
                  setSectionVersion((v) => v + 1);
                  setNavVersion((v) => v + 1);
                }}
                editTotal={{
                  label: et["menu.section"],
                  why: totalWhy(
                    editTotalWhyNot({
                      scope: "section",
                      prebillState: prebill.state,
                      can,
                      section: sectionCtx,
                      count: detail.section.lines,
                    }),
                    detail.section.lines,
                  ),
                  onOpen: () =>
                    setEditTotal({
                      scope: { scope: "section", matterId: detail.section.matterId, code: detail.section.matterCode },
                      title: format(et["title.section"], { code: detail.section.matterCode }),
                    }),
                }}
              />
              {detail.section.review.reviewerId !== null &&
                detail.section.review.reviewerId === me &&
                reviewOwn &&
                isOpenSection(detail.section.review.state) &&
                inReview && (
                  <p
                    role="note"
                    className="shrink-0 rounded-sm border-l-[3px] border-primary bg-secondary px-3 py-1 text-xs"
                    data-testid="workspace-your-turn"
                    data-tour="workspace-your-turn"
                  >
                    {format(w.yourTurn, { n: count(ownLeft) })}
                    {nextOwnRow && (
                      <>
                        {" "}
                        {format(nextOwnRow.matterId === nextInList?.matterId ? w.yourTurnNext : w.yourTurnNextOwn, {
                          code: nextOwnRow.code,
                        })}
                      </>
                    )}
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
              {/* The grid is the one region that scrolls, with its header and totals row stuck to it and its pager in the
                  footer (one scroll level). The section's details live in the panel on the right (§2.4). */}
              <section
                aria-label={m.linesTitle}
                className="flex min-h-0 flex-1 flex-col gap-1"
                data-tour="section-lines"
              >
                <LinesFilterBar
                  query={lineQuery}
                  amounts={amounts}
                  categories={categoriesList}
                  professionals={choicesResult.status === "ok" ? choicesResult.data.professionals : []}
                  matters={null}
                  lineFacts={prebill.lineFacts ?? false}
                  openRef={openLineFilter}
                />
                <LinesGrid
                  key={`${prebill.id}-${detail.section.position}-${gridEpoch}-${lineFilter}-${lineSort}`}
                  lineView={{ filter: lineFilter, sort: lineSort }}
                  sorting={{ keys: lineQuery.sort, onSort: lineQuery.setSort }}
                  onFilterKey={() => openLineFilter.current?.()}
                  prebillId={prebill.id}
                  scope={{
                    kind: "section",
                    position: detail.section.position,
                    rows: detail.lineRows,
                    code: detail.section.matterCode,
                  }}
                  currency={prebill.currency}
                  amounts={amounts}
                  label={format(m.gridLabel, { code: detail.section.matterCode })}
                  hours={hours}
                  categories={categories}
                  version={sectionVersion}
                  editing={{
                    matterId: detail.section.matterId,
                    contentVersion: detail.section.review.contentVersion,
                    ctx: { prebillState: prebill.state, review: detail.section.review, me, reviewAny, can },
                    feesGross: detail.section.feesGross,
                    choices: choicesResult.status === "ok" ? choicesResult.data : null,
                    increment: timeSettings.status === "ok" ? timeSettings.data.incrementMinutes : 1,
                    period: { from: prebill.feesFrom, to: prebill.feesTo },
                    editTotal: {
                      why: (scope, lines) =>
                        totalWhy(
                          editTotalWhyNot({ scope, prebillState: prebill.state, can, section: sectionCtx, lines }),
                        ),
                      open: (scope, lines) => openLinesTotal(scope, lines, detail.section.matterId),
                    },
                    onEdited: (sections) => {
                      setSectionVersion((v) => v + 1);
                      setReload((v) => v + 1);
                      // The answer carries the touched sections' totals and states: patch those rows, never re-read the list (§11).
                      if (sections) navState.patch((n) => patchNavTotals(n, sections));
                      else setNavVersion((v) => v + 1);
                    },
                  }}
                  panel={{
                    open: panelOpen,
                    docked,
                    onToggle: togglePanel,
                    host: panelTab === "line" ? lineHost : null,
                    instructionsWhy:
                      prebill.state !== "InReview"
                        ? im.closed
                        : reviewAny || sectionReviewer(detail)
                          ? undefined
                          : pm.noInstructionWrite,
                  }}
                />
              </section>
            </>
          )}

          {tab === "review" && !matterId && (
            <div className="flex shrink-0 flex-wrap items-center gap-2">
              <h2 className="sr-only">{w.allSections}</h2>
              <div
                role="radiogroup"
                aria-label={gl.allView}
                className="inline-flex overflow-hidden rounded-sm border text-xs"
                data-tour="prebill-all-view"
              >
                {(["lines", "matters"] as const).map((v) => (
                  <button
                    key={v}
                    type="button"
                    role="radio"
                    aria-checked={allView === v}
                    title={v === "lines" ? gl.allViewLinesHint : gl.allViewMattersHint}
                    className={cn(
                      "px-2.5 py-1",
                      allView === v ? "bg-primary text-primary-foreground" : "hover:bg-secondary",
                    )}
                    onClick={() => setParam("show", v === "lines" ? null : v)}
                    data-testid={`all-view-${v}`}
                  >
                    {v === "lines" ? gl.allViewLines : gl.allViewMatters}
                  </button>
                ))}
              </div>
              <p className="text-xs text-muted-foreground">
                {allView === "lines" ? gl.allViewLinesHint : gl.allViewMattersHint}
              </p>
            </div>
          )}

          {tab === "review" && !matterId && allView === "lines" && nav && (
            <section aria-label={gl.allLinesLabel} className="flex min-h-0 flex-1 flex-col" data-tour="all-lines">
              {(rows.length > grouped.length || (partial && navState.more)) && (
                <p role="status" className="shrink-0 pb-1 text-xs text-muted-foreground" data-testid="all-lines-cut">
                  {format(gl.allLinesCut, { n: count(grouped.length) })}
                </p>
              )}
              <LinesFilterBar
                query={lineQuery}
                amounts={amounts}
                categories={categoriesList}
                professionals={choicesResult.status === "ok" ? choicesResult.data.professionals : []}
                matters={allMatters}
                lineFacts={prebill.lineFacts ?? false}
                openRef={openLineFilter}
              />
              <LinesGrid
                key={`${prebill.id}-all-${grouped.map((row) => row.position).join(",")}-${lineFilter}`}
                lineView={{ filter: lineFilter, sort: "" }}
                sorting={{ keys: [], onSort: () => {}, disabledReason: gl.filterSortAll }}
                onFilterKey={() => openLineFilter.current?.()}
                prebillId={prebill.id}
                scope={{
                  kind: "all",
                  sections: grouped,
                  everything: !partial && segment === "all" && !query.trim() && navQuery.conditions.length === 0,
                  reviewerName: (who) => {
                    const p = who ? navState.reviewers.find((x) => x.id === who) : undefined;
                    return p ? (p.name ?? p.initials) : null;
                  },
                  stateLabel: (row) => r[`sectionState.${row.state}`],
                  hrefOf,
                }}
                currency={prebill.currency}
                amounts={amounts}
                label={gl.allLinesLabel}
                hours={hours}
                categories={categories}
                version={reload}
              />
            </section>
          )}

          {tab === "review" && !matterId && allView === "matters" && (
            <DataRegion className="flex flex-col gap-4">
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
              {tab === "professionals" && (
                <ProfessionalsTab
                  {...shared}
                  version={reload}
                  editTotal={{
                    why: (row) =>
                      totalWhy(
                        editTotalWhyNot({ scope: "professional", prebillState: prebill.state, can, count: row.lines }),
                        row.lines,
                      ),
                    open: (row) => {
                      const name = row.name ?? row.initials ?? "—";
                      setEditTotal({
                        scope: {
                          scope: "professional",
                          professionalId: row.professionalId,
                          name,
                          categoryId: row.categoryId,
                          rate: row.rate,
                        },
                        title: format(et["title.professional"], { name }),
                      });
                    },
                  }}
                />
              )}
              {tab === "payors" && <PayorsTab {...shared} />}
              {tab === "instructions" && <InstructionsPanel prebillId={prebill.id} inReview={inReview} />}
              {tab === "history" && <HistoryTab prebill={prebill} version={reload} />}
            </DataRegion>
          )}
        </div>
        {tab === "review" && detail && detail.section.review && panelOpen && (
          <DetailPanel
            modal={!docked}
            tab={panelTab}
            onTab={setPanelTab}
            onClose={togglePanel}
            lineHost={setLineHost}
            caseContent={
              <SectionDetails
                prebill={prebill}
                detail={detail}
                editedLines={held.find((row) => row.matterId === detail.section.matterId)?.editedLines ?? null}
                sectionReviewer={sectionReviewer(detail)}
              />
            }
          />
        )}
      </div>

      {editTotal && (
        <EditTotalDialog
          prebillId={prebill.id}
          currency={prebill.currency}
          scope={editTotal.scope}
          title={editTotal.title}
          netBefore={prebill.totals?.feesNet ?? null}
          onClose={() => setEditTotal(null)}
          onApplied={editTotalApplied}
        />
      )}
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
