import { Fragment, useState, type ReactNode } from "react";
import { Link } from "react-router";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText as describe, wallClock } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { EmptyState, SkeletonRows, StatusTabs } from "@/components/list/list-controls";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { ClientPicker, type PickedClient } from "@/features/matters/client-picker";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { TEAM_UNLOCK_COUNT_PATH, TEAM_UNLOCK_SEARCH, type PickedMatter, type ProfessionalOption } from "./api";
import { cutoffExceptionMessages } from "./cutoff-exception-messages";
import { MatterPicker } from "./matter-picker";
import { timeEntryMessages } from "./messages";
import { ProfessionalPicker } from "./professional-picker";

type Who = { id: string; initials: string; name: string };
type Common = {
  id: string;
  version: number;
  from: string;
  to: string;
  until: string;
  reason: string;
  active: boolean;
  createdBy: string;
  endedBy: string | null;
  endedAt: string | null;
};
type Unlock = Common & { professional: Who | null };
type ReclassWindow = Common & {
  users: string[];
  client: { code: string; name: string } | null;
  matter: { code: string; name: string } | null;
  professional: Who | null;
};

/**
 * Cut-off Unlocks and Reclassification Windows (ADR-0042 §4): Tempo › Desbloqueios e reclassificações. Each section shows to
 * Users whose Active Profile has its Permission (time-entries.unlock-periods, time-entries.manage-reclassification); the
 * unlocks also to Work Group Leaders, for the Members they lead (ADR-0043 §5).
 */
export function CutoffExceptionsPage() {
  const { can } = useAccess();
  const { m } = useI18n(cutoffExceptionMessages);
  const { m: tm } = useI18n(timeEntryMessages);
  const anyone = can("time-entries.unlock-periods");
  // A Leader unlocks only with time-entries.unlock-team-periods (ADR-0042 amendment 2026-12-01); otherwise the page says why.
  const team = useApi<{ total: number }>(
    anyone || !can("time-entries.unlock-team-periods") ? null : TEAM_UNLOCK_COUNT_PATH,
  );
  const leads = team.status === "ok" && team.data.total > 0;
  const unlocks = anyone || leads || can("time-entries.unlock-own-periods");
  const windows = can("time-entries.manage-reclassification");
  return (
    <section className="flex flex-col gap-6" aria-labelledby="cutoff-exceptions-heading">
      <div>
        <Link to="/time-entries" className="text-xs text-muted-foreground hover:underline">
          ← {tm.backToTimesheet}
        </Link>
        <h1 id="cutoff-exceptions-heading" className="text-xl font-semibold">
          {m.title}
        </h1>
        <p className="text-sm text-muted-foreground">{m.intro}</p>
      </div>
      {!unlocks && !windows && <p role="alert">{m.noPermission}</p>}
      {unlocks && <UnlocksSection teamOnly={!anyone} />}
      {windows && <WindowsSection />}
    </section>
  );
}

/** "2026-12-10T18:00" typed in the browser, as an instant the API stores. */
/** "2026-12-10T18:00" as typed: the API reads it in the firm's time zone, whatever the browser's. */
const toLocal = (local: string) => local || null;

