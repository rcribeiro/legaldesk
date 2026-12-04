import { useEffect, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router";

import { useApiClient, type ApiResult } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText as describe, wallClock } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { useCurrentUser } from "@/auth/current-user";
import { DataPage, DataRegion } from "@/components/list/data-page";
import {
  EmptyState,
  FilterBar,
  KeysetRestartNotice,
  ListError,
  ResultCount,
  KeysetPager,
  type FilterDefinition,
} from "@/components/list/list-controls";
import type { Condition, FilterField } from "@/components/list/list-query";
import { ExportButton } from "@/components/list/sort-filter";
import { useCursorRecovery, useKeysetUrl, useListUrl } from "@/components/list/use-list-url";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Icon } from "@/components/ui/icon";
import { Banner } from "@/components/ui/banner";
import { PageUnavailable } from "@/components/page-unavailable";
import { listMessages } from "@/components/list/messages";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dataIssueMessages } from "@/features/data-issues/messages";
import { ebillingMessages } from "@/features/ebilling/messages";

import {
  loadMatter,
  matterCode,
  matterLabel,
  professionalLabel,
  TEAM_COUNT_PATH,
  TEAM_RECORD_COUNT_PATH,
  TEAM_RECORD_SEARCH,
  TEAM_SEE_SEARCH,
  TEAM_UNLOCK_COUNT_PATH,
  teamRightsPath,
  rightOn,
  useMyProfessional,
  type ManagedProfessional,
  type PickedMatter,
  type ProfessionalOption,
  isDayClosed,
  minOpenDay,
  type CutoffStatus,
  type TimeEntry,
  type TimeEntryPage,
  type TimeEntrySettings,
} from "./api";
import { addDays, formatDuration, weekStart } from "./duration";
import { useMatterFilter } from "./matter-filter";
import { approvalMessages } from "./approval-messages";
import { CopyEntryDialog, CopyResults, type CopyBatch } from "./copy-dialog";
import { CopyMattersDialog } from "./copy-matters-dialog";
import { copyMessages } from "./copy-messages";
import { timeEntryMessages } from "./messages";
import { ShareDialog } from "./share-dialog";
import { TimeEntriesTable } from "./time-entries-table";
import { TimeEntryForm } from "./time-entry-form";
import { ProfessionalPicker } from "./professional-picker";
import { WeekNavigator } from "./week-navigator";
import { WeekGrid } from "./week-grid";
import { MonthCalendar } from "./month-calendar";
import { monthMessages } from "./month-messages";
import { weekGridMessages } from "./week-grid-messages";
import type { TimerList } from "@/features/time-entries/timer-api";
import { timerStore } from "@/features/time-entries/timer-store";

const DEFAULT_SETTINGS: TimeEntrySettings = { incrementMinutes: 10, display: "HM", maxMinutesPerDay: 1440 };
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;

/**
 * The Timesheet: a week of the User's time entries, with the quick add "Lançar horas" on top
 * (docs/ux/reference-patterns.md). `/time-entries/new` opens the quick add; `?matterId=` presets the Matter and filters
 * the list; `?entry=<id>` opens an entry for editing; `?range=all` lists every date (the Home Dashboard's "Horas não faturadas"
 * links there, so the list shows the Widget's total). The Active Profile's Permissions decide whose time the User sees and
 * records (ADR-0036), and so do the User's Work Groups: a Leader sees and records their team's time as each group allows, and
 * `?professionalId=team` ("Minha equipe") lists the User's own time and their team's (ADR-0043).
 */
