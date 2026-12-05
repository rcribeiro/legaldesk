import { useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess, type ProfileRef } from "@/auth/access";
import {
  EmptyState,
  FilterBar,
  KeysetPager,
  KeysetRestartNotice,
  RowActionsTrigger,
  SkeletonRows,
} from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { useCursorRecovery, useKeysetUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Checkbox, Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { useApi } from "@/useApi";
import { workflowTemplateMessages } from "@/features/workflow-templates/messages";
import { templateSource } from "@/features/workflow-templates/source";

import type { AccessChangePage, Profile, TenantUser, UserPage } from "./api";
import { profileMessages } from "./messages";

type Tab = "profiles" | "users" | "history";

/**
 * Administração › Perfis (ADR-0036): the Tenant's Profiles and their Permissions, the Users and the Profiles each holds,
 * and the history of every change. For Users whose Active Profile grants `profiles.manage`.
 */
export function ProfilesPage() {
  const { m } = useI18n(profileMessages);
  const [params, setParams] = useSearchParams();
  const tab = (["users", "history"].includes(params.get("tab") ?? "") ? params.get("tab") : "profiles") as Tab;
  const tabs: { value: Tab; label: string; icon: string }[] = [
    { value: "profiles", label: m.tabProfiles, icon: "badge" },
    { value: "users", label: m.tabUsers, icon: "group" },
    { value: "history", label: m.tabHistory, icon: "history" },
  ];
  return (
    <section className="flex flex-col gap-4" aria-labelledby="profiles-heading">
      <h1 id="profiles-heading" className="text-xl font-semibold">
        {m.profiles}
      </h1>
      <p className="text-sm text-muted-foreground">{m.profilesIntro}</p>
      <LeadersWithoutPermissionsBanner />
      <div role="tablist" className="flex gap-1 border-b" data-tour="profiles-tabs">
        {tabs.map((t) => (
          <button
            key={t.value}
            type="button"
            role="tab"
            id={`tab-${t.value}`}
            aria-selected={tab === t.value}
            aria-controls={`panel-${t.value}`}
            onClick={() => setParams(t.value === "profiles" ? {} : { tab: t.value })}
            className={cn(
              "-mb-px flex items-center gap-1 border-b-[3px] px-3 py-2 text-sm",
              tab === t.value
                ? "border-primary font-semibold"
                : "border-transparent text-muted-foreground hover:text-foreground",
            )}
          >
            <Icon name={t.icon} size="sm" /> {t.label}
          </button>
        ))}
      </div>
      <div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
        {tab === "profiles" && <ProfilesTab saved={params.get("saved")} />}
        {tab === "users" && <UsersTab />}
        {tab === "history" && <HistoryTab />}
      </div>
    </section>
  );
}

type LeaderWithoutPermissions = {
  professional: { id: string; initials: string; name: string; displayName: string | null };
  login: string | null;
  groups: string[];
  cannotApprove: boolean;
  cannotUnlock: boolean;
};

/**
 * Work Group Leaders whose Profiles don't let them approve or unlock their team's time (leadership is scope, the Profile is
 * authority: ADR-0036 §11, docs/specs/access-by-permission.md §3.5), for the Tenant Admin to give them a Profile that does.
 */
function LeadersWithoutPermissionsBanner() {
  const { m, format } = useI18n(profileMessages);
  const leaders = useApi<{ items: LeaderWithoutPermissions[]; total: number }>(
    "/api/work-groups/leaders-without-permissions",
  );
  if (leaders.status !== "ok" || leaders.data.total === 0) return null;
  const shown = leaders.data.items.slice(0, 10);
  const more = leaders.data.total - shown.length;
  return (
    <div className="rounded-lg border bg-muted p-3 text-sm" role="note" data-tour="profiles-leaders-banner">
      <p className="font-medium">
        <Icon name="info" size="sm" className="mr-1 align-[-3px]" />
        {format(m.leadersBannerTitle, { count: String(leaders.data.total) })}
      </p>
      <ul className="mt-1 list-disc pl-6">
        {shown.map((l) => (
          <li key={l.professional.id}>
            {l.professional.initials} · {l.professional.displayName || l.professional.name}
            {l.login ? ` (${l.login})` : ` (${m.leadersBannerNoLogin})`}: {l.groups.join(", ")} —{" "}
            {[l.cannotApprove ? m.leadersBannerApprove : null, l.cannotUnlock ? m.leadersBannerUnlock : null]
              .filter(Boolean)
              .join(", ")}
          </li>
        ))}
      </ul>
      {more > 0 && <p className="mt-1">{format(m.leadersBannerMore, { count: String(more) })}</p>}
      <p className="mt-1 text-muted-foreground">{m.leadersBannerHelp}</p>
    </div>
  );
}

function ProfilesTab({ saved }: { saved: string | null }) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { m, format } = useI18n(profileMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const list = useApi<Profile[]>(`/api/access/profiles?r=${refresh}`);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(
    saved ? { kind: "ok", text: format(m.profileSaved, { name: saved }) } : null,
  );

  const { confirm, dialog } = useConfirm();

  async function remove(p: Profile) {
    const confirmed = await confirm({
      title: format(m.deleteConfirm, { name: p.name }),
      description: m.deleteConfirmBody,
      confirmLabel: m.deleteProfile,
      destructive: true,
    });
    if (!confirmed) return;
    const r = await api.del(`/api/access/profiles/${p.id}?version=${p.version}`);
    if (r.ok) {
      setBanner({ kind: "ok", text: format(m.profileDeleted, { name: p.name }) });
      setRefresh((x) => x + 1);
    } else {
      const code = r.problems[0]?.code;
      setBanner({
        kind: "error",
        text: r.status === 409 ? pm.conflict : code && code in pm ? pm[code as keyof typeof pm] : r.message,
      });
    }
  }

  return (
    <div className="flex flex-col gap-4">
      {dialog}
      <div className="flex flex-wrap items-center gap-2">
        {banner && (
          <p
            role={banner.kind === "error" ? "alert" : "status"}
            className={cn("mr-auto", banner.kind === "error" ? "text-destructive" : "text-success")}
          >
            {banner.text}
          </p>
        )}
        <Button className="ml-auto" asChild data-tour="new-profile">
          <Link to="/profiles/new">
            <Icon name="add" /> {m.newProfile}
          </Link>
        </Button>
      </div>
      {list.status === "error" && <p role="alert">{list.message}</p>}
      {list.status === "ok" && list.data.length === 0 ? (
        <EmptyState icon="badge" title={m.emptyTitle} body={m.emptyBody} />
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.name}</Th>
              <Th className="hidden md:table-cell">{m.description}</Th>
              <Th>{m.permissions}</Th>
              <Th>{m.users}</Th>
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok" ? (
              <SkeletonRows columns={5} />
            ) : (
              list.data.map((p) => (
                <tr key={p.id} className="hover:bg-muted" data-testid={`profile-row-${p.builtInKey ?? p.id}`}>
                  <Td>
                    <Link to={`/profiles/${p.id}`} className="font-semibold hover:underline">
                      {p.name}
                    </Link>
                    <span className="ml-2 inline-flex gap-1">
                      {p.isDefault && <Badge tone="success">{m.defaultBadge}</Badge>}
                      {p.locked && (
                        <Badge>
                          <Icon name="lock" size="sm" /> {m.builtInBadge}
                        </Badge>
                      )}
                    </span>
                  </Td>
                  <Td className="hidden max-w-md text-sm text-muted-foreground md:table-cell">{p.description}</Td>
                  <Td className="tabular-nums">{p.allPermissions ? m.allPermissions : p.permissions.length}</Td>
                  <Td className="tabular-nums">
                    <Link to={`/profiles?tab=users&profileId=${p.id}`} className="hover:underline">
                      {p.users}
                    </Link>
                    {p.isDefault && p.implicitUsers > 0 && (
                      <span className="block text-xs text-muted-foreground">
                        {format(m.implicitUsers, { count: p.implicitUsers })}
                      </span>
                    )}
                  </Td>
                  <Td className="text-right">
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem onSelect={() => navigate(`/profiles/${p.id}`)}>
                          <Icon name={p.locked ? "visibility" : "edit"} size="sm" /> {m.editProfile}
                        </DropdownMenuItem>
                        <DropdownMenuItem onSelect={() => navigate(`/profiles/new?from=${p.id}`)}>
                          <Icon name="content_copy" size="sm" /> {m.duplicateProfile}
                        </DropdownMenuItem>
                        <DropdownMenuItem
                          disabled={p.locked || p.isDefault || p.users > 0}
                          reason={
                            p.locked
                              ? m.deleteLocked
                              : p.isDefault
                                ? m.deleteDefault
                                : format(m.deleteInUse, { count: p.users })
                          }
                          onSelect={() => void remove(p)}
                        >
                          <Icon name="delete" size="sm" /> {m.deleteProfile}
                        </DropdownMenuItem>
                      </DropdownMenuContent>
                    </DropdownMenu>
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}
    </div>
  );
}

/** A User's Profiles being edited; "lookup" while a new sign-in name is typed, before its current Profiles load. */
type Editing = {
  login: string;
  version?: number;
  ids: string[];
  step: "lookup" | "edit";
  signInAdministrator: boolean;
};

const editingOf = (u: TenantUser): Editing => ({
  login: u.login,
  version: u.version,
  ids: u.profiles.map((p) => p.id),
  step: "edit",
  signInAdministrator: u.signInAdministrator,
});

function UsersTab() {
  const api = useApiClient();
  const { reload } = useAccess();
  const { m, format, dateTime } = useI18n(profileMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [params, setParams] = useSearchParams();
  const search = params.get("search") ?? "";
  const profileId = params.get("profileId") ?? "";
  // Keyset pages by sign-in name, never OFFSET (ADR-0048); any other change starts again at the first page.
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "50");
  const [refresh, setRefresh] = useState(0);
  const query = new URLSearchParams(
    Object.entries({ search, profileId, pageSize: String(pageSize), r: String(refresh) }).filter(([, v]) => v),
  );
  const list = useApi<UserPage>(`/api/access/users?${query.toString()}${keyset.api}`);
  // The total comes with the first page only (ADR-0048): kept while later pages show.
  const total = list.status === "ok" ? keyset.withSummary(list.data).total : null;
  const recovery = useCursorRecovery(list, keyset);
  const profiles = useApi<Profile[]>("/api/access/profiles");
  const [editing, setEditing] = useState<Editing | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const go = (changes: Record<string, string>) =>
    setParams(
      Object.fromEntries(
        Object.entries({ ...Object.fromEntries(params), tab: "users", after: "", at: "", ...changes }).filter(
          ([, v]) => v !== "",
        ),
      ),
    );
  const problemText = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);
  const all = profiles.status === "ok" ? profiles.data : [];

  async function save() {
    if (!editing) return;
    const login = editing.login.trim().toLowerCase();
    if (!login) {
      setErrors({ login: pm.required });
      return;
    }
    setBusy(true);
    setBanner(null);
    if (editing.step === "lookup") {
      // A known User's current Profiles load first: they are edited, never replaced unseen.
      const found = await api.get<TenantUser>(`/api/access/users/${encodeURIComponent(login)}`);
      setBusy(false);
      setErrors({});
      setEditing(found.ok ? editingOf(found.data) : { login, ids: [], step: "edit", signInAdministrator: false });
      return;
    }
    const r = await api.put<TenantUser>(`/api/access/users/${encodeURIComponent(login)}/profiles`, {
      version: editing.version,
      profileIds: editing.ids,
    });
    setBusy(false);
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, problemText(p)])));
      setBanner({ kind: "error", text: failureText(r, problemText, pm, onFields("login", "profileIds")) });
      return;
    }
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: format(m.userSaved, { login: r.data.login }) });
    setRefresh((x) => x + 1);
    reload(); // the User may have changed their own Profiles
  }

  const editor = editing && (
    <form
      noValidate
      className="flex flex-col gap-3 rounded-lg border p-4"
      data-tour="user-profiles-form"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      {editing.step === "lookup" ? (
        <Field id="user-login" label={m.login} required help={m.addUserHelp} error={errors.login} className="max-w-sm">
          <Input
            value={editing.login}
            maxLength={200}
            autoFocus
            autoComplete="off"
            onChange={(e) => setEditing({ ...editing, login: e.target.value })}
          />
        </Field>
      ) : (
        <h2 className="text-base font-semibold">{format(m.userProfiles, { login: editing.login })}</h2>
      )}
      {editing.step === "edit" && editing.signInAdministrator && (
        <p className="text-sm text-muted-foreground" role="note">
          <Icon name="lock" size="sm" className="mr-1 align-[-3px]" />
          {m.signInAdministratorHelp}
        </p>
      )}
      <fieldset className="flex flex-col gap-2" hidden={editing.step === "lookup"}>
        <legend className="mb-1 text-xs font-semibold">{m.profiles}</legend>
        <p className="text-xs text-muted-foreground">{m.privilegedNote}</p>
        {all.map((p) => (
          <label key={p.id} className="flex items-center gap-2 text-sm">
            <Checkbox
              checked={editing.ids.includes(p.id)}
              onChange={(e) =>
                setEditing({
                  ...editing,
                  ids: e.target.checked ? [...editing.ids, p.id] : editing.ids.filter((x) => x !== p.id),
                })
              }
            />
            {p.name}
            {p.isDefault && <Badge tone="success">{m.defaultBadge}</Badge>}
          </label>
        ))}
        {errors.profileIds && (
          <p role="alert" className="text-xs text-destructive">
            {errors.profileIds}
          </p>
        )}
        {editing.ids.length === 0 && <p className="text-xs text-muted-foreground">{m.noProfile}</p>}
      </fieldset>
      <div className="flex gap-2">
        <Button type="submit" disabled={busy}>
          <Icon name={editing.step === "lookup" ? "arrow_forward" : "save"} />{" "}
          {editing.step === "lookup" ? m.continueLabel : m.save}
        </Button>
        <Button type="button" variant="ghost" onClick={() => setEditing(null)}>
          {m.cancel}
        </Button>
      </div>
    </form>
  );

  const profileFilter = all.find((p) => p.id === profileId);
  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-muted-foreground">{m.usersIntro}</p>
      <div className="flex flex-wrap items-start gap-2">
        <div className="min-w-64 flex-1">
          <FilterBar
            search={search}
            placeholder={m.searchUsers}
            filters={[
              {
                key: "profileId",
                label: m.profiles,
                options: all.map((p) => ({ value: p.id, label: p.name })),
                chipOnly: false,
              },
            ]}
            values={{ profileId: profileFilter ? profileId : "" }}
            onChange={go}
            tour="users-search"
          />
        </div>
        <Button
          onClick={() => setEditing({ login: "", ids: [], step: "lookup", signInAdministrator: false })}
          data-tour="add-user"
        >
          <Icon name="person_add" /> {m.addUser}
        </Button>
      </div>
      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}
      {editor}
      <KeysetRestartNotice show={recovery.restarted} />
      {list.status === "error" && !recovery.invalid && <p role="alert">{list.message}</p>}
      {list.status === "ok" && list.data.items.length === 0 ? (
        <EmptyState icon="group" title={m.usersEmptyTitle} body={m.usersEmptyBody} />
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.login}</Th>
              <Th className="hidden md:table-cell">{m.name}</Th>
              <Th>{m.profiles}</Th>
              <Th className="hidden md:table-cell">{m.lastSeen}</Th>
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok" ? (
              <SkeletonRows columns={5} />
            ) : (
              list.data.items.map((u) => (
                <tr key={u.login} className="hover:bg-muted" data-testid={`user-row-${u.login}`}>
                  <Td className="font-semibold">{u.login}</Td>
                  <Td className="hidden md:table-cell">
                    {u.name}
                    {u.email && <span className="block text-xs text-muted-foreground">{u.email}</span>}
                  </Td>
                  <Td>
                    {u.profiles.length === 0 && !u.signInAdministrator ? (
                      <span className="text-sm text-muted-foreground">{m.noProfile}</span>
                    ) : (
                      <span className="flex flex-wrap gap-1">
                        {u.signInAdministrator && (
                          <Badge title={m.signInAdministratorHelp}>
                            <Icon name="lock" size="sm" /> {m.signInAdministrator}
                          </Badge>
                        )}
                        {u.profiles.map((p: ProfileRef) => (
                          <Badge key={p.id}>{p.name}</Badge>
                        ))}
                      </span>
                    )}
                  </Td>
                  <Td className="hidden text-sm md:table-cell">{u.lastSeenAt ? dateTime(u.lastSeenAt) : m.never}</Td>
                  <Td className="text-right">
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem onSelect={() => setEditing(editingOf(u))}>
                          <Icon name="manage_accounts" size="sm" /> {m.changeProfiles}
                        </DropdownMenuItem>
                      </DropdownMenuContent>
                    </DropdownMenu>
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}
      {list.status === "ok" && ((total ?? 0) > pageSize || keyset.hasPrevious || list.data.next !== null) && (
        <KeysetPager
          from={keyset.from}
          shown={list.data.items.length}
          total={total}
          hasPrevious={keyset.hasPrevious}
          hasNext={list.data.next !== null}
          onPrevious={() => keyset.previous(pageSize)}
          onNext={() => {
            if (list.data.next) keyset.next(list.data.next, list.data.items.length, { total });
          }}
          label={lm.pages}
          pageSize={pageSize}
          onPageSize={(size) => go({ pageSize: String(size) })}
        />
      )}
    </div>
  );
}

