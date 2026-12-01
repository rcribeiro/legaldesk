import { useMemo, useState, type KeyboardEvent } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { NO_CODES, type EntryCodeValues } from "@/features/ebilling/api";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { matterCode, type ActivityType, type PickedMatter, type TimeEntry } from "./api";
import { addDays, formatDuration, minutesToSave, parseDuration } from "./duration";
import { EbillingFields } from "./ebilling-fields";
import { MatterPicker, type LookupMatter } from "./matter-picker";
import { weekGridMessages } from "./week-grid-messages";

/** A copy of the drafts without one key. */
const without = (all: Record<string, string>, key: string) => {
  const next = { ...all };
  delete next[key];
  return next;
};

type Row = { matter: PickedMatter; favorite: boolean; cells: TimeEntry[][] };
type Pending = { key: string; matter: PickedMatter; day: string; minutes: number };
type Problem = { code: string; message: string; params?: Record<string, string> | null };

/**
 * The Week Grid (docs/specs/timesheet-productivity.md §3.6): Matters as rows (the Professional's Favourite Matters first, then
 * those with time this week, then rows the User adds), Monday to Sunday as columns, each cell the Worked Time on that Matter and
 * day. Keyboard first: arrows move between cells; typing a time in an empty cell asks below the grid for the Activity Type
 * (the last one used by default), the Narrative and, when the Matter is e-billed, its codes; in a cell with one entry it changes
 * that entry's time; Enter on a cell with several entries lists them; Ctrl+D copies a cell's entries to the next day. A cell
 * that can't change says why, in text under the grid as well as to screen readers. While the week loads, fails, or holds more
 * entries than were read, nothing can be typed.
 */