export function TimeEntriesPage({ quickAdd = false }: { quickAdd?: boolean }) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { today } = useCurrentUser();
  const { can } = useAccess();
  // Lists beyond the User's own and team: everyone's with view-all or approve-any; with record-for-others, the entries they
  // recorded for others (the server narrows it, ADR-0036 §11). Recording for someone else: record-for-others.
  const seesAll =
    can("time-entries.view-all") || can("time-entries.approve-any") || can("time-entries.record-for-others");
  const recordsForOthers = can("time-entries.record-for-others");
  // The User's team through Work Groups with the time-entries purpose, with what they may do for each (ADR-0043).
  // Counts only (the User's own Professional included in each total); the rights come for the rows shown, below.
  const teamCount = useApi<{ total: number }>(TEAM_COUNT_PATH);
  // Recording for the team needs time-entries.edit-team besides the group's right (leading is scope, ADR-0043 amendment).
  const editsTeam = can("time-entries.record") && can("time-entries.edit-team");
  const recordCount = useApi<{ total: number }>(editsTeam ? TEAM_RECORD_COUNT_PATH : null);
  // Leaders unlock their Members' days only with time-entries.unlock-team-periods (ADR-0042 amendment 2026-12-01).
  const unlockCount = useApi<{ total: number }>(
    !can("time-entries.unlock-periods") && can("time-entries.unlock-team-periods") ? TEAM_UNLOCK_COUNT_PATH : null,
  );
  const hasTeam = teamCount.status === "ok" && teamCount.data.total > 1;
  const recordsForTeam = recordCount.status === "ok" && recordCount.data.total > 1;
  const leadsMembers = unlockCount.status === "ok" && unlockCount.data.total > 0;
  const recordsForSomeone = recordsForOthers || recordsForTeam;
  const seesOthers = seesAll || hasTeam;
  const { m, format: fmt, date: dateOf } = useI18n(timeEntryMessages);
  const { m: em } = useI18n(ebillingMessages);
  const { m: pm } = useI18n(problemMessages);
  const { m: dm } = useI18n(dataIssueMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: am } = useI18n(approvalMessages);
  const myAnswer = useMyProfessional();
  const me = myAnswer === "failed" ? null : myAnswer;
  const settingsResult = useApi<TimeEntrySettings>("/api/time-entries/settings");
  const settings = settingsResult.status === "ok" ? settingsResult.data : DEFAULT_SETTINGS;
  // How time is billed is a Permission (docs/specs/access-by-permission.md §3.3): every billing detail with view-billing; the
  // Billable Time of one's own entries with view-own-billable-time (the server sends it only for those).
  const viewsBilling = can("time-entries.view-billing");
  const showBillable = viewsBilling || can("time-entries.view-own-billable-time");
  const cutoffResult = useApi<CutoffStatus>("/api/time-entries/cutoff/status");
  const cutoff = cutoffResult.status === "ok" && cutoffResult.data.enabled ? cutoffResult.data : null;
  // The days the User can no longer record or change; none for exempt Profiles (time-entries.closed-period).
  const closedThrough = cutoff && !cutoff.exempt ? cutoff.closedThrough : null;
  // Each Professional's days close on their Office's calendar (ADR-0054 §4): another Professional's status is fetched once
  // when the User records or sees their time; until it arrives, the User's own.
  const [others, setOthers] = useState<Record<string, CutoffStatus>>({});
  // Whom the quick-add form records for: the banner then speaks of their Office's calendar (a secretary recording a partner's time).
  const [recordingFor, setRecordingFor] = useState("");
  const asked = useRef(new Set<string>());
  const statusFor = (professionalId: string | null | undefined): CutoffStatus | null => {
    if (!cutoff || !professionalId || professionalId === me?.id) return cutoff;
    if (!asked.current.has(professionalId)) {
      asked.current.add(professionalId);
      void api
        .get<CutoffStatus>(`/api/time-entries/cutoff/status?professionalId=${professionalId}`)
        .then((r) => r.ok && setOthers((all) => ({ ...all, [professionalId]: r.data })));
    }
    return others[professionalId] ?? cutoff;
  };
  const isClosed = (professionalId: string | null | undefined, day: string) =>
    isDayClosed(statusFor(professionalId), professionalId, day);
  const minDay = (professionalId: string | null | undefined) => minOpenDay(statusFor(professionalId), professionalId);
  const {
    params,
    sort,
    conditions,
    go: goList,
    setSort,
    isDefaultSort,
    clearAll,
    api: listParams,
  } = useListUrl("-workedOn,-createdAt");
  const activityTypes = useApi<{ id: string; name: string }[]>("/api/activity-types");
  const [addOpen, setAddOpen] = useState(quickAdd);
  const [refresh, setRefresh] = useState(0);
  // A message handed over by the page that came before (saving a Timer ends on the Timesheet, a page of its own).
  const location = useLocation();
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(() => {
    const handed = (location.state as { banner?: string } | null)?.banner;
    return handed ? { kind: "ok", text: handed } : null;
  });
  // Shown once: the handed message leaves the history entry, so F5 or Back don't show it again.
  useEffect(() => {
    if ((location.state as { banner?: string } | null)?.banner)
      navigate({ pathname: location.pathname, search: location.search }, { replace: true, state: null });
  }, [location.state, location.pathname, location.search, navigate]);
  // Copying (docs/specs/timesheet-productivity.md §3.2): the entry being copied, and the last copy's answer with its retry list.
  const [copying, setCopying] = useState<TimeEntry | null>(null);
  const copyWeekKey = useRef<{ target: string; key: string } | null>(null);
  const [copyingToMatters, setCopyingToMatters] = useState<TimeEntry | null>(null);
  const [sharing, setSharing] = useState<TimeEntry | null>(null);
  const [copyBatch, setCopyBatch] = useState<CopyBatch | null>(null);
  // A new answer remounts the result box, so its retry state never carries over from the last one.
  const [copyRun, setCopyRun] = useState(0);
  const { confirm, dialog: confirmDialog } = useConfirm();
  const { m: cm, format: cformat } = useI18n(copyMessages);
  const [filterMatter, setFilterMatter] = useState<PickedMatter | null>(null);
  const [filterProfessional, setFilterProfessional] = useState<ProfessionalOption | null>(null);

  const fromParam = params.get("from") ?? "";
  const toParam = params.get("to") ?? "";
  // A range other than a week (the Home Dashboard links to a month: the list then shows the Widget's total). Up to 62 days.
  const ranged =
    ISO_DATE.test(fromParam) &&
    ISO_DATE.test(toParam) &&
    toParam >= fromParam &&
    toParam <= addDays(fromParam, 61) &&
    !(fromParam === weekStart(fromParam) && toParam === addDays(fromParam, 6));
  const from = ranged ? fromParam : weekStart(ISO_DATE.test(fromParam) ? fromParam : today);
  const to = ranged ? toParam : addDays(from, 6);
  // Every date: no range in the query, no day tiles; the week buttons go back to weeks.
  const allDates = params.get("range") === "all";
  const dayParam = params.get("day") ?? "";
  const day = !allDates && dayParam >= from && dayParam <= to ? dayParam : "";
  const matterId = params.get("matterId") ?? "";
  const entryId = params.get("entry") ?? "";
  const withIssues = params.get("withIssues") ?? "";
  // "Salvar como lançamento" from the header Timer: /time-entries/new?timer=<id> (docs/specs/timesheet-productivity.md §3.1).
  const timerId = params.get("timer") ?? "";
  const timers = useApi<TimerList>(timerId ? "/api/timers" : null);
  const timer = timers.status === "ok" ? timers.data.timers.find((t) => t.id === timerId) : undefined;
  // A link to a Timer that is gone (saved in another tab, deleted): said, never a blank entry in its place.
  const timerGone = !!timerId && timers.status === "ok" && !timer;
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "50");
  const rawProfessional = params.get("professionalId");
  const teamView = rawProfessional === "team" && seesOthers;
  const professionalId = teamView
    ? ""
    : seesAll
      ? rawProfessional === "all"
        ? ""
        : (rawProfessional ?? me?.id ?? "")
      : hasTeam && rawProfessional && rawProfessional !== "all"
        ? rawProfessional
        : (me?.id ?? "");
  const canRecord = recordsForSomeone || (can("time-entries.record") && !!me);
  // On the entry's own day: a Leader acts on the days they led the Professional (ADR-0043 amendment).
  const may = (entry: TimeEntry, right: "Record" | "Change" | "Delete") =>
    recordsForOthers ||
    (can("time-entries.record") &&
      (entry.professional.id === me?.id ||
        (editsTeam && rightOn(teamMember(entry.professional.id), right, entry.workedOn))));
  const mayChange = (entry: TimeEntry) => may(entry, "Change");
  // "Copiar semana anterior": one Professional's week at a time, the User's own or the one filtered (when they may record it).
  const copyWeekFor =
    !teamView &&
    !ranged &&
    !allDates &&
    professionalId &&
    (professionalId === me?.id ? can("time-entries.record") : recordsForSomeone)
      ? professionalId
      : null;
  const ready = me !== undefined && (seesAll || !!me);

  const go = (changes: Record<string, string>, next?: Condition[]) => {
    // Removing the Professional chip shows everyone's time (or the team's), not the default (the User's own).
    // Removing "Minha equipe" goes back to everyone's (or the User's own) time.
    if (changes.professionalId === "")
      changes = { ...changes, professionalId: seesAll ? "all" : teamView ? (me?.id ?? "") : "team" };
    goList(changes, next);
  };
  const matterFilter = useMatterFilter("matterId", m.matter, conditions);
  const advanced: FilterField[] = [
    matterFilter,
    { key: "workedOn", label: m.date, type: "date" },
    { key: "minutes", label: m.minutes, type: "number" },
    ...(showBillable ? [{ key: "billableMinutes", label: m.billableMinutes, type: "number" as const }] : []),
    // Productive Time (prebill-review.md §3.11): shown when the Tenant Setting is on; filters need time-entries.view-billing.
    ...(viewsBilling && settings.showProductiveTime
      ? [{ key: "productiveMinutes", label: m.productiveMinutes, type: "number" as const }]
      : []),
    { key: "narrative", label: m.narrative, type: "longText" },
    {
      key: "activityTypeId",
      label: m.activityType,
      type: "reference",
      options: (activityTypes.status === "ok" ? activityTypes.data : []).map((t) => ({ value: t.id, label: t.name })),
    },
    { key: "billable", label: m.billable, type: "boolean" },
    { key: "copied", label: cm.copied, type: "boolean" },
    ...(viewsBilling
      ? [
          {
            key: "billingStatus",
            label: m.billingStatus,
            type: "enum" as const,
            options: [
              { value: "Unbilled", label: m.unbilled },
              { value: "Billed", label: m.billed },
              { value: "WrittenOff", label: m.writtenOff },
            ],
          },
        ]
      : []),
    {
      key: "approvalStatus",
      label: m.approval,
      type: "enum",
      options: [
        { value: "Pending", label: am.pending },
        { value: "Approved", label: am.approved },
        { value: "Rejected", label: am.rejected },
      ],
    },
    ...(viewsBilling
      ? [
          { key: "reviewed", label: m.reviewed, type: "boolean" as const },
          { key: "onPreBill", label: m.onPreBill, type: "boolean" as const },
          { key: "deferredUntil", label: m.deferredUntil, type: "date" as const },
        ]
      : []),
    // E-billing codes copied onto the entry (ADR-0037 §4).
    { key: "ebillingCodeSet", label: em.codeSet, type: "text" },
    { key: "ebillingPhase", label: em.entryPhase, type: "text" },
    { key: "ebillingTask", label: em.entryTask, type: "text" },
    { key: "ebillingActivity", label: em.entryActivity, type: "text" },
  ];

  // count: a later page counts again when its first page's totals aren't known (a link) or an edit changed them (refresh).
  const query = (range: { from: string; to: string }, size: number, after = "") =>
    new URLSearchParams(
      Object.entries({
        ...range,
        professionalId,
        team: teamView ? "true" : "",
        matterId,
        withIssues,
        after,
        count: after && (keyset.needsCount || refresh > 0) ? "true" : "",
        pageSize: String(size),
        r: String(refresh),
      }).filter(([, v]) => v),
    ).toString() + listParams;
  const range = allDates ? { from: "", to: "" } : day ? { from: day, to: day } : { from, to };
  const gridRequested =
    (params.get("view") === "week-grid" || params.get("view") === "month") &&
    !teamView &&
    !ranged &&
    !allDates &&
    !!professionalId;
  // The list isn't read while the Week Grid or the Month Calendar shows (each reads its own data).
  const list = useApi<TimeEntryPage>(
    ready && !gridRequested ? `/api/time-entries?${query(range, pageSize, keyset.after)}` : null,
  );
  // The API counts and sums on the first page only: the next pages keep the first page's (ADR-0048).
  const listData = list.status === "ok" ? keyset.withSummary(list.data) : null;
  const recovery = useCursorRecovery(list, keyset);
  // The Week Grid (docs/specs/timesheet-productivity.md §3.6): one Professional's week at a time, at most 200 entries.
  const { m: gm } = useI18n(weekGridMessages);
  const gridProfessional = !teamView && !ranged && !allDates && professionalId ? professionalId : "";
  const gridView = params.get("view") === "week-grid" && !!gridProfessional;
  // The Month Calendar (§3.7): the month of ?month= (yyyy-MM-01); else of the day asked for (?day=, or ?from= before it is
  // rounded to its week's Monday: a week that starts in the month before must not show that month); else of today when
  // today is in the week shown, or of that week's Monday.
  const { m: mm } = useI18n(monthMessages);
  const monthView = params.get("view") === "month" && !!gridProfessional;
  const monthParam = params.get("month") ?? "";
  const askedDay = ISO_DATE.test(dayParam)
    ? dayParam
    : ISO_DATE.test(fromParam)
      ? fromParam
      : today >= from && today <= addDays(from, 6)
        ? today
        : from;
  const monthShown = /^\d{4}-\d{2}-01$/.test(monthParam) ? monthParam : `${askedDay.slice(0, 7)}-01`;
  const grid = useApi<TimeEntryPage>(
    gridView && ready
      ? `/api/time-entries?professionalId=${gridProfessional}&from=${from}&to=${addDays(from, 6)}&pageSize=200&r=${refresh}`
      : null,
  );
  // What the User may do with the team's rows on screen (Work Groups, ADR-0043); the server checks each entry's day again.
  const shownOthers =
    hasTeam && !recordsForOthers && list.status === "ok"
      ? [...new Set(list.data.items.map((e) => e.professional.id).filter((id) => id !== me?.id))].sort()
      : [];
  const rightsResult = useApi<{ items: ManagedProfessional[] }>(
    shownOthers.length ? teamRightsPath(shownOthers) : null,
  );
  const teamMember = (id: string) =>
    rightsResult.status === "ok" ? rightsResult.data.items.find((p) => p.id === id) : undefined;
  // With a day chosen, the tiles and totals still show the whole week.
  const week = useApi<TimeEntryPage>(ready && day ? `/api/time-entries?${query({ from, to }, 1)}` : null);
  const summary = day ? (week.status === "ok" ? week.data : null) : listData;
  const editing = useApi<TimeEntry>(entryId ? `/api/time-entries/${entryId}?r=${refresh}` : null);

  useEffect(() => {
    if (!matterId) return;
    let current = true;
    void loadMatter(api, matterId).then((loaded) => current && setFilterMatter(loaded));
    return () => {
      current = false;
    };
  }, [api, matterId]);

  // Label for the Professional chip when it isn't the admin's own (e.g. a shared link); loaded once per Professional.
  const otherProfessional = seesOthers && professionalId && professionalId !== me?.id ? professionalId : "";
  useEffect(() => {
    if (!otherProfessional) return;
    let current = true;
    void api
      .get<{ id: string; initials: string; displayName: string | null; person: { name: string } | null }>(
        `/api/professionals/${otherProfessional}`,
      )
      .then((r) => {
        if (current && r.ok) setFilterProfessional({ ...r.data, name: r.data.person?.name ?? "" });
      });
    return () => {
      current = false;
    };
  }, [api, otherProfessional]);

  const problemText = (r: Extract<ApiResult<unknown>, { ok: false }>) =>
    r.status === 409
      ? pm.conflict
      : r.problems.length
        ? r.problems.map((p) => describe(p, pm, dateOf, pm.endOfDay)).join(" ")
        : r.message;

  async function duplicate(entry: TimeEntry) {
    setBanner(null);
    const r = await api.post<TimeEntry>(`/api/time-entries/${entry.id}/duplicate`, { workedOn: today });
    if (!r.ok) return setBanner({ kind: "error", text: problemText(r) });
    setBanner({ kind: "ok", text: m.entryDuplicated });
    setRefresh((x) => x + 1);
  }

  async function copyLastWeek(professional: string) {
    setBanner(null);
    const ok = await confirm({
      title: cformat(cm.confirmCopyWeek, {
        from: dateOf(addDays(from, -7)),
        to: dateOf(addDays(from, -1)),
        target: dateOf(from),
      }),
      description: cm.copyLastWeekHelp,
      confirmLabel: cm.copy,
    });
    if (!ok) return;
    // The same key until the copy of this week for this Professional is answered: a retry after a timeout answers the copies
    // already saved instead of copying again (spec §3.2, Idempotency-Key); a new copy after an answer gets a new key.
    const target = `${professional}:${from}`;
    if (copyWeekKey.current?.target !== target) copyWeekKey.current = { target, key: crypto.randomUUID() };
    const r = await api.post<CopyBatch>(
      "/api/time-entries/copy-week",
      { professionalId: professional, fromWeek: addDays(from, -7), toWeek: from },
      { "Idempotency-Key": copyWeekKey.current.key },
    );
    if (!r.ok) {
      if (r.status >= 400 && r.status < 500) copyWeekKey.current = null; // refused before copying: nothing was saved
      return setBanner({ kind: "error", text: problemText(r) });
    }
    copyWeekKey.current = null;
    setCopyBatch(r.data);
    setCopyRun((n) => n + 1);
    setRefresh((x) => x + 1);
  }

  async function remove(entry: TimeEntry) {
    setBanner(null);
    const r = await api.del(`/api/time-entries/${entry.id}?version=${entry.version}`);
    if (!r.ok) return setBanner({ kind: "error", text: problemText(r) });
    setBanner({ kind: "ok", text: m.entryDeleted });
    setRefresh((x) => x + 1);
  }

  function closeQuickAdd() {
    setAddOpen(false);
    if (quickAdd) navigate({ pathname: "/time-entries", search: params.toString() }, { replace: true });
  }

  const filters: FilterDefinition[] = [];
  if (teamView) {
    filters.push({
      key: "professionalId",
      label: m.professional,
      chipOnly: true,
      options: [{ value: "team", label: m.myTeam }],
    });
  } else if (seesOthers && professionalId) {
    const chosen =
      me?.id === professionalId
        ? professionalLabel({ ...me, name: me.person.name })
        : filterProfessional?.id === professionalId
          ? professionalLabel(filterProfessional)
          : "…";
    filters.push({
      key: "professionalId",
      label: m.professional,
      chipOnly: true,
      options: [{ value: professionalId, label: chosen }],
    });
  }
  if (seesAll) {
    filters.push({ key: "withIssues", label: dm.issuesFilter, options: [{ value: "true", label: dm.withIssues }] });
  }
  if (matterId) {
    const label = filterMatter?.id === matterId ? matterLabel(filterMatter) : "…";
    filters.push({ key: "matterId", label: m.matter, chipOnly: true, options: [{ value: matterId, label }] });
  }

  const header = (
    <div className="flex flex-wrap items-center gap-3">
      <h1 id="time-entries-heading" className="mr-auto text-xl font-semibold">
        {m.timesheet}
      </h1>
      {copyWeekFor && (
        <Button
          variant="outline"
          data-tour="copy-last-week"
          title={cm.copyLastWeekHelp}
          onClick={() => void copyLastWeek(copyWeekFor)}
        >
          <Icon name="event_repeat" /> {cm.copyLastWeek}
        </Button>
      )}
      {ready && <ExportButton list="time-entries" query={query(range, 1)} count={listData ? listData.total : null} />}
      {canRecord && me !== undefined && (
        <Button
          data-tour="quick-add"
          aria-expanded={addOpen}
          aria-controls="quick-add-panel"
          onClick={() => (addOpen ? closeQuickAdd() : setAddOpen(true))}
        >
          <Icon name={addOpen ? "expand_less" : "more_time"} /> {m.recordTime}
        </Button>
      )}
    </div>
  );

  if (me === null && !seesAll && !recordsForOthers) {
    // A failed question is said as a failure, never as "you can't record time".
    if (myAnswer === "failed") return <PageUnavailable reason="failed" />;
    return (
      <section className="flex flex-col gap-4" aria-labelledby="time-entries-heading">
        {header}
        <EmptyState icon="person_off" title={m.noProfessionalTitle} body={m.noProfessionalBody} />
      </section>
    );
  }

  const editEntry = editing.status === "ok" && editing.data.id === entryId ? editing.data : null;

  return (
    <DataPage aria-labelledby="time-entries-heading">
      {header}
      {/* Everything under the title scrolls as one: the forms, the week, the filters and the list (one scroll level). */}
      <DataRegion className="flex flex-col gap-4">
        {entryId && (
          <div className="flex flex-col gap-2">
            <h2 className="text-base font-semibold">{m.editEntry}</h2>
            {editing.status === "error" && <p role="alert">{pm["not-found"]}</p>}
            {editEntry?.locked && (
              <p role="alert" className="text-sm text-muted-foreground">
                <Icon name="lock" className="mr-1 align-[-2px]" />
                {pm["entry-locked"]}{" "}
                <Button variant="ghost" size="sm" onClick={() => go({ entry: "" })}>
                  {m.close}
                </Button>
              </p>
            )}
            {editEntry && !editEntry.locked && me !== undefined && (
              <TimeEntryForm
                key={`${editEntry.id}-${editEntry.version}`}
                entry={editEntry}
                recordsForOthers={recordsForSomeone}
                professionalSearchPath={recordsForOthers ? undefined : TEAM_RECORD_SEARCH}
                billedAsOnly={!mayChange(editEntry)}
                me={me}
                settings={settings}
                today={today}
                closedThrough={closedThrough}
                isClosed={isClosed}
                minDay={minDay}
                autoFocus
                onSaved={(saved) => {
                  setBanner({
                    kind: "ok",
                    text: saved.warnings?.includes("not-covered")
                      ? `${m.entryUpdated} ${m.notCoveredWarning}`
                      : m.entryUpdated,
                  });
                  go({ entry: "" });
                  setRefresh((x) => x + 1);
                }}
                onCancel={() => go({ entry: "" })}
              />
            )}
          </div>
        )}

        {timerGone && <Banner error>{m.timerGone}</Banner>}
        {addOpen && !entryId && me !== undefined && (!timerId || !!timer) && (
          <div id="quick-add-panel">
            <TimeEntryForm
              key={`new-${matterId}-${timer?.id ?? ""}`}
              timer={timer}
              initialMatterId={matterId || undefined}
              recordsForOthers={recordsForSomeone}
              professionalSearchPath={recordsForOthers ? undefined : TEAM_RECORD_SEARCH}
              me={me}
              settings={settings}
              today={today}
              closedThrough={closedThrough}
              isClosed={isClosed}
              minDay={minDay}
              autoFocus
              onSaved={(saved) => {
                setRefresh((x) => x + 1);
                // The Timer became this entry and is gone: the header reads the list again, and back to the Timesheet without
                // ?timer= (so it isn't looked for again), saying what was saved.
                if (timer) {
                  void timerStore.reload();
                  setAddOpen(false);
                  const next = new URLSearchParams(params);
                  next.delete("timer");
                  const text = fmt(m.entrySaved, {
                    time: formatDuration(saved.minutes),
                    matter: matterCode(saved.matter),
                    activity: saved.activityType.name,
                  });
                  navigate(
                    { pathname: "/time-entries", search: next.toString() },
                    { replace: true, state: { banner: text } },
                  );
                }
              }}
              onCancel={closeQuickAdd}
              onProfessionalChange={(id) => {
                setRecordingFor(id);
                statusFor(id);
              }}
            />
          </div>
        )}

        {cutoff && (
          <CutoffBanner
            status={
              addOpen && !entryId && recordingFor && recordingFor !== me?.id ? (others[recordingFor] ?? cutoff) : cutoff
            }
            professionalId={addOpen && !entryId && recordingFor ? recordingFor : (me?.id ?? null)}
          />
        )}

        <WeekNavigator
          from={from}
          today={today}
          day={day}
          allDates={allDates}
          days={summary ? (summary.days ?? []) : null}
          totals={summary ? summary.totals : null}
          showBillable={showBillable}
          onWeek={(start) => go({ from: start, to: addDays(start, 6), day: "", range: "", page: "1" })}
          onDay={(d) => go({ day: d === day ? "" : d, page: "1" })}
        />

        {seesOthers && (
          <div className="flex flex-wrap items-center gap-2" data-tour="professional-filter">
            <div className="w-full max-w-xs">
              <ProfessionalPicker
                value={null}
                label={m.filterByProfessional}
                placeholder={m.filterByProfessional}
                searchPath={seesAll ? undefined : TEAM_SEE_SEARCH}
                onChange={(picked) => {
                  if (!picked) return;
                  setFilterProfessional(picked);
                  go({ professionalId: picked.id, day: "", page: "1" });
                }}
              />
            </div>
            {seesAll && (professionalId || teamView) && (
              <Button variant="ghost" size="sm" onClick={() => go({ professionalId: "all", page: "1" })}>
                <Icon name="groups" size="sm" /> {m.allProfessionals}
              </Button>
            )}
            {hasTeam && !teamView && (
              <Button
                variant="ghost"
                size="sm"
                data-tour="team-filter"
                title={m.myTeamHelp}
                onClick={() => go({ professionalId: "team", day: "", page: "1" })}
              >
                <Icon name="diversity_3" size="sm" /> {m.myTeam}
              </Button>
            )}
          </div>
        )}

        {gridProfessional && (
          <div
            className="flex gap-1 self-start rounded-md border p-0.5"
            role="group"
            aria-label={gm.title}
            data-tour="view-switch"
          >
            <Button
              size="sm"
              variant={gridView || monthView ? "ghost" : "secondary"}
              aria-pressed={!gridView && !monthView}
              onClick={() => go({ view: "", month: "" })}
            >
              <Icon name="list" size="sm" /> {gm.list}
            </Button>
            <Button
              size="sm"
              variant={gridView ? "secondary" : "ghost"}
              aria-pressed={gridView}
              onClick={() => go({ view: "week-grid", day: "", month: "" })}
            >
              <Icon name="grid_on" size="sm" /> {gm.grid}
            </Button>
            <Button
              size="sm"
              variant={monthView ? "secondary" : "ghost"}
              aria-pressed={monthView}
              onClick={() => go({ view: "month", day: "" })}
            >
              <Icon name="calendar_month" size="sm" /> {mm.month}
            </Button>
          </div>
        )}

        <FilterBar
          filters={filters}
          values={{ professionalId: teamView ? "team" : professionalId, withIssues, matterId }}
          onChange={go}
          advanced={{ fields: advanced, conditions }}
        />

        {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

        {copyBatch && (
          <CopyResults
            key={copyRun}
            batch={copyBatch}
            onChanged={() => setRefresh((x) => x + 1)}
            onClose={() => setCopyBatch(null)}
          />
        )}
        {copying && (
          <CopyEntryDialog
            entry={copying}
            today={today}
            onClose={() => setCopying(null)}
            onDone={(batch) => {
              setCopying(null);
              setCopyBatch(batch);
              setCopyRun((n) => n + 1);
              setRefresh((x) => x + 1);
            }}
          />
        )}
        {copyingToMatters && (
          <CopyMattersDialog
            entry={copyingToMatters}
            incrementMinutes={settings.incrementMinutes}
            onClose={() => setCopyingToMatters(null)}
            onCopied={(batch) => {
              if (batch.created > 0)
                setBanner({ kind: "ok", text: cformat(cm.created, { count: String(batch.created) }) });
              setRefresh((x) => x + 1);
            }}
          />
        )}
        {sharing && (
          <ShareDialog
            entry={sharing}
            onClose={() => setSharing(null)}
            onShared={(text) => {
              setSharing(null);
              setBanner({ kind: "ok", text });
            }}
          />
        )}
        {confirmDialog}

        {gridView && gridProfessional && (
          <WeekGrid
            professionalId={gridProfessional}
            from={from}
            today={today}
            entries={grid.status === "ok" ? grid.data.items : []}
            status={grid.status}
            truncated={grid.status === "ok" && (grid.data.total ?? 0) > grid.data.items.length}
            onOpenDay={(d, matter) => go({ view: "", day: d, matterId: matter, page: "1" })}
            incrementMinutes={settings.incrementMinutes}
            isClosed={(d) => isClosed(gridProfessional, d)}
            onChanged={() => setRefresh((x) => x + 1)}
          />
        )}
        {monthView && (
          <MonthCalendar
            professionalId={gridProfessional}
            month={monthShown}
            onMonth={(first) => go({ month: first })}
            onDay={(d) =>
              go({ view: "", month: "", day: d, from: weekStart(d), to: addDays(weekStart(d), 6), page: "1" })
            }
          />
        )}
        {!gridView && !monthView && (
          <>
            <KeysetRestartNotice show={recovery.restarted} />
            {list.status === "error" && !recovery.invalid && (
              <ListError message={list.message} problems={list.problems} onClear={clearAll} />
            )}
            <ResultCount count={listData ? listData.total : null} />
            {list.status === "ok" && list.data.items.length === 0 && conditions.length > 0 ? (
              <EmptyState icon="search_off" title={lm.noResults} />
            ) : list.status === "ok" && list.data.items.length === 0 ? (
              <EmptyState
                icon="schedule"
                title={day ? m.emptyDay : m.emptyWeek}
                body={m.emptyBody}
                action={
                  !addOpen && (
                    <Button onClick={() => setAddOpen(true)}>
                      <Icon name="more_time" /> {m.recordTime}
                    </Button>
                  )
                }
              />
            ) : (
              <>
                <TimeEntriesTable
                  entries={list.status === "ok" ? list.data.items : null}
                  showProfessional={(seesAll && !professionalId) || teamView}
                  showBillableTime={showBillable}
                  showProductiveTime={!!settings.showProductiveTime}
                  sortsByBilling={viewsBilling}
                  isClosed={(x) => isClosed(x.professional.id, x.workedOn)}
                  reclassification={!!cutoff?.reclassification}
                  sort={sort}
                  onSort={setSort}
                  isDefaultSort={isDefaultSort}
                  onEdit={(entry) => {
                    setBanner(null);
                    // One form at a time, at once: the search-params update renders in a transition, so without this the quick
                    // add (with its own "Tempo") stayed on screen for a moment and typing could land in it instead.
                    setAddOpen(false);
                    go({ entry: entry.id });
                    // The page scrolls inside its data region (one scroll level), not the window.
                    document.querySelector("[data-testid='data-region']")?.scrollTo({ top: 0 });
                  }}
                  onDuplicate={(entry) => void duplicate(entry)}
                  onCopyToMatters={(entry) => {
                    setBanner(null);
                    setCopyingToMatters(entry);
                  }}
                  onCopy={(entry) => {
                    setBanner(null);
                    setCopying(entry);
                  }}
                  onShare={(entry) => {
                    setBanner(null);
                    setSharing(entry);
                  }}
                  onDelete={(entry) => void remove(entry)}
                  mayChange={mayChange}
                  mayDelete={(entry) => may(entry, "Delete")}
                  mayRecord={(entry) => may(entry, "Record")}
                  // Billed-as and billable change on Revisão por caso now (ADR-0053 §7), never from the Timesheet.
                  mayChangeBilledAs={() => false}
                />
                {list.status === "ok" && (list.data.items.length > 0 || keyset.hasPrevious) && (
                  <KeysetPager
                    from={keyset.from}
                    shown={list.data.items.length}
                    total={listData?.total}
                    hasPrevious={keyset.hasPrevious}
                    hasNext={list.data.next !== null}
                    onPrevious={() => keyset.previous(pageSize)}
                    onNext={() => {
                      if (list.data.next)
                        keyset.next(list.data.next, list.data.items.length, {
                          total: listData?.total,
                          totals: listData?.totals,
                          days: listData?.days,
                        });
                    }}
                    label={lm.pages}
                    pageSize={pageSize}
                    onPageSize={(size) => go({ pageSize: String(size), page: "" })}
                  />
                )}
              </>
            )}
          </>
        )}

        {leadsMembers && (
          <p className="text-xs text-muted-foreground">
            <Link to="/time-entries/cutoff-exceptions" className="hover:underline" data-tour="team-unlocks">
              {m.unlockTeamDays}
            </Link>
          </p>
        )}

        {can("activity-types.manage") && (
          <p className="text-xs text-muted-foreground">
            <Link to="/time-entries/activity-types" className="hover:underline">
              {m.manageActivityTypes}
            </Link>
          </p>
        )}
      </DataRegion>
    </DataPage>
  );
}

