import { useState } from "react";
import { useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { DateInput } from "@/components/ui/date-input";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useAccess } from "@/auth/access";
import { PageUnavailable } from "@/components/page-unavailable";
import { useCurrentUser } from "@/auth/current-user";
import { useI18n } from "@/i18n/i18n";
import { useMyProfessional } from "@/shell/use-my-professional";
import { useApi } from "@/useApi";

import { TEAM_RECORD_SEARCH, type ProfessionalOption } from "./api";
import type { CopyItem } from "./copy-dialog";
import { formatDuration, parseDuration } from "./duration";
import { ProfessionalPicker } from "./professional-picker";
import { vacationMessages } from "./vacation-messages";

type Vacation = {
  id: string;
  version: number;
  from: string;
  to: string;
  professionalId: string;
  dailyMinutes: number | null;
  matterId: string;
  activityTypeId: string;
  narrative: string;
  note: string | null;
  canceled: boolean;
};
type Result = { vacation: Vacation; days: CopyItem[] };
type Editing = {
  id?: string;
  version?: number;
  /** Kept on a change: a migrated vacation may be on another Matter or Activity Type than today's settings. */
  matterId?: string;
  activityTypeId?: string;
  from: string;
  to: string;
  time: string;
  narrative: string;
  note: string;
};

/** Leaders of a Work Group with the vacation purpose (with time-entries.edit-team) schedule their Members' vacations. */
const VACATION_TEAM_SEARCH = "/api/professionals/managed?purpose=Vacation&right=Record&pageSize=8";
const VACATION_TEAM_COUNT = "/api/professionals/managed?purpose=Vacation&right=Record&pageSize=1";

/**
 * Tempo › Férias (docs/specs/timesheet-productivity.md §3.9): the User's Scheduled Vacations; scheduling one fills its business
 * days with entries on the Vacation Matter, changing the dates adds or removes them, canceling removes them. `?professionalId=`
 * shows and books another Professional's: whoever records for others picks anyone, a Leader (vacation or time-entries Work
 * Group, with time-entries.edit-team) a Member; the server checks the right either way.
 */