export function WeekGrid({
  professionalId,
  from,
  today,
  entries,
  status,
  truncated,
  incrementMinutes,
  isClosed,
  onChanged,
  onOpenDay,
}: {
  professionalId: string;
  from: string;
  today: string;
  entries: TimeEntry[];
  status: "loading" | "ok" | "error";
  /** More entries this week than were read: the grid is read-only (a hidden entry is never mistaken for a single one). */
  truncated: boolean;
  incrementMinutes: number;
  isClosed: (day: string) => boolean;
  onChanged: () => void;
  onOpenDay: (day: string, matterId: string) => void;
}) {
  const api = useApiClient();
  const { can } = useAccess();
  const { m, format, date } = useI18n(weekGridMessages);
  const { m: pm } = useI18n(problemMessages);
  const days = useMemo(() => Array.from({ length: 7 }, (_, i) => addDays(from, i)), [from]);
  const favorites = useApi<{ favorites?: LookupMatter[] }>(
    `/api/time-entries/matter-lookup?professionalId=${professionalId}&workedOn=${from}`,
  );
  const types = useApi<ActivityType[]>("/api/activity-types?active=true");
  // Each day's Hours Target, from the Month Calendar's endpoint: one call per month the week touches (two at most).
  const months = [...new Set(days.map((d) => d.slice(0, 7)))];
  const target = (month: string | undefined) =>
    month ? `/api/time-entries/month?professionalId=${professionalId}&month=${month}` : null;
  const firstMonth = useApi<{ days: { day: string; expectedMinutes: number }[] }>(target(months[0]));
  const secondMonth = useApi<{ days: { day: string; expectedMinutes: number }[] }>(target(months[1]));
  const expected = new Map(
    [firstMonth, secondMonth].flatMap((r) =>
      r.status === "ok" ? r.data.days.map((d) => [d.day, d.expectedMinutes] as const) : [],
    ),
  );
  const [added, setAdded] = useState<PickedMatter[]>([]);
  const [adding, setAdding] = useState(false);
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [pending, setPending] = useState<Pending | null>(null);
  const [lastType, setLastType] = useState("");
  const [activityTypeId, setActivityTypeId] = useState("");
  const [narrative, setNarrative] = useState("");
  const [codes, setCodes] = useState<EntryCodeValues>(NO_CODES);
  const [busy, setBusy] = useState(false);
  const [listing, setListing] = useState<{ day: string; matter: PickedMatter; entries: TimeEntry[] } | null>(null);
  const [focused, setFocused] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const ready = status === "ok" && !truncated;

  const rows = useMemo(() => {
    const byMatter = new Map<string, Row>();
    const add = (matter: PickedMatter, favorite: boolean) => {
      if (!byMatter.has(matter.id)) byMatter.set(matter.id, { matter, favorite, cells: days.map(() => []) });
    };
    if (favorites.status === "ok") (favorites.data.favorites ?? []).forEach((f) => add(f, true));
    entries.forEach((e) => add(e.matter, false));
    added.forEach((a) => add(a, false));
    entries.forEach((e) => {
      const i = days.indexOf(e.workedOn);
      if (i >= 0) byMatter.get(e.matter.id)!.cells[i]!.push(e);
    });
    return [...byMatter.values()];
  }, [favorites, entries, added, days]);

  // The Activity Type a new entry starts with: the last one used here, else the latest day's on that Matter, else the latest day's.
  const defaultType = (matterId: string) => {
    if (lastType) return lastType;
    const newest = [...entries].sort((a, b) => b.workedOn.localeCompare(a.workedOn));
    return (newest.find((e) => e.matter.id === matterId) ?? newest[0])?.activityType.id ?? "";
  };

  const dayTotals = days.map((_, i) =>
    rows.reduce((sum, r) => sum + r.cells[i]!.reduce((s, e) => s + e.minutes, 0), 0),
  );
  const key = (r: number, c: number) => `${r}:${c}`;
  const describe = (problems: Problem[], message: string) =>
    problems.length ? problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ") : message;

  /** Why a cell can't be typed into, or null (time-entry-form.tsx's rules, for the cell's Matter and day). */
  function reason(row: Row, c: number): string | null {
    const day = days[c]!;
    if (!ready) return status === "loading" ? m.loading : truncated ? m.truncated : m.loadFailed;
    if (day > today) return m.future;
    if (isClosed(day)) return m.closed;
    if (row.matter.timeEntriesBlocked) return m.blocked;
    if (row.matter.closed && row.matter.closedOn && day > row.matter.closedOn && !can("time-entries.closed-matter"))
      return format(m.matterClosed, { date: date(row.matter.closedOn) });
    const cell = row.cells[c]!;
    if (cell.length > 1) return m.several;
    if (cell.length === 1 && cell[0]!.locked) return m.locked;
    return null;
  }

  async function commit(row: Row, c: number) {
    const k = `${row.matter.id}:${c}`;
    const typed = drafts[k];
    if (typed === undefined || busy) return;
    const cell = row.cells[c]!;
    const stored = cell.length === 1 ? cell[0]!.minutes : null;
    if (!typed.trim()) return setDrafts((all) => without(all, k));
    const minutes = minutesToSave(typed, stored, incrementMinutes);
    if (minutes === null) return setBanner({ kind: "error", text: m.timeInvalid });
    if (cell.length === 1) {
      setDrafts((all) => without(all, k));
      if (minutes === stored) return;
      const e = cell[0]!;
      setBusy(true);
      const r = await api.put<TimeEntry>(`/api/time-entries/${e.id}`, {
        version: e.version,
        professionalId,
        matterId: e.matter.id,
        activityTypeId: e.activityType.id,
        workedOn: e.workedOn,
        minutes,
        narrative: e.narrative,
        note: e.note,
        ebilling: e.ebilling
          ? { phase: e.ebilling.phase, task: e.ebilling.task, activity: e.ebilling.activity }
          : undefined,
      });
      setBusy(false);
      if (!r.ok) {
        // A changed entry (409) or a refusal: the week is read again, so the cell never keeps a stale version.
        setBanner({ kind: "error", text: r.status === 409 ? m.changedReloaded : describe(r.problems, r.message) });
        return onChanged();
      }
      setBanner({ kind: "ok", text: format(m.updated, { time: formatDuration(r.data.minutes) }) });
      return onChanged();
    }
    // An empty cell: one new entry at a time; another cell's pending entry is never replaced silently.
    if (pending && pending.key !== k) return setBanner({ kind: "error", text: m.finishPending });
    setPending({ key: k, matter: row.matter, day: days[c]!, minutes });
    if (!pending) {
      setActivityTypeId(defaultType(row.matter.id));
      setNarrative("");
      setCodes(NO_CODES);
    }
  }

  async function saveNew() {
    if (!pending || busy) return;
    if (!activityTypeId || !narrative.trim()) return setBanner({ kind: "error", text: m.needTypeAndNarrative });
    setBusy(true);
    const r = await api.post<TimeEntry>("/api/time-entries", {
      professionalId,
      matterId: pending.matter.id,
      activityTypeId,
      workedOn: pending.day,
      minutes: pending.minutes,
      narrative: narrative.trim(),
      ebilling: codes,
    });
    setBusy(false);
    if (!r.ok) return setBanner({ kind: "error", text: describe(r.problems, r.message) });
    setDrafts((all) => without(all, pending.key));
    setLastType(activityTypeId);
    setPending(null);
    setNarrative("");
    setCodes(NO_CODES);
    setBanner({
      kind: "ok",
      text: format(m.created, { time: formatDuration(r.data.minutes), matter: matterCode(pending.matter) }),
    });
    onChanged();
  }

  async function copyRight(row: Row, c: number) {
    if (c >= 6 || busy || row.cells[c]!.length === 0) return;
    const why = reason({ ...row, cells: row.cells.map((cell, i) => (i === c + 1 ? [] : cell)) }, c + 1);
    if (why) return setBanner({ kind: "error", text: format(m.cantCopy, { date: date(days[c + 1]!), reason: why }) });
    setBusy(true);
    let failed: string | null = null;
    for (const e of row.cells[c]!) {
      const r = await api.post<TimeEntry>(`/api/time-entries/${e.id}/duplicate`, { workedOn: days[c + 1] });
      if (!r.ok) {
        failed = describe(r.problems, r.message);
        break;
      }
    }
    setBusy(false);
    setBanner(
      failed
        ? { kind: "error", text: failed }
        : { kind: "ok", text: format(m.copiedRight, { date: date(days[c + 1]!) }) },
    );
    onChanged(); // also after a partial failure, so what was copied shows before any retry
  }

  function onKey(e: KeyboardEvent<HTMLInputElement>, r: number, c: number, row: Row) {
    const move = (dr: number, dc: number) => {
      e.preventDefault();
      e.currentTarget
        .closest("table")
        ?.querySelector<HTMLInputElement>(`[data-cell="${key(r + dr, c + dc)}"]`)
        ?.focus();
    };
    if (e.key === "ArrowRight" && e.currentTarget.selectionStart === e.currentTarget.value.length) move(0, 1);
    else if (e.key === "ArrowLeft" && e.currentTarget.selectionStart === 0) move(0, -1);
    else if (e.key === "ArrowDown") move(1, 0);
    else if (e.key === "ArrowUp") move(-1, 0);
    else if (e.key === "Enter") {
      e.preventDefault();
      if (row.cells[c]!.length > 1) setListing({ day: days[c]!, matter: row.matter, entries: row.cells[c]! });
      else if (!reason(row, c)) void commit(row, c);
    } else if (e.key.toLowerCase() === "d" && (e.ctrlKey || e.metaKey)) {
      e.preventDefault();
      if (!e.repeat && ready) void copyRight(row, c);
    } else if (e.key === "Escape") {
      setDrafts((all) => without(all, `${row.matter.id}:${c}`));
    }
  }

  const focusedWhy = (() => {
    if (!focused) return null;
    const [r, c] = focused.split(":").map(Number);
    return rows[r!] ? reason(rows[r!]!, c!) : null;
  })();

  return (
    <section className="flex flex-col gap-3" aria-label={m.title} data-tour="week-grid">
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {status === "error" && (
        <p role="alert" className="text-destructive">
          {m.loadFailed}
        </p>
      )}
      {truncated && (
        <p role="note" className="rounded-md border bg-muted p-2 text-sm">
          {m.truncated}
        </p>
      )}
      <div className="overflow-x-auto rounded-lg border" aria-busy={status === "loading"}>
        <table className="w-full text-sm">
          <caption className="sr-only">{m.caption}</caption>
          <thead>
            <tr className="bg-muted">
              <th scope="col" className="px-2 py-1 text-left">
                {m.matter}
              </th>
              {days.map((d, i) => (
                <th key={d} scope="col" className="px-2 py-1 text-right tabular-nums">
                  {date(d)}
                  <span className="block text-xs font-normal text-muted-foreground">
                    {status === "ok" ? formatDuration(dayTotals[i]!) : "…"}
                    {expected.has(d) && (
                      <>
                        <span aria-hidden="true">{` / ${formatDuration(expected.get(d)!)}`}</span>
                        <span className="sr-only">{` ${format(m.ofTarget, { target: formatDuration(expected.get(d)!) })}`}</span>
                      </>
                    )}
                  </span>
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {status === "ok" && rows.length === 0 && (
              <tr>
                <td colSpan={8} className="p-3 text-muted-foreground">
                  {m.empty}
                </td>
              </tr>
            )}
            {status === "loading" &&
              [0, 1, 2].map((i) => (
                <tr key={`skeleton-${i}`} className="border-t">
                  <td colSpan={8} className="p-2">
                    <span className="block h-6 animate-pulse rounded bg-muted" />
                  </td>
                </tr>
              ))}
            {status !== "loading" &&
              rows.map((row, r) => (
                <tr key={row.matter.id} className="border-t">
                  <th scope="row" className="max-w-56 px-2 py-1 text-left font-normal">
                    {row.favorite && (
                      <span role="img" aria-label={m.favorite} title={m.favorite}>
                        <Icon name="star" size="sm" className="mr-1 align-[-3px] text-[var(--ds-foreground-brand)]" />
                      </span>
                    )}
                    <span className="font-semibold tabular-nums">{matterCode(row.matter)}</span>
                    <span className="block truncate text-xs text-muted-foreground" title={row.matter.title}>
                      {row.matter.title}
                    </span>
                  </th>
                  {days.map((d, c) => {
                    const cell = row.cells[c]!;
                    const why = reason(row, c);
                    const k = `${row.matter.id}:${c}`;
                    const total = cell.reduce((s, e) => s + e.minutes, 0);
                    const label = format(m.cellLabel, { matter: matterCode(row.matter), date: date(d) });
                    return (
                      <td key={d} className="px-1 py-1">
                        <Input
                          data-cell={key(r, c)}
                          aria-label={label}
                          aria-describedby={why ? "week-grid-why" : undefined}
                          readOnly={!!why}
                          inputMode="decimal"
                          className="h-8 text-right tabular-nums read-only:text-muted-foreground"
                          value={drafts[k] ?? (total ? formatDuration(total) : "")}
                          onFocus={() => setFocused(key(r, c))}
                          onChange={(e) => setDrafts((all) => ({ ...all, [k]: e.target.value }))}
                          onBlur={() => {
                            if (!why && drafts[k] !== undefined && parseDuration(drafts[k]!) !== null)
                              void commit(row, c);
                          }}
                          onKeyDown={(e) => onKey(e, r, c, row)}
                        />
                      </td>
                    );
                  })}
                </tr>
              ))}
          </tbody>
        </table>
      </div>
      <p id="week-grid-why" aria-live="polite" className="min-h-5 text-sm text-muted-foreground">
        {focusedWhy ?? ""}
      </p>
      {listing && (
        <section className="flex flex-col gap-2 rounded-lg border p-3 text-sm" aria-labelledby="week-grid-listing">
          <h3 id="week-grid-listing" className="font-semibold">
            {format(m.listingTitle, { matter: matterCode(listing.matter), date: date(listing.day) })}
          </h3>
          <ul className="flex flex-col gap-1">
            {listing.entries.map((e) => (
              <li key={e.id} className="flex gap-2">
                <span className="tabular-nums">{formatDuration(e.minutes)}</span>
                <span className="text-muted-foreground">{e.activityType.name}</span>
                <span className="truncate">{e.narrative ?? ""}</span>
              </li>
            ))}
          </ul>
          <div className="flex gap-2">
            <Button size="sm" variant="outline" onClick={() => onOpenDay(listing.day, listing.matter.id)}>
              <Icon name="list" size="sm" /> {m.openInList}
            </Button>
            <Button size="sm" variant="ghost" onClick={() => setListing(null)}>
              {m.close}
            </Button>
          </div>
        </section>
      )}
      {adding ? (
        <div className="max-w-md">
          <Field id="week-grid-add" label={m.addMatter}>
            <MatterPicker
              value={null}
              forTime={{ professionalId, workedOn: from }}
              onChange={(matter) => {
                if (matter) setAdded((all) => [...all, matter]);
                setAdding(false);
              }}
            />
          </Field>
        </div>
      ) : (
        <div>
          <Button variant="outline" size="sm" disabled={!ready} onClick={() => setAdding(true)}>
            <Icon name="add" size="sm" /> {m.addMatter}
          </Button>
        </div>
      )}
      {pending && (
        <form
          className="grid gap-3 rounded-lg border p-3 sm:grid-cols-6"
          data-tour="week-grid-new"
          aria-label={format(m.newEntry, {
            time: formatDuration(pending.minutes),
            matter: matterCode(pending.matter),
            date: date(pending.day),
          })}
          onSubmit={(e) => {
            e.preventDefault();
            void saveNew();
          }}
        >
          <p className="text-sm sm:col-span-6">
            {format(m.newEntry, {
              time: formatDuration(pending.minutes),
              matter: matterCode(pending.matter),
              date: date(pending.day),
            })}
          </p>
          <Field id="week-grid-type" label={m.activityType} className="sm:col-span-2">
            <Select autoFocus value={activityTypeId} onChange={(e) => setActivityTypeId(e.target.value)}>
              <option value="">{m.chooseType}</option>
              {(types.status === "ok" ? types.data : []).map((t) => (
                <option key={t.id} value={t.id}>
                  {t.name}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="week-grid-narrative" label={m.narrative} className="sm:col-span-4">
            <Input value={narrative} maxLength={4000} onChange={(e) => setNarrative(e.target.value)} />
          </Field>
          <EbillingFields matterId={pending.matter.id} value={codes} onChange={setCodes} errors={{}} />
          <div className="flex gap-2 sm:col-span-6">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button
              type="button"
              variant="ghost"
              onClick={() => {
                setDrafts((all) => without(all, pending.key));
                setPending(null);
              }}
            >
              {m.cancel}
            </Button>
          </div>
        </form>
      )}
      <p className="text-xs text-muted-foreground">{m.keys}</p>
    </section>
  );
}