function useBanner() {
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const view = banner && (
    <p
      role={banner.kind === "error" ? "alert" : "status"}
      className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
    >
      {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
      {banner.text}
    </p>
  );
  return { setBanner, view };
}

function Section({
  id,
  title,
  intro,
  action,
  children,
}: {
  id: string;
  title: string;
  intro: string;
  action: ReactNode;
  children: ReactNode;
}) {
  return (
    <section
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      aria-labelledby={`${id}-heading`}
      data-tour={id}
    >
      <div className="flex flex-wrap items-center gap-3">
        <h2 id={`${id}-heading`} className="mr-auto text-base font-semibold">
          {title}
        </h2>
        {action}
      </div>
      <p className="text-sm text-muted-foreground">{intro}</p>
      {children}
    </section>
  );
}

/** The status of an exception: in effect, ended by someone, or past its deadline. */
function Status({ item }: { item: Common }) {
  const { m, format, dateTime } = useI18n(cutoffExceptionMessages);
  if (item.active) return <Badge tone="success">{m.active}</Badge>;
  return (
    <Badge tone="neutral">
      {item.endedBy && item.endedAt
        ? format(m.endedBy, { user: item.endedBy, date: dateTime(item.endedAt) })
        : m.expired}
    </Badge>
  );
}

/** The row's "Encerrar" action, confirmed on the row itself. */
function EndAction({
  item,
  path,
  columns,
  onEnded,
}: {
  item: Common;
  path: string;
  columns: number;
  onEnded: (ok: boolean, text: string) => void;
}) {
  const api = useApiClient();
  const { m } = useI18n(cutoffExceptionMessages);
  const { m: pm } = useI18n(problemMessages);
  const [confirming, setConfirming] = useState(false);
  if (!item.active) return null;
  return confirming ? (
    <tr className="bg-muted">
      <Td colSpan={columns}>
        <div className="flex flex-wrap items-center gap-2" role="group" aria-label={m.end}>
          <span className="mr-auto text-sm">{m.confirmEnd}</span>
          <Button
            size="sm"
            autoFocus
            onClick={() =>
              void api.post(`${path}/${item.id}/end`, { version: item.version }).then((r) => {
                setConfirming(false);
                // Changed or ended by someone else since the list loaded: say so; the list reloads.
                onEnded(
                  r.ok,
                  r.ok
                    ? m.endedOk
                    : r.status === 409 || r.problems[0]?.code === "already-ended"
                      ? pm.conflict
                      : r.message,
                );
              })
            }
          >
            <Icon name="lock" size="sm" /> {m.end}
          </Button>
          <Button size="sm" variant="ghost" onClick={() => setConfirming(false)}>
            {m.cancel}
          </Button>
        </div>
      </Td>
    </tr>
  ) : (
    <tr>
      <Td colSpan={columns} className="py-1 text-right">
        <Button size="sm" variant="outline" onClick={() => setConfirming(true)}>
          <Icon name="lock" size="sm" /> {m.end}
        </Button>
      </Td>
    </tr>
  );
}

/** `teamOnly`: a Leader without time-entries.unlock-periods, who unlocks only the Members of their Work Groups. */
function UnlocksSection({ teamOnly }: { teamOnly: boolean }) {
  const api = useApiClient();
  const { m, date } = useI18n(cutoffExceptionMessages);
  const { m: pm } = useI18n(problemMessages);
  const [tab, setTab] = useState("true");
  const [refresh, setRefresh] = useState(0);
  const list = useApi<Unlock[]>(`/api/cutoff-unlocks?active=${tab}&r=${refresh}`);
  const [form, setForm] = useState<{
    professional: ProfessionalOption | null;
    from: string;
    to: string;
    until: string;
    reason: string;
  } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const { setBanner, view } = useBanner();
  const text = (p: ApiProblem) => describe(p, pm, date, pm.endOfDay);

  async function save() {
    if (!form) return;
    setBusy(true);
    setBanner(null);
    const r = await api.post<Unlock>("/api/cutoff-unlocks", {
      professionalId: form.professional?.id ?? null,
      from: form.from || null,
      to: form.to || null,
      until: toLocal(form.until),
      reason: form.reason,
    });
    setBusy(false);
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, text(p)])));
      return setBanner({
        kind: "error",
        text: failureText(
          r,
          text,
          pm,
          onFields("clientId", "from", "matterId", "professionalId", "reason", "to", "until", "users"),
        ),
      });
    }
    setErrors({});
    setForm(null);
    setTab("true");
    setRefresh((x) => x + 1);
    setBanner({ kind: "ok", text: m.unlockSaved });
  }

  return (
    <Section
      id="cutoff-unlocks"
      title={m.unlocks}
      intro={m.unlocksIntro}
      action={
        <Button
          data-tour="new-cutoff-unlock"
          onClick={() => setForm({ professional: null, from: "", to: "", until: "", reason: "" })}
        >
          <Icon name="lock_open" /> {m.newUnlock}
        </Button>
      }
    >
      {view}
      {form && (
        <form
          noValidate
          className="grid gap-3 rounded-lg border p-4 md:grid-cols-2"
          onSubmit={(e) => {
            e.preventDefault();
            void save();
          }}
        >
          <Field
            id="unlock-professional"
            label={m.professional}
            required
            help={m.professionalHelp}
            error={errors.professionalId}
          >
            <ProfessionalPicker
              value={form.professional}
              searchPath={teamOnly ? TEAM_UNLOCK_SEARCH : undefined}
              onChange={(p) => setForm({ ...form, professional: p })}
            />
          </Field>
          <Field id="unlock-until" label={m.until} required help={m.untilHelp} error={errors.until}>
            <Input
              type="datetime-local"
              value={form.until}
              onChange={(e) => setForm({ ...form, until: e.target.value })}
            />
          </Field>
          <Field id="unlock-from" label={m.from} required error={errors.from}>
            <Input type="date" value={form.from} onChange={(e) => setForm({ ...form, from: e.target.value })} />
          </Field>
          <Field id="unlock-to" label={m.to} required error={errors.to}>
            <Input type="date" value={form.to} onChange={(e) => setForm({ ...form, to: e.target.value })} />
          </Field>
          <Field id="unlock-reason" label={m.reason} required error={errors.reason} className="md:col-span-2">
            <Textarea
              value={form.reason}
              maxLength={2000}
              onChange={(e) => setForm({ ...form, reason: e.target.value })}
            />
          </Field>
          <div className="flex gap-2 md:col-span-2">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setForm(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}
      <StatusTabs
        tabs={[
          { value: "true", label: m.active },
          { value: "false", label: m.ended },
        ]}
        value={tab}
        onChange={setTab}
      />
      {list.status === "ok" && list.data.length === 0 ? (
        <EmptyState icon="lock_open" title={m.emptyUnlocks} />
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.professional}</Th>
              <Th>{m.period}</Th>
              <Th>{m.until}</Th>
              <Th>{m.reason}</Th>
              <Th>{m.createdBy}</Th>
              <Th>{m.status}</Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok"
              ? list.status === "loading" && <SkeletonRows columns={6} />
              : list.data.map((u) => (
                  <Fragment key={u.id}>
                    <tr>
                      <Td className="font-semibold" title={u.professional?.name}>
                        {u.professional?.initials}
                      </Td>
                      <Td className="tabular-nums">
                        {date(u.from)} – {date(u.to)}
                      </Td>
                      <Td className="tabular-nums">{wallClock(u.until, date)}</Td>
                      <Td className="max-w-72 truncate" title={u.reason}>
                        {u.reason}
                      </Td>
                      <Td>{u.createdBy}</Td>
                      <Td>
                        <Status item={u} />
                      </Td>
                    </tr>
                    <EndAction
                      item={u}
                      path="/api/cutoff-unlocks"
                      columns={6}
                      onEnded={(ok, t) => {
                        setBanner({ kind: ok ? "ok" : "error", text: t });
                        setRefresh((x) => x + 1);
                      }}
                    />
                  </Fragment>
                ))}
          </tbody>
        </Table>
      )}
    </Section>
  );
}

