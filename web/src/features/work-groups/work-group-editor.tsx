import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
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
import { workGroupMessages } from "./messages";

type Member = { professional: WorkGroupProfessional; role: Role; joinedOn?: string };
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
 * a Member. One Save sends the settings and the members together; removing members or deactivating the group asks first.
 * Users without `work-groups.manage` see it read-only. The group's history is listed below.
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
            : p.code in pm
              ? pm[p.code as keyof typeof pm]
              : p.message;
  const toggle = <T extends string>(list: T[], value: T, on: boolean) =>
    on ? [...list.filter((v) => v !== value), value] : list.filter((v) => v !== value);
  const who = (p: WorkGroupProfessional) => `${p.initials} · ${p.displayName || p.name}`;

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
    const removed = (existing?.members ?? []).filter(
      (was) => !draft.members.some((now) => now.professional.id === was.professional.id),
    );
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
    const members = draft.members.map((x) => ({ professionalId: x.professional.id, role: x.role }));
    // One save for the settings and the members: both are kept, or neither.
    const result = existing
      ? await api.put<WorkGroup>(`/api/work-groups/${existing.id}`, { version: existing.version, ...settings, members })
      : await api.post<WorkGroup>("/api/work-groups", { ...settings, members });
    setBusy(false);
    if (!result.ok) {
      setErrors(
        Object.fromEntries(
          result.problems.map((p) => [p.path.startsWith("members[") ? "members" : p.path, problemText(p)]),
        ),
      );
      setBanner(result.status === 409 ? pm.conflict : result.problems.length ? pm.attention : result.message);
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
        <Field id="work-group-name" label={m.name} required error={errors.name}>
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
                    if (draft.members.some((x) => x.professional.id === picked.id)) {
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
                          role: "Member",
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
                  <Th>{m.memberSince}</Th>
                  <Th>
                    <span className="sr-only">{m.removeMember}</span>
                  </Th>
                </tr>
              </thead>
              <tbody>
                {draft.members.map((x) => (
                  <tr key={x.professional.id}>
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
                        onChange={(e) =>
                          setDraft({
                            ...draft,
                            members: draft.members.map((y) =>
                              y.professional.id === x.professional.id ? { ...y, role: e.target.value as Role } : y,
                            ),
                          })
                        }
                      >
                        <option value="Leader">{m["role.Leader"]}</option>
                        <option value="Member">{m["role.Member"]}</option>
                      </Select>
                    </Td>
                    <Td className="whitespace-nowrap tabular-nums">{x.joinedOn ? date(x.joinedOn) : ""}</Td>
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
                              members: draft.members.filter((y) => y.professional.id !== x.professional.id),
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
        </fieldset>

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

function RightsFieldset({
  legend,
  help,
  name,
  value,
  disabled,
  labels,
  onChange,
}: {
  legend: string;
  help: string;
  name: string;
  value: Right[];
  disabled: boolean;
  labels: Record<string, string>;
  onChange: (rights: Right[]) => void;
}) {
  return (
    <fieldset className="flex flex-col gap-2 rounded-lg border p-4" aria-describedby={`work-group-${name}-help`}>
      <legend className="px-1 text-sm font-semibold">{legend}</legend>
      <p id={`work-group-${name}-help`} className="text-xs text-muted-foreground">
        {help}
      </p>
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
  const { m, dateTime } = useI18n(workGroupMessages);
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
                <Td className="break-words">{h.change}</Td>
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