export function VacationsPage() {
  const api = useApiClient();
  const { today } = useCurrentUser();
  const { m, format, date } = useI18n(vacationMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const { confirm, dialog } = useConfirm();
  const { can, status: accessStatus } = useAccess();
  const [params, setParams] = useSearchParams();
  const professionalId = params.get("professionalId") ?? "";
  const [picked, setPicked] = useState<ProfessionalOption | null>(null);
  // A link with ?professionalId= (no pick yet): the Professional's name for the picker.
  const linked = useApi<ProfessionalOption>(professionalId && !picked ? `/api/professionals/${professionalId}` : null);
  const shown = picked ?? (linked.status === "ok" ? linked.data : null);
  const recordsForOthers = can("time-entries.record-for-others");
  const editsTeam = can("time-entries.record") && can("time-entries.edit-team");
  const vacationTeam = useApi<{ total: number }>(editsTeam && !recordsForOthers ? VACATION_TEAM_COUNT : null);
  const leadsVacations = vacationTeam.status === "ok" && vacationTeam.data.total > 0;
  const choosesProfessional = recordsForOthers || editsTeam;
  const [refresh, setRefresh] = useState(0);
  // A User with no Professional has no vacations of their own: they pick someone (if they may) or are told why.
  const me = useMyProfessional();
  // A failed question (network, 5xx) is no Professional of one's own either, but the page says it failed, not "not a Professional".
  const noneOfMine = (me === null || me === "failed") && !professionalId;
  const list = useApi<Vacation[]>(
    // Without ?professionalId=, wait for the answer (the menu asked it already; it is shared).
    noneOfMine || (me === undefined && !professionalId)
      ? null
      : `/api/scheduled-vacations?r=${refresh}${professionalId ? `&professionalId=${encodeURIComponent(professionalId)}` : ""}`,
  );
  const [editing, setEditing] = useState<Editing | null>(null);
  const [busy, setBusy] = useState(false);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [refused, setRefused] = useState<CopyItem[]>([]);
  const describe = (
    problems: { code: string; message: string; params?: Record<string, string> | null }[],
    message: string,
  ) => (problems.length ? problems.map((p) => problemText(p, pm, date, pm.endOfDay)).join(" ") : message);

  function answered(r: Result, text: string) {
    setRefused(r.days.filter((d) => !d.ok));
    setBanner({ kind: "ok", text });
    setEditing(null);
    setRefresh((x) => x + 1);
  }

  async function save(e: Editing) {
    if (busy) return;
    setBusy(true);
    setBanner(null);
    const body = {
      version: e.version,
      professionalId: professionalId || undefined,
      matterId: e.matterId,
      activityTypeId: e.activityTypeId,
      from: e.from,
      to: e.to,
      dailyMinutes: e.time.trim() ? parseDuration(e.time) : null,
      narrative: e.narrative.trim() || null,
      note: e.note.trim() || null,
    };
    const r = e.id
      ? await api.put<Result>(`/api/scheduled-vacations/${e.id}`, body)
      : await api.post<Result>("/api/scheduled-vacations", body);
    setBusy(false);
    if (!r.ok) {
      const missing = r.problems.some(
        (p) => p.code === "vacation-matter-not-set" || p.code === "vacation-activity-type-not-set",
      );
      return setBanner({
        kind: "error",
        text: r.status === 409 ? pm.conflict : missing ? m.notSet : describe(r.problems, r.message),
      });
    }
    answered(r.data, e.id ? m.changed : format(m.saved, { created: String(r.data.days.filter((d) => d.ok).length) }));
  }

  async function cancelVacation(v: Vacation) {
    const ok = await confirm({
      title: format(m.confirmCancel, { from: date(v.from), to: date(v.to) }),
      description: m.confirmCancelBody,
      confirmLabel: m.cancelVacation,
      destructive: true,
    });
    if (!ok) return;
    const r = await api.post<Result>(`/api/scheduled-vacations/${v.id}/cancel`, { version: v.version });
    if (!r.ok)
      return setBanner({ kind: "error", text: r.status === 409 ? pm.conflict : describe(r.problems, r.message) });
    answered(r.data, m.canceledDone);
  }

  const form = editing && (
    <form
      className="grid gap-3 rounded-lg border p-4 sm:grid-cols-4"
      data-tour="vacation-form"
      aria-label={editing.id ? m.change : m.schedule}
      onSubmit={(e) => {
        e.preventDefault();
        void save(editing);
      }}
    >
      <Field id="vacation-from" label={m.from} required>
        <DateInput value={editing.from} onChange={(e) => setEditing({ ...editing, from: e.target.value })} />
      </Field>
      <Field id="vacation-to" label={m.to} required>
        <DateInput
          value={editing.to}
          min={editing.from}
          onChange={(e) => setEditing({ ...editing, to: e.target.value })}
        />
      </Field>
      <Field id="vacation-time" label={m.dailyTime} help={m.dailyTimeHelp} className="sm:col-span-2">
        <Input value={editing.time} onChange={(e) => setEditing({ ...editing, time: e.target.value })} />
      </Field>
      <Field id="vacation-narrative" label={m.narrative} className="sm:col-span-2">
        <Input
          value={editing.narrative}
          maxLength={4000}
          onChange={(e) => setEditing({ ...editing, narrative: e.target.value })}
        />
      </Field>
      <Field id="vacation-note" label={m.note} className="sm:col-span-2">
        <Input
          value={editing.note}
          maxLength={2000}
          onChange={(e) => setEditing({ ...editing, note: e.target.value })}
        />
      </Field>
      <div className="flex gap-2 sm:col-span-4">
        <Button type="submit" disabled={busy}>
          <Icon name="save" /> {m.save}
        </Button>
        <Button type="button" variant="ghost" onClick={() => setEditing(null)}>
          {m.cancel}
        </Button>
      </div>
    </form>
  );

  // Decided only once the Active Profile is known: until then `can` says no to everything, and a vacation Leader who is no
  // Professional would see "not a Professional" flash before the Professional picker.
  if (noneOfMine && !choosesProfessional) {
    if (accessStatus === "loading")
      return (
        <p role="status" className="text-sm text-muted-foreground">
          {lm.loading}
        </p>
      );
    return <PageUnavailable reason={me === "failed" ? "failed" : "no-professional"} />;
  }

  return (
    <section className="flex flex-col gap-4" aria-labelledby="vacations-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="vacations-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
        <Button
          data-tour="schedule-vacation"
          disabled={noneOfMine}
          title={noneOfMine ? m.pickProfessional : undefined}
          onClick={() => setEditing({ from: today, to: today, time: "", narrative: "Férias", note: "" })}
        >
          <Icon name="beach_access" /> {m.schedule}
        </Button>
      </div>
      <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
      {choosesProfessional && (
        <div className="w-full max-w-sm" data-tour="vacation-professional">
          <Field
            id="vacation-professional"
            label={m.professional}
            help={professionalId ? undefined : m.professionalHelp}
          >
            <ProfessionalPicker
              value={professionalId ? shown : null}
              placeholder={m.professionalHelp}
              searchPath={recordsForOthers ? undefined : leadsVacations ? VACATION_TEAM_SEARCH : TEAM_RECORD_SEARCH}
              onChange={(p) => {
                setPicked(p);
                setEditing(null);
                setRefused([]);
                setParams(p ? { professionalId: p.id } : {});
              }}
            />
          </Field>
        </div>
      )}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {refused.length > 0 && (
        <section className="rounded-lg border bg-muted p-3 text-sm" aria-label={m.refusedIntro}>
          <p>{m.refusedIntro}</p>
          <ul className="mt-1 flex flex-col gap-1">
            {refused.map((d) => (
              <li key={d.workedOn}>
                <span className="font-semibold tabular-nums">{date(d.workedOn)}</span>: {describe(d.problems, "")}
              </li>
            ))}
          </ul>
        </section>
      )}
      {form}
      {list.status === "error" && !noneOfMine && (
        <ListError message={list.message} problems={list.problems} onClear={() => setRefresh((x) => x + 1)} />
      )}
      {noneOfMine ? (
        <EmptyState icon="badge" title={m.pickProfessional} />
      ) : list.status === "ok" && list.data.length === 0 && !editing ? (
        <EmptyState icon="beach_access" title={m.empty} body={m.intro} />
      ) : (
        <div data-tour="vacations-list">
          <Table>
            <thead>
              <tr>
                <Th>{m.period}</Th>
                <Th>{m.narrative}</Th>
                <Th>{m.status}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {list.status === "error" ? null : list.status !== "ok" ? (
                <SkeletonRows columns={4} />
              ) : (
                list.data.map((v) => (
                  <tr key={v.id} className={v.canceled ? "text-muted-foreground" : "hover:bg-muted"}>
                    <Td className="tabular-nums">
                      {date(v.from)} – {date(v.to)}
                    </Td>
                    <Td>{v.narrative}</Td>
                    <Td>
                      <Badge tone={v.canceled ? "neutral" : "success"}>{v.canceled ? m.canceled : m.scheduled}</Badge>
                    </Td>
                    <Td className="text-right">
                      {!v.canceled && (
                        <DropdownMenu>
                          <RowActionsTrigger />
                          <DropdownMenuContent>
                            <DropdownMenuItem
                              onSelect={() =>
                                setEditing({
                                  id: v.id,
                                  version: v.version,
                                  matterId: v.matterId,
                                  activityTypeId: v.activityTypeId,
                                  from: v.from,
                                  to: v.to,
                                  time: v.dailyMinutes ? formatDuration(v.dailyMinutes) : "",
                                  narrative: v.narrative,
                                  note: v.note ?? "",
                                })
                              }
                            >
                              <Icon name="edit_calendar" size="sm" /> {m.change}
                            </DropdownMenuItem>
                            <DropdownMenuItem onSelect={() => void cancelVacation(v)}>
                              <Icon name="event_busy" size="sm" /> {m.cancelVacation}
                            </DropdownMenuItem>
                          </DropdownMenuContent>
                        </DropdownMenu>
                      )}
                    </Td>
                  </tr>
                ))
              )}
            </tbody>
          </Table>
        </div>
      )}
      {dialog}
    </section>
  );
}
