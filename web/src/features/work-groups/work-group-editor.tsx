import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { useCurrentUser } from "@/auth/current-user";
import { DateInput } from "@/components/ui/date-input";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { ProfessionalPicker } from "@/features/professionals/professional-picker";

import {
  ordered,
  PURPOSES,
  RIGHTS,
  type Purpose,
  type Right,
  type Role,
  type WorkGroup,
  type WorkGroupChange,
  type WorkGroupHistoryPage,
  type WorkGroupProfessional,
} from "./api";
import { workGroupHistoryLines, type WorkGroupHistoryWords } from "./history";
import { workGroupMessages } from "./messages";

type Member = { professional: WorkGroupProfessional; role: Role; joinedOn?: string; leftOn?: string | null };
type Draft = {
  name: string;
  active: boolean;
  purposes: Purpose[];
  leadersOverMembers: Right[];
  leadersSeeLeaders: boolean;
  leadersOverLeaders: Right[];
  members: Member[];
};

/**
 * Creates or edits a Work Group (ADR-0043): name, active flag, purposes, leaders' rights and the members, each a Leader or
 * a Member, from a first day (today by default, or in the past) until the day they leave (ADR-0043 amendments). One Save sends
 * the settings and the members together; removing members or deactivating the group asks first. Ended memberships are listed
 * read-only. Users without `work-groups.manage` see it read-only. The group's history is listed below.
 */
export function WorkGroupEditor() {
  const { id } = useParams();
  const group = useApi<WorkGroup>(id ? `/api/work-groups/${id}` : null);
  const { m } = useI18n(workGroupMessages);
  if (id && group.status !== "ok") {
    return (
      <p role={group.status === "error" ? "alert" : "status"}>{group.status === "error" ? group.message : m.loading}</p>
    );
  }
  const loaded = group.status === "ok" ? group.data : null;
  return <Editor key={loaded ? `${loaded.id}-${loaded.version}` : "new"} existing={loaded} />;
}