function HistoryTab() {
  const { m, dateTime } = useI18n(profileMessages);
  const labels = m as unknown as Record<string, string>;
  const { m: lm } = useI18n(listMessages);
  const [params, setParams] = useSearchParams();
  // Keyset pages, newest first, never OFFSET (ADR-0048): the history only grows.
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "50");
  const list = useApi<AccessChangePage>(`/api/access/changes?pageSize=${pageSize}${keyset.api}`);
  const total = list.status === "ok" ? keyset.withSummary(list.data).total : null;
  const recovery = useCursorRecovery(list, keyset);
  // "+time-entries.closed-matter -clients.edit (default)": Permission keys read as their labels, markers as words.
  const markers: [string, string][] = [
    ["(no longer default)", m.historyNoLongerDefault],
    ["(default)", m.historyDefault],
    ["(description)", m.historyDescription],
    ["(defaults-2026-11-30-undone)", m.historyDefaultsUndone],
    ["(defaults-2026-11-30)", m.historyDefaults],
    ["(team-review-2026-12-01-undone)", m.historyTeamReviewUndone],
    ["(team-review-2026-12-01)", m.historyTeamReview],
  ];
  const { m: wm, format: wformat } = useI18n(workflowTemplateMessages);
  // "pelo modelo Escritório enxuto (versão 1)": a change a Workflow Template made.
  const sourceText = (source: string | null | undefined) => {
    const template = templateSource(source);
    if (!template) return null;
    const name = wm[`templateName.${template.key}` as keyof typeof wm] ?? template.key;
    return wformat(wm.sourceText, { name, version: String(template.version) });
  };
  const detail = (text: string | null) =>
    markers
      .reduce((t, [marker, label]) => t.split(marker).join(`(${label})`), text ?? "")
      .split(" ")
      .map((token) => {
        const sign = token[0];
        const label = (sign === "+" || sign === "-") && labels[`permission.${token.slice(1)}`];
        return label ? `${sign}${label}` : token;
      })
      .join(" ");
  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-muted-foreground">{m.historyIntro}</p>
      <KeysetRestartNotice show={recovery.restarted} />
      {list.status === "error" && !recovery.invalid && <p role="alert">{list.message}</p>}
      {list.status === "ok" && list.data.items.length === 0 ? (
        <EmptyState icon="history" title={m.historyEmpty} />
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.when}</Th>
              <Th>{m.who}</Th>
              <Th>{m.what}</Th>
              <Th>{m.subject}</Th>
              <Th className="hidden md:table-cell">{m.details}</Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok" ? (
              <SkeletonRows columns={5} />
            ) : (
              list.data.items.map((c) => (
                <tr key={c.id}>
                  <Td className="text-sm whitespace-nowrap">{dateTime(c.occurredAt)}</Td>
                  <Td className="text-sm">{c.changedBy}</Td>
                  <Td className="text-sm">{labels[`kind.${c.kind}`]}</Td>
                  <Td className="text-sm">{c.login ?? c.profileName}</Td>
                  <Td className="hidden text-sm text-muted-foreground md:table-cell">
                    {detail(c.detail)}
                    {sourceText(c.source) && <span className="block text-xs">{sourceText(c.source)}</span>}
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}
      {list.status === "ok" && ((total ?? 0) > pageSize || keyset.hasPrevious || list.data.next !== null) && (
        <KeysetPager
          from={keyset.from}
          shown={list.data.items.length}
          total={total}
          hasPrevious={keyset.hasPrevious}
          hasNext={list.data.next !== null}
          onPrevious={() => keyset.previous(pageSize)}
          onNext={() => {
            if (list.data.next) keyset.next(list.data.next, list.data.items.length, { total });
          }}
          label={lm.pages}
          pageSize={pageSize}
          onPageSize={(size) =>
            setParams(
              Object.fromEntries(
                Object.entries({
                  ...Object.fromEntries(params),
                  tab: "history",
                  after: "",
                  at: "",
                  pageSize: String(size),
                }).filter(([, v]) => v !== ""),
              ),
            )
          }
        />
      )}
    </div>
  );
}