function WindowsSection() {
  const api = useApiClient();
  const { m, date } = useI18n(cutoffExceptionMessages);
  const { m: pm } = useI18n(problemMessages);
  const [tab, setTab] = useState("true");
  const [refresh, setRefresh] = useState(0);
  const list = useApi<ReclassWindow[]>(`/api/reclassification-windows?active=${tab}&r=${refresh}`);
  type Form = {
    users: string;
    client: PickedClient | null;
    matter: PickedMatter | null;
    professional: ProfessionalOption | null;
    from: string;
    to: string;
    until: string;
    reason: string;
  };
  const empty: Form = {
    users: "",
    client: null,
    matter: null,
    professional: null,
    from: "",
    to: "",
    until: "",
    reason: "",
  };
  const [form, setForm] = useState<Form | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const { setBanner, view } = useBanner();
  const text = (p: ApiProblem) => describe(p, pm, date, pm.endOfDay);

  async function save() {
    if (!form) return;
    setBusy(true);
    setBanner(null);
    const r = await api.post<ReclassWindow>("/api/reclassification-windows", {
      users: form.users
        .split(",")
        .map((u) => u.trim())
        .filter(Boolean),
      clientId: form.client?.id ?? null,
      matterId: form.matter?.id ?? null,
      professionalId: form.professional?.id ?? null,
      from: form.from || null,
      to: form.to || null,
      until: toLocal(form.until),
      reason: form.reason,
    });
    setBusy(false);
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, text(p)])));
      return setBanner({
        kind: "error",
        text: failureText(
          r,
          text,
          pm,
          onFields("clientId", "from", "matterId", "professionalId", "reason", "to", "until", "users"),
        ),
      });
    }
    setErrors({});
    setForm(null);
    setTab("true");
    setRefresh((x) => x + 1);
    setBanner({ kind: "ok", text: m.windowSaved });
  }

  return (
    <Section
      id="reclassification-windows"
      title={m.windows}
      intro={m.windowsIntro}
      action={
        <Button data-tour="new-reclassification-window" onClick={() => setForm(empty)}>
          <Icon name="swap_horiz" /> {m.newWindow}
        </Button>
      }
    >
      {view}
      {form && (
        <form
          noValidate
          className="grid gap-3 rounded-lg border p-4 md:grid-cols-2"
          onSubmit={(e) => {
            e.preventDefault();
            void save();
          }}
        >
          <Field id="window-from" label={m.entriesFrom} required error={errors.from}>
            <Input type="date" value={form.from} onChange={(e) => setForm({ ...form, from: e.target.value })} />
          </Field>
          <Field id="window-to" label={m.entriesTo} required error={errors.to}>
            <Input type="date" value={form.to} onChange={(e) => setForm({ ...form, to: e.target.value })} />
          </Field>
          <Field id="window-client" label={m.client} help={m.clientHelp} error={errors.clientId}>
            {form.client ? (
              <div id="window-client" className="flex flex-wrap items-center gap-2 text-sm">
                <span>
                  <span className="text-muted-foreground tabular-nums">{form.client.code}</span> · {form.client.name}
                </span>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => setForm({ ...form, client: null, matter: null })}
                >
                  <Icon name="close" size="sm" /> {m.remove}
                </Button>
              </div>
            ) : (
              <ClientPicker
                id="window-client"
                label={m.chooseClient}
                onPick={(c) => setForm({ ...form, client: c, matter: null })}
              />
            )}
          </Field>
          <Field id="window-matter" label={m.matter} help={m.matterHelp} error={errors.matterId}>
            <MatterPicker
              key={form.client?.id ?? "any"}
              clientId={form.client?.id}
              value={form.matter}
              onChange={(mt) => setForm({ ...form, matter: mt })}
            />
          </Field>
          <Field id="window-professional" label={m.professional} error={errors.professionalId}>
            <ProfessionalPicker
              value={form.professional}
              placeholder={m.anyProfessional}
              onChange={(p) => setForm({ ...form, professional: p })}
            />
          </Field>
          <Field id="window-users" label={m.users} help={m.usersHelp} error={errors.users}>
            <Input
              value={form.users}
              placeholder={m.anyone}
              onChange={(e) => setForm({ ...form, users: e.target.value })}
            />
          </Field>
          <Field id="window-until" label={m.until} required error={errors.until}>
            <Input
              type="datetime-local"
              value={form.until}
              onChange={(e) => setForm({ ...form, until: e.target.value })}
            />
          </Field>
          <Field id="window-reason" label={m.reason} required error={errors.reason} className="md:col-span-2">
            <Textarea
              value={form.reason}
              maxLength={2000}
              onChange={(e) => setForm({ ...form, reason: e.target.value })}
            />
          </Field>
          <div className="flex gap-2 md:col-span-2">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setForm(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}
      <StatusTabs
        tabs={[
          { value: "true", label: m.active },
          { value: "false", label: m.ended },
        ]}
        value={tab}
        onChange={setTab}
      />
      {list.status === "ok" && list.data.length === 0 ? (
        <EmptyState icon="swap_horiz" title={m.emptyWindows} />
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.period}</Th>
              <Th>{m.filters}</Th>
              <Th>{m.users}</Th>
              <Th>{m.until}</Th>
              <Th>{m.reason}</Th>
              <Th>{m.status}</Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok"
              ? list.status === "loading" && <SkeletonRows columns={6} />
              : list.data.map((w) => (
                  <Fragment key={w.id}>
                    <tr>
                      <Td className="tabular-nums">
                        {date(w.from)} – {date(w.to)}
                      </Td>
                      <Td>
                        {[
                          w.client ? `${w.client.code} · ${w.client.name}` : m.anyClient,
                          w.matter ? `${w.matter.code} · ${w.matter.name}` : null,
                          w.professional ? w.professional.initials : null,
                        ]
                          .filter(Boolean)
                          .join(" / ")}
                      </Td>
                      <Td>{w.users.length ? w.users.join(", ") : m.anyone}</Td>
                      <Td className="tabular-nums">{wallClock(w.until, date)}</Td>
                      <Td className="max-w-72 truncate" title={w.reason}>
                        {w.reason}
                      </Td>
                      <Td>
                        <Status item={w} />
                      </Td>
                    </tr>
                    <EndAction
                      item={w}
                      path="/api/reclassification-windows"
                      columns={6}
                      onEnded={(ok, t) => {
                        setBanner({ kind: ok ? "ok" : "error", text: t });
                        setRefresh((x) => x + 1);
                      }}
                    />
                  </Fragment>
                ))}
          </tbody>
        </Table>
      )}
    </Section>
  );
}