function Editor({ existing }: { existing: WorkGroup | null }) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { confirm, dialog } = useConfirm();
  const canManage = useAccess().can("work-groups.manage");
  const { m, format, date } = useI18n(workGroupMessages);
  const { m: pm } = useI18n(problemMessages);
  const { today } = useCurrentUser();
  // A Professional may be a Leader and a Member of the same group: two rows, one per role (ADR-0043 amendment).
  const keyOf = (x: { professional: { id: string }; role: Role }) => `${x.professional.id}:${x.role}`;
  const original = new Map((existing?.members ?? []).map((x) => [keyOf(x), x]));
  const labels = m as unknown as Record<string, string>;
  const [draft, setDraft] = useState<Draft>({
    name: existing?.name ?? "",
    active: existing?.active ?? true,
    purposes: existing?.purposes ?? ["TimeEntries"],
    leadersOverMembers: existing?.leadersOverMembers ?? ["Record", "Change"],
    leadersSeeLeaders: existing?.leadersSeeLeaders ?? false,
    leadersOverLeaders: existing?.leadersOverLeaders ?? [],
    members: existing?.members ?? [],
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const readOnly = !canManage;

  const problemText = (p: ApiProblem) =>
    p.code === "duplicate-name"
      ? m.duplicateName
      : p.code === "duplicate-member"
        ? m.alreadyMember
        : p.code === "leaders-rights-need-see"
          ? m.needSee
          : p.code === "inactive-member"
            ? m.inactiveMember
            : (dateProblems[p.code] ?? (p.code in pm ? pm[p.code as keyof typeof pm] : p.message));
  const dateProblems: Record<string, string> = {
    "joined-in-future": m.joinedInFuture,
    "left-in-future": m.leftInFuture,
    "left-before-joined": m.leftBeforeJoined,
    "role-change-before-start": m.roleChangeBeforeStart,
    "overlapping-membership": m.overlappingMembership,
    "legal-team-duplicate": m.legalTeamDuplicate,
  };
  const setMember = (index: number, change: (x: Member) => Member) =>
    setDraft({ ...draft, members: draft.members.map((y, j) => (j === index ? change(y) : y)) });
  // Two people who approve each other's time through this group (LegalDesk 12 allowed it; ADR-0043 amendment): kept, but said.
  const current = draft.members.filter((x) => !x.leftOn);
  const leaders = new Set(current.filter((x) => x.role === "Leader").map((x) => x.professional.id));
  const bothRoles = current.filter((x) => x.role === "Member" && leaders.has(x.professional.id));
  const mutual =
    draft.purposes.includes("TimeEntries") &&
    (bothRoles.length >= 2 ||
      (draft.leadersSeeLeaders && draft.leadersOverLeaders.includes("Change") && leaders.size >= 2));
  const toggle = <T extends string>(list: T[], value: T, on: boolean) =>
    on ? [...list.filter((v) => v !== value), value] : list.filter((v) => v !== value);
  const who = (p: WorkGroupProfessional) => `${p.initials} · ${p.displayName || p.name}`;
  // Leading says whose time, the Profile what may be done with it (ADR-0043 amendment): the saved group names its Leaders
  // who can't approve, so the Tenant Admin gives them a Profile that can (or knows they only see the team's time).
  const cannotApprove = (existing?.leadersWhoCannotApprove ?? [])
    .map((id) => existing?.members.find((x) => x.professional.id === id)?.professional)
    .filter((p): p is WorkGroupProfessional => !!p);

  async function save() {
    setBanner(null);
    setNotice(null);
    const found: Record<string, string> = {};
    if (!draft.name.trim()) found.name = pm.required;
    if (draft.purposes.length === 0) found.purposes = m.needPurpose;
    if (Object.keys(found).length) {
      setErrors(found);
      setBanner(pm.attention);
      return;
    }
    const removed = (existing?.members ?? []).filter((was) => !draft.members.some((now) => keyOf(now) === keyOf(was)));
    if (
      removed.length > 0 &&
      !(await confirm({
        title: format(m.removeTitle, { count: removed.length }),
        description: format(m.removeBody, { names: removed.map((r) => r.professional.initials).join(", ") }),
        confirmLabel: m.removeConfirm,
        destructive: true,
      }))
    )
      return;
    // A first day set or moved far back gives Leaders those days (ADR-0043 amendment): ask before saving it.
    const limit = threeMonthsBefore(today);
    const backdated = draft.members.filter(
      (x) => x.joinedOn && x.joinedOn < limit && original.get(keyOf(x))?.joinedOn !== x.joinedOn,
    );
    if (
      backdated.length > 0 &&
      !(await confirm({
        title: m.backdateTitle,
        description: format(m.backdateBody, { names: backdated.map((b) => b.professional.initials).join(", ") }),
        confirmLabel: m.backdateConfirm,
      }))
    )
      return;
    if (
      existing?.active &&
      !draft.active &&
      !(await confirm({
        title: format(m.deactivateTitle, { name: existing.name }),
        description: m.deactivateBody,
        confirmLabel: m.deactivateConfirm,
        destructive: true,
      }))
    )
      return;

    setBusy(true);
    const settings = {
      name: draft.name.trim(),
      active: draft.active,
      purposes: draft.purposes,
      leadersOverMembers: draft.leadersOverMembers,
      leadersSeeLeaders: draft.leadersSeeLeaders,
      leadersOverLeaders: draft.leadersSeeLeaders ? draft.leadersOverLeaders : [],
    };
    const members = draft.members.map((x) => ({
      professionalId: x.professional.id,
      role: x.role,
      joinedOn: x.joinedOn || undefined,
      leftOn: x.leftOn || undefined,
    }));
    // One save for the settings and the members: both are kept, or neither.
    const result = existing
      ? await api.put<WorkGroup>(`/api/work-groups/${existing.id}`, { version: existing.version, ...settings, members })
      : await api.post<WorkGroup>("/api/work-groups", { ...settings, members });
    setBusy(false);
    if (!result.ok) {
      setErrors(
        Object.fromEntries(
          result.problems.map((p) => {
            // members[2].joinedOn → the row's field; other member problems above the list.
            const row = /^members\[(\d+)\]\.(joinedOn|leftOn)$/.exec(p.path);
            return [
              row ? `members.${row[1]}.${row[2]}` : p.path.startsWith("members[") ? "members" : p.path,
              problemText(p),
            ];
          }),
        ),
      );
      setBanner(
        failureText(
          result,
          problemText,
          pm,
          onFields("name", "purposes", "leadersOverMembers", "leadersOverLeaders", "members["),
        ),
      );
      return;
    }
    navigate(`/work-groups?saved=${encodeURIComponent(result.data.name)}`);
  }

  return (
    <section className="flex max-w-4xl flex-col gap-4" aria-labelledby="work-group-heading">
      {dialog}
      <p>
        <Link to="/work-groups" className="text-sm text-muted-foreground hover:underline">
          <Icon name="arrow_back" size="sm" className="mr-1 align-[-3px]" />
          {m.back}
        </Link>
      </p>
      <h1 id="work-group-heading" className="text-xl font-semibold">
        {existing ? existing.name : m.newWorkGroup}
      </h1>
      {readOnly && (
        <p className="rounded-lg border bg-muted p-3 text-sm" role="note">
          <Icon name="lock" size="sm" className="mr-1 align-[-3px]" />
          {m.adminOnly}
        </p>
      )}
      {banner && (
        <p role="alert" className="text-destructive">
          {banner}
        </p>
      )}
      {notice && (
        <p role="status" className="text-success">
          {notice}
        </p>
      )}
      <form
        noValidate
        className="flex flex-col gap-4"
        data-tour="work-group-form"
        onSubmit={(e) => {
          e.preventDefault();
          void save();
        }}
      >
        <Field id="work-group-name" label={m.name} required help={m.nameHelp} error={errors.name}>
          <Input
            value={draft.name}
            maxLength={100}
            readOnly={readOnly}
            autoFocus={!existing && !readOnly}
            onChange={(e) => setDraft({ ...draft, name: e.target.value })}
          />
        </Field>
        <div className="flex flex-col gap-1">
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              checked={draft.active}
              disabled={readOnly}
              aria-describedby="work-group-active-help"
              onChange={(e) => setDraft({ ...draft, active: e.target.checked })}
            />
            {m.active}
          </label>
          <p id="work-group-active-help" className="text-xs text-muted-foreground">
            {m.activeHelp}
          </p>
        </div>

        <fieldset
          className="flex flex-col gap-2 rounded-lg border p-4"
          data-tour="work-group-purposes"
          aria-describedby="work-group-purposes-help"
        >
          <legend className="px-1 text-sm font-semibold">{m.purposes}</legend>
          <p id="work-group-purposes-help" className="text-xs text-muted-foreground">
            {m.purposesHelp}
          </p>
          {errors.purposes && (
            <p role="alert" className="text-sm text-destructive">
              {errors.purposes}
            </p>
          )}
          <div className="grid gap-2 sm:grid-cols-2">
            {PURPOSES.map((p) => (
              <label key={p} className="flex items-center gap-2 text-sm">
                <Checkbox
                  name={`purpose-${p}`}
                  checked={draft.purposes.includes(p)}
                  disabled={readOnly}
                  onChange={(e) => setDraft({ ...draft, purposes: toggle(draft.purposes, p, e.target.checked) })}
                />
                {labels[`purpose.${p}`]}
              </label>
            ))}
          </div>
        </fieldset>

        <div className="grid gap-4 md:grid-cols-2" data-tour="work-group-rights">
          <RightsFieldset
            legend={m.leadersOverMembers}
            help={m.leadersOverMembersHelp}
            name="members"
            value={draft.leadersOverMembers}
            disabled={readOnly}
            labels={labels}
            error={errors.leadersOverMembers}
            onChange={(rights) => setDraft({ ...draft, leadersOverMembers: rights })}
          />
          <fieldset className="flex flex-col gap-2 rounded-lg border p-4">
            <legend className="px-1 text-sm font-semibold">{m.leadersOverLeaders}</legend>
            <label className="flex items-center gap-2 text-sm">
              <Checkbox
                checked={draft.leadersSeeLeaders}
                disabled={readOnly}
                aria-describedby="work-group-see-help"
                onChange={(e) =>
                  setDraft({
                    ...draft,
                    leadersSeeLeaders: e.target.checked,
                    leadersOverLeaders: e.target.checked ? draft.leadersOverLeaders : [],
                  })
                }
              />
              {m.leadersSeeLeaders}
            </label>
            <p id="work-group-see-help" className="text-xs text-muted-foreground">
              {m.leadersSeeLeadersHelp} {m.leadersOverLeadersHelp}
            </p>
            {errors.leadersOverLeaders && (
              <p role="alert" className="text-sm text-destructive">
                {errors.leadersOverLeaders}
              </p>
            )}
            <div className="flex flex-wrap gap-4">
              {RIGHTS.map((r) => (
                <label key={r} className="flex items-center gap-2 text-sm">
                  <Checkbox
                    name={`leaders-${r}`}
                    checked={draft.leadersOverLeaders.includes(r)}
                    disabled={readOnly || !draft.leadersSeeLeaders}
                    title={!draft.leadersSeeLeaders ? m.needSee : undefined}
                    onChange={(e) =>
                      setDraft({ ...draft, leadersOverLeaders: toggle(draft.leadersOverLeaders, r, e.target.checked) })
                    }
                  />
                  {labels[`right.${r}`]}
                </label>
              ))}
            </div>
          </fieldset>
        </div>

        <fieldset className="flex flex-col gap-3 rounded-lg border p-4" data-tour="work-group-members">
          <legend className="px-1 text-sm font-semibold">{m.members}</legend>
          <p className="text-xs text-muted-foreground">{m.membersHelp}</p>
          {errors.members && (
            <p role="alert" className="text-sm text-destructive">
              {errors.members}
            </p>
          )}
          {!readOnly && (
            <div className="w-full max-w-sm">
              <Field id="work-group-add-member" label={m.addMember} help={m.addMemberHint}>
                <ProfessionalPicker
                  key={draft.members.length}
                  value={null}
                  onPick={(picked) => {
                    if (!picked) return;
                    // Already there in one role: the new row takes the other (Leader and Member at once).
                    const roles = draft.members.filter((x) => x.professional.id === picked.id).map((x) => x.role);
                    if (roles.length >= 2) {
                      setNotice(null);
                      setErrors({ ...errors, members: m.alreadyMember });
                      return;
                    }
                    setErrors({ ...errors, members: "" });
                    setDraft({
                      ...draft,
                      members: [
                        ...draft.members,
                        {
                          professional: {
                            id: picked.id,
                            initials: picked.label,
                            name: picked.detail ?? "",
                            displayName: null,
                            status: "Active",
                          },
                          role: roles.includes("Member") ? "Leader" : "Member",
                          joinedOn: today,
                        },
                      ],
                    });
                  }}
                />
              </Field>
            </div>
          )}
          {draft.members.length === 0 ? (
            <p className="text-sm text-muted-foreground">{m.noMembers}</p>
          ) : (
            <Table>
              <thead>
                <tr>
                  <Th>{m.name}</Th>
                  <Th>{m.role}</Th>
                  <Th>
                    <span title={m.memberSinceHelp}>{m.memberSince}</span>
                  </Th>
                  <Th>
                    <span title={m.memberEndsHelp}>{m.memberEnds}</span>
                  </Th>
                  <Th>
                    <span className="sr-only">{m.removeColumn}</span>
                  </Th>
                </tr>
              </thead>
              <tbody>
                {draft.members.map((x, i) => (
                  <tr key={`${x.professional.id}-${i}`}>
                    <Td className={x.professional.status === "Inactive" ? "text-muted-foreground" : undefined}>
                      {who(x.professional)}
                      {x.professional.status === "Inactive" && (
                        <Badge tone="neutral" className="ml-2">
                          {m.inactiveProfessional}
                        </Badge>
                      )}
                    </Td>
                    <Td>
                      <Select
                        aria-label={`${m.role}: ${who(x.professional)}`}
                        value={x.role}
                        disabled={readOnly}
                        onChange={(e) => {
                          const role = e.target.value as Role;
                          const was = original.get(`${x.professional.id}:${role}`);
                          // A new role starts today unless changed; back to the saved role, its saved first day.
                          setMember(i, (y) => ({
                            ...y,
                            role,
                            joinedOn: was ? was.joinedOn : today,
                          }));
                        }}
                      >
                        <option value="Leader">{m["role.Leader"]}</option>
                        <option value="Member">{m["role.Member"]}</option>
                      </Select>
                    </Td>
                    <Td className="whitespace-nowrap tabular-nums">
                      {readOnly && x.joinedOn && date(x.joinedOn)}
                      {!readOnly && (
                        <DateCell
                          id={`member-${i}-joinedOn`}
                          label={format(m.sinceOf, { name: who(x.professional) })}
                          value={x.joinedOn ?? ""}
                          max={today}
                          error={errors[`members.${i}.joinedOn`]}
                          onChange={(value) => setMember(i, (y) => ({ ...y, joinedOn: value }))}
                        />
                      )}
                    </Td>
                    <Td className="whitespace-nowrap tabular-nums">
                      {!readOnly && (
                        <DateCell
                          id={`member-${i}-leftOn`}
                          label={format(m.endsOf, { name: who(x.professional) })}
                          value={x.leftOn ?? ""}
                          min={x.joinedOn}
                          max={today}
                          error={errors[`members.${i}.leftOn`]}
                          onChange={(value) => setMember(i, (y) => ({ ...y, leftOn: value || null }))}
                        />
                      )}
                    </Td>
                    <Td className="text-right">
                      {!readOnly && (
                        <Button
                          type="button"
                          variant="ghost"
                          size="sm"
                          aria-label={format(m.removeMember, { name: who(x.professional) })}
                          onClick={() =>
                            setDraft({
                              ...draft,
                              members: draft.members.filter((_, j) => j !== i),
                            })
                          }
                        >
                          <Icon name="person_remove" size="sm" />
                        </Button>
                      )}
                    </Td>
                  </tr>
                ))}
              </tbody>
            </Table>
          )}
          {mutual && (
            <p className="rounded-lg border bg-muted p-3 text-sm" role="note" data-tour="work-group-mutual">
              <Icon name="sync_alt" size="sm" className="mr-1 align-[-3px]" />
              {m.mutualNote}
            </p>
          )}
          {cannotApprove.length > 0 && (
            <p className="rounded-lg border bg-muted p-3 text-sm" role="note" data-tour="work-group-cannot-approve">
              <Icon name="info" size="sm" className="mr-1 align-[-3px]" />
              {format(m.cannotApproveNote, { names: cannotApprove.map(who).join(", ") })}
            </p>
          )}
          {!readOnly && <p className="text-xs text-muted-foreground">{m.memberSinceHelp}</p>}
        </fieldset>

        {existing && existing.pastMembers.length > 0 && (
          <section
            className="flex flex-col gap-2"
            aria-labelledby="work-group-past"
            data-tour="work-group-past-members"
          >
            <h2 id="work-group-past" className="text-base font-semibold">
              {m.pastMembers}
            </h2>
            <p className="text-xs text-muted-foreground">{m.pastMembersHelp}</p>
            <Table>
              <thead>
                <tr>
                  <Th>{m.name}</Th>
                  <Th>{m.role}</Th>
                  <Th>{m.memberSince}</Th>
                  <Th>{m.leftOn}</Th>
                </tr>
              </thead>
              <tbody>
                {existing.pastMembers.map((x, i) => (
                  <tr key={`${x.professional.id}-${x.joinedOn}-${i}`} className="text-muted-foreground">
                    <Td>{who(x.professional)}</Td>
                    <Td>{labels[`role.${x.role}`]}</Td>
                    <Td className="whitespace-nowrap tabular-nums">{date(x.joinedOn)}</Td>
                    <Td className="whitespace-nowrap tabular-nums">{x.leftOn && date(x.leftOn)}</Td>
                  </tr>
                ))}
              </tbody>
            </Table>
          </section>
        )}

        {!readOnly && (
          <div className="flex gap-2">
            <Button type="submit" disabled={busy} data-tour="work-group-save">
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => navigate("/work-groups")}>
              {m.cancel}
            </Button>
          </div>
        )}
      </form>
      {existing && <History key={existing.version} id={existing.id} version={existing.version} />}
    </section>
  );
}