/**
 * The Cut-off banner (docs/specs/timesheet-policies.md, "Checks"): what is closed and when the next period closes, e.g.
 * "O período de 16/11 a 30/11 fecha em 02/12 às 12:00". Exempt Profiles are told they may still record in closed periods.
 */
function CutoffBanner({ status, professionalId }: { status: CutoffStatus; professionalId: string | null }) {
  const { m, format, date } = useI18n(timeEntryMessages);
  const parts: string[] = [];
  if (status.closedThrough) parts.push(format(m.cutoffClosedThrough, { date: date(status.closedThrough) }));
  if (status.next) {
    const next = status.next;
    parts.push(
      format(next.from === next.to ? m.cutoffNextDay : m.cutoffNextPeriod, {
        from: date(next.from),
        to: date(next.to),
        // Closing instants come in the firm's time zone: its wall-clock date and time, or "30/11, fim do dia".
        when: wallClock(next.closesAt, date, m.endOfDay),
      }),
    );
  }
  if (status.exempt) parts.push(m.cutoffExempt);
  // A Cut-off Unlock in force for this Professional: which days it reopens and until when (walkthrough I-18).
  else
    for (const u of status.unlocks.filter((u) => u.professionalId === professionalId))
      parts.push(
        format(m.cutoffUnlocked, { from: date(u.from), to: date(u.to), until: wallClock(u.until, date, m.endOfDay) }),
      );
  if (status.closedThrough || status.next)
    parts.push(
      status.officeName ? format(m.cutoffOfficeCalendar, { office: status.officeName }) : m.cutoffFirmCalendar,
    );
  return (
    <p role="note" data-tour="cutoff-banner" className="flex items-start gap-2 rounded-lg border bg-muted p-3 text-sm">
      <Icon name="lock_clock" className="mt-0.5 shrink-0" />
      <span>{parts.join(" ")}</span>
    </p>
  );
}