/** The day three months before `today` (yyyy-MM-dd). */
function threeMonthsBefore(today: string): string {
  const d = new Date(`${today}T00:00:00Z`);
  d.setUTCMonth(d.getUTCMonth() - 3);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
  return d.toISOString().slice(0, 10);
}

/** A date in a member row: labelled for screen readers by the Professional's name, with its own error. */
function DateCell({
  id,
  label,
  value,
  min,
  max,
  error,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  min?: string;
  max?: string;
  error?: string;
  onChange: (value: string) => void;
}) {
  return (
    <div className="flex flex-col gap-1">
      <DateInput
        id={id}
        aria-label={label}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? `${id}-error` : undefined}
        className="w-40"
        value={value}
        min={min}
        max={max}
        onChange={(e) => onChange(e.target.value)}
      />
      {error && (
        <span id={`${id}-error`} role="alert" className="text-xs text-destructive">
          {error}
        </span>
      )}
    </div>
  );
}

function RightsFieldset({
  legend,
  help,
  name,
  value,
  disabled,
  labels,
  error,
  onChange,
}: {
  legend: string;
  help: string;
  name: string;
  value: Right[];
  disabled: boolean;
  labels: Record<string, string>;
  error?: string;
  onChange: (rights: Right[]) => void;
}) {
  return (
    <fieldset className="flex flex-col gap-2 rounded-lg border p-4" aria-describedby={`work-group-${name}-help`}>
      <legend className="px-1 text-sm font-semibold">{legend}</legend>
      <p id={`work-group-${name}-help`} className="text-xs text-muted-foreground">
        {help}
      </p>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="flex flex-wrap gap-4">
        {RIGHTS.map((r) => (
          <label key={r} className="flex items-center gap-2 text-sm">
            <Checkbox
              name={`${name}-${r}`}
              checked={value.includes(r)}
              disabled={disabled}
              onChange={(e) =>
                onChange(ordered(e.target.checked ? [...value, r] : value.filter((v) => v !== r), RIGHTS))
              }
            />
            {labels[`right.${r}`]}
          </label>
        ))}
      </div>
    </fieldset>
  );
}

/** The group's history, newest first, 50 at a time ("Mostrar mais" reads the next page by cursor). */
function History({ id, version }: { id: string; version: number }) {
  const api = useApiClient();
  const { m, dateTime, date } = useI18n(workGroupMessages);
  const words: WorkGroupHistoryWords = {
    created: m.historyCreated,
    activated: m.historyActivated,
    deactivated: m.historyDeactivated,
    name: m.name,
    purposes: m.purposes,
    overMembers: m.leadersOverMembers,
    seeLeaders: m.leadersSeeLeaders,
    overLeaders: m.leadersOverLeaders,
    members: m.members,
    yes: m.yes,
    no: m.no,
    none: m.none,
    more: m.historyMore,
    from: m.historyFrom,
    until: m.historyUntil,
    on: m.historyOn,
    startMoved: m.historyStartMoved,
    date,
    purpose: Object.fromEntries(PURPOSES.map((p) => [p, m[`purpose.${p}`]])),
    right: { See: m["right.See"], Record: m["right.Record"], Change: m["right.Change"], Delete: m["right.Delete"] },
    role: { Leader: m["role.Leader"], Member: m["role.Member"] },
  };
  const first = useApi<WorkGroupHistoryPage>(`/api/work-groups/${id}/history?v=${version}`);
  const [more, setMore] = useState<{ items: WorkGroupChange[]; next: string | null } | null>(null);
  const items = [...(first.status === "ok" ? first.data.items : []), ...(more?.items ?? [])];
  const next = more ? more.next : first.status === "ok" ? first.data.next : null;
  return (
    <section className="flex flex-col gap-2" aria-labelledby="work-group-history" data-tour="work-group-history">
      <h2 id="work-group-history" className="text-base font-semibold">
        {m.history}
      </h2>
      {first.status === "ok" && items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{m.historyEmpty}</p>
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.changedAt}</Th>
              <Th>{m.changedBy}</Th>
              <Th>{m.change}</Th>
            </tr>
          </thead>
          <tbody>
            {items.map((h, i) => (
              <tr key={`${h.changedAt}-${i}`}>
                <Td className="whitespace-nowrap tabular-nums">{dateTime(h.changedAt)}</Td>
                <Td>{h.changedBy}</Td>
                <Td className="break-words">
                  <ChangeLines change={h.change} words={words} />
                </Td>
              </tr>
            ))}
          </tbody>
        </Table>
      )}
      {next && (
        <Button
          type="button"
          variant="ghost"
          size="sm"
          className="self-start"
          onClick={() =>
            void api.get<WorkGroupHistoryPage>(`/api/work-groups/${id}/history?before=${next}`).then((r) => {
              if (r.ok) setMore({ items: [...(more?.items ?? []), ...r.data.items], next: r.data.next });
            })
          }
        >
          {m.showMore}
        </Button>
      )}
    </section>
  );
}

/** A history row's changes, one per line; a plain-text row (older ones, the Pre-load's) as it was written. */
function ChangeLines({ change, words }: { change: string; words: WorkGroupHistoryWords }) {
  const lines = workGroupHistoryLines(change, words);
  if (lines === null) return <>{change}</>;
  return (
    <ul className="flex flex-col gap-0.5">
      {lines.map((line, i) => (
        <li key={i}>{line}</li>
      ))}
    </ul>
  );
}
