import { useState } from "react";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem, type ApiResult } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, InlineForm, InlineFormActions, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { Code, CodeSetDetail, CodeSetSummary, CodeType, SeedSet } from "./api";
import { ebillingMessages } from "./messages";

type Banner = { kind: "ok" | "error"; text: string } | null;

/**
 * E-billing Code Sets (ADR-0037 §1; docs/specs/ebilling.md): activate an official UTBMS set, make one of the firm's own, and
 * add, rename or deactivate codes. Nothing is deleted: entries hold the codes' text, so they never change.
 */
export function CodeSetsPage() {
  const api = useApiClient();
  const { m, format } = useI18n(ebillingMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const { confirm, dialog } = useConfirm();
  const { can } = useAccess();
  // Anyone may read the sets; changes need ebilling.manage, and the controls say why when disabled (docs/ux/reference-patterns.md).
  const canManage = can("ebilling.manage");
  const why = canManage ? undefined : "code-sets-locked";
  const [refresh, setRefresh] = useState(0);
  const seeds = useApi<SeedSet[]>(`/api/ebilling/seed-sets?r=${refresh}`);
  const sets = useApi<CodeSetSummary[]>(`/api/ebilling/code-sets?r=${refresh}`);
  const [openId, setOpenId] = useState<string | null>(null);
  const [creating, setCreating] = useState<{ key: string; name: string; description: string } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<Banner>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  /** Shows the outcome of a change: the problems on their fields, or the confirmation, and reloads the lists. */
  function settle<T>(result: ApiResult<T>, done: (data: T) => string): result is { ok: true; data: T } {
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, message, pm, onFields("code", "description", "key", "name", "phase", "type")),
      });
      return false;
    }
    setErrors({});
    setBanner({ kind: "ok", text: done(result.data) });
    setRefresh((r) => r + 1);
    return true;
  }

  async function activate(seed: SeedSet) {
    setBusy(true);
    const result = await api.post<CodeSetDetail>(`/api/ebilling/seed-sets/${encodeURIComponent(seed.key)}/activate`);
    setBusy(false);
    if (settle(result, (d) => format(m.activatedOk, { key: d.key, count: d.codes.length }))) setOpenId(result.data.id);
  }

  async function create() {
    if (!creating) return;
    setBusy(true);
    const result = await api.post<CodeSetDetail>("/api/ebilling/code-sets", {
      key: creating.key.trim(),
      name: creating.name.trim(),
      description: creating.description.trim() || null,
    });
    setBusy(false);
    if (settle(result, () => m.setSaved)) {
      setCreating(null);
      setOpenId(result.data.id);
    }
  }

  async function toggle(set: CodeSetSummary) {
    setBusy(true);
    const result = await api.put<CodeSetDetail>(`/api/ebilling/code-sets/${set.id}`, {
      version: set.version,
      name: set.name,
      description: set.description,
      active: !set.active,
    });
    setBusy(false);
    settle(result, () => (set.active ? m.setDeactivated : m.setActivated));
  }

  return (
    <section className="flex flex-col gap-4" aria-labelledby="code-sets-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="code-sets-heading" className="mr-auto text-xl font-semibold">
          {m.codeSets}
        </h1>
        <Button
          data-tour="new-code-set"
          disabled={!canManage}
          aria-describedby={why}
          onClick={() => setCreating({ key: "", name: "", description: "" })}
        >
          <Icon name="add" /> {m.newCodeSet}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.codeSetsIntro}</p>
      {!canManage && (
        <p id="code-sets-locked" className="text-sm text-muted-foreground">
          <Icon name="lock" className="mr-1 align-[-2px]" />
          {m.manageOnly}
        </p>
      )}
      <p className="rounded-sm border p-2 text-sm" data-tour="increment-advice">
        <Icon name="info" className="mr-1 align-[-2px]" />
        {m.incrementAdvice}
      </p>
      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      <section aria-labelledby="official-heading" className="flex flex-col gap-2" data-tour="official-sets">
        <h2 id="official-heading" className="text-base font-semibold">
          {m.officialSets}
        </h2>
        <p className="text-sm text-muted-foreground">{m.officialSetsIntro}</p>
        {seeds.status === "error" && (
          <ListError message={seeds.message} problems={seeds.problems} onClear={() => setRefresh((r) => r + 1)} />
        )}
        <div className="grid gap-3 md:grid-cols-2">
          {seeds.status === "ok" &&
            seeds.data.map((seed) => (
              <article key={seed.key} className="flex flex-col gap-2 rounded-lg border bg-card p-4">
                <h3 className="font-semibold">{seed.name}</h3>
                <p className="text-xs text-muted-foreground">
                  {format(m.counts, { phases: seed.phases, tasks: seed.tasks, activities: seed.activities })} ·{" "}
                  {seed.version}
                </p>
                <p className="text-xs text-muted-foreground">
                  {m.noticeLead} <span lang="en">{seed.notice}</span>
                </p>
                <div className="mt-auto flex flex-wrap items-center gap-2">
                  {seed.activated.length > 0 && (
                    <Badge tone="success">
                      {format(m.activated, { keys: seed.activated.map((a) => a.key).join(", ") })}
                    </Badge>
                  )}
                  <Button
                    size="sm"
                    variant={seed.activated.length ? "ghost" : "default"}
                    disabled={busy || !canManage}
                    aria-describedby={why}
                    onClick={() => void activate(seed)}
                  >
                    <Icon name="download_done" size="sm" /> {seed.activated.length ? m.activateAgain : m.activate}
                  </Button>
                </div>
              </article>
            ))}
        </div>
      </section>

      {creating && (
        <form
          className="flex flex-wrap items-start gap-2 rounded-lg border p-4"
          noValidate
          aria-label={m.newCodeSet}
          onSubmit={(e) => {
            e.preventDefault();
            void create();
          }}
        >
          <Field id="code-set-key" label={m.key} required help={m.keyHelp} error={errors.key} className="w-48">
            <Input
              value={creating.key}
              maxLength={30}
              autoFocus
              onChange={(e) => setCreating({ ...creating, key: e.target.value.toUpperCase() })}
            />
          </Field>
          <Field
            id="code-set-name"
            label={m.name}
            required
            help={m.nameHelp}
            error={errors.name}
            className="min-w-64 flex-1"
          >
            <Input
              value={creating.name}
              maxLength={100}
              onChange={(e) => setCreating({ ...creating, name: e.target.value })}
            />
          </Field>
          <Field
            id="code-set-description"
            label={m.description}
            help={m.descriptionHelp}
            error={errors.description}
            className="min-w-64 flex-1"
          >
            <Input
              value={creating.description}
              maxLength={1000}
              onChange={(e) => setCreating({ ...creating, description: e.target.value })}
            />
          </Field>
          {/* Inputs line up at the top (each field's help may wrap to a different height); the buttons sit beside them. */}
          <div className="flex gap-2 pt-5">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setCreating(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}

      <section aria-labelledby="sets-heading" className="flex flex-col gap-2">
        <h2 id="sets-heading" className="text-base font-semibold">
          {m.yourSets}
        </h2>
        {sets.status === "error" && (
          <ListError message={sets.message} problems={sets.problems} onClear={() => setRefresh((r) => r + 1)} />
        )}
        {sets.status === "ok" && sets.data.length === 0 ? (
          <EmptyState icon="qr_code_2" title={m.emptyTitle} body={m.emptyBody} />
        ) : (
          <Table data-tour="code-sets-list">
            <thead>
              <tr>
                <Th>{m.key}</Th>
                <Th>{m.name}</Th>
                <Th className="text-right">{m.codesCount}</Th>
                <Th>{m.status}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {sets.status === "error" ? null : sets.status !== "ok" ? (
                <SkeletonRows columns={5} />
              ) : (
                sets.data.map((set) => (
                  <tr key={set.id} className={set.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td className="font-mono font-semibold">{set.key}</Td>
                    <Td>
                      <button
                        type="button"
                        className="text-left hover:underline"
                        onClick={() => setOpenId(openId === set.id ? null : set.id)}
                      >
                        {set.name}
                      </button>
                    </Td>
                    <Td className="text-right">{set.codes}</Td>
                    <Td>
                      <Badge tone={set.active ? "success" : "neutral"}>{set.active ? m.active : m.inactive}</Badge>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => setOpenId(set.id)}>
                            <Icon name="list" size="sm" /> {m.open}
                          </DropdownMenuItem>
                          <DropdownMenuItem disabled={busy || !canManage} onSelect={() => void toggle(set)}>
                            <Icon name={set.active ? "block" : "check_circle"} size="sm" />{" "}
                            {set.active ? m.deactivate : m.activateSet}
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
      </section>

      {openId && (
        <CodeSetPanel
          key={`${openId}-${refresh}`}
          id={openId}
          onClose={() => setOpenId(null)}
          onChanged={(text) => {
            setBanner({ kind: "ok", text });
            setRefresh((r) => r + 1);
          }}
          confirm={confirm}
          canManage={canManage}
        />
      )}
      {dialog}
    </section>
  );
}

const TYPES: CodeType[] = ["Phase", "Task", "Activity", "Expense"];

/** One set's codes: its source and notice, the codes by type, and a form to add one. */
function CodeSetPanel({
  id,
  onClose,
  onChanged,
  confirm,
  canManage,
}: {
  id: string;
  onClose: () => void;
  onChanged: (text: string) => void;
  confirm: ReturnType<typeof useConfirm>["confirm"];
  canManage: boolean;
}) {
  const api = useApiClient();
  const { m, format } = useI18n(ebillingMessages);
  const { m: pm } = useI18n(problemMessages);
  const set = useApi<CodeSetDetail>(`/api/ebilling/code-sets/${id}`);
  const [draft, setDraft] = useState<{ type: CodeType; code: string; name: string; phase: string }>({
    type: "Task",
    code: "",
    name: "",
    phase: "",
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (set.status !== "ok") {
    return set.status === "error" ? (
      <ListError message={set.message} problems={set.problems} onClear={onClose} />
    ) : (
      <p className="text-sm">{m.loading}</p>
    );
  }
  const data = set.data;
  const phases = data.codes.filter((c) => c.type === "Phase" && c.active);

  async function send(result: Promise<ApiResult<CodeSetDetail>>, done: string) {
    setBusy(true);
    const r = await result;
    setBusy(false);
    if (!r.ok) {
      setErrors(
        Object.fromEntries(r.problems.map((p) => [p.path, p.code in pm ? pm[p.code as keyof typeof pm] : p.message])),
      );
      setError(
        failureText(
          r,
          (p) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message),
          pm,
          onFields("code", "description", "key", "name", "phase", "type"),
        ),
      );
      return;
    }
    setErrors({});
    setError(null);
    onChanged(done);
  }

  async function toggle(code: Code) {
    if (
      code.active &&
      !(await confirm({
        title: format(m.confirmDeactivateCode, { code: code.code }),
        description: m.confirmDeactivateCodeBody,
        confirmLabel: m.deactivate,
        destructive: true,
      }))
    )
      return;
    await send(
      api.put<CodeSetDetail>(`/api/ebilling/code-sets/${id}/codes/${code.id}`, {
        version: data.version,
        name: code.name,
        active: !code.active,
      }),
      format(code.active ? m.codeDeactivated : m.codeActivated, { code: code.code }),
    );
  }

  return (
    <section
      aria-labelledby="code-set-panel-heading"
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      data-testid="code-set-panel"
    >
      <div className="flex flex-wrap items-start gap-2">
        <div className="mr-auto">
          <h2 id="code-set-panel-heading" className="text-base font-semibold">
            <span className="font-mono">{data.key}</span> · {data.name}
          </h2>
          {data.description && <p className="text-sm text-muted-foreground">{data.description}</p>}
        </div>
        <Button variant="ghost" size="sm" onClick={onClose}>
          <Icon name="close" size="sm" /> {m.close}
        </Button>
      </div>
      {data.notice && (
        <dl className="grid gap-1 text-xs text-muted-foreground sm:grid-cols-[auto_1fr] sm:gap-x-3">
          <dt className="font-semibold">{m.source}</dt>
          <dd>{data.source}</dd>
          <dt className="font-semibold">{m.version}</dt>
          <dd>{data.sourceVersion}</dd>
          <dt className="font-semibold">{m.notice}</dt>
          <dd>
            {m.noticeLead} <span lang="en">{data.notice}</span>
          </dd>
        </dl>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {canManage && (
        <InlineForm
          noValidate
          aria-label={m.addCode}
          onSubmit={(e) => {
            e.preventDefault();
            void send(
              api.post<CodeSetDetail>(`/api/ebilling/code-sets/${id}/codes`, {
                version: data.version,
                type: draft.type,
                code: draft.code.trim(),
                name: draft.name.trim(),
                phase: draft.type === "Task" && draft.phase ? draft.phase : null,
              }),
              format(m.codeAdded, { code: draft.code.trim().toUpperCase() }),
            );
          }}
        >
          <Field id="new-code-type" label={m.type} required error={errors.type} className="w-36">
            <Select value={draft.type} onChange={(e) => setDraft({ ...draft, type: e.target.value as CodeType })}>
              {TYPES.map((t) => (
                <option key={t} value={t}>
                  {m[t]}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="new-code-code" label={m.code} required help={m.codeHelp} error={errors.code} className="w-36">
            <Input
              value={draft.code}
              maxLength={10}
              onChange={(e) => setDraft({ ...draft, code: e.target.value.toUpperCase() })}
            />
          </Field>
          <Field id="new-code-name" label={m.name} required error={errors.name} className="min-w-56 flex-1">
            <Input value={draft.name} maxLength={200} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
          </Field>
          {draft.type === "Task" && phases.length > 0 && (
            <Field id="new-code-phase" label={m.phase} required error={errors.phase} className="w-48">
              <Select value={draft.phase} onChange={(e) => setDraft({ ...draft, phase: e.target.value })}>
                <option value="">—</option>
                {phases.map((p) => (
                  <option key={p.id} value={p.code}>
                    {p.code} · {p.name}
                  </option>
                ))}
              </Select>
            </Field>
          )}
          <InlineFormActions>
            <Button type="submit" disabled={busy}>
              <Icon name="add" /> {m.addCode}
            </Button>
          </InlineFormActions>
        </InlineForm>
      )}
      <Table>
        <thead>
          <tr>
            <Th>{m.type}</Th>
            <Th>{m.code}</Th>
            <Th>{m.name}</Th>
            <Th>{m.phase}</Th>
            <Th>{m.status}</Th>
            <Th>
              <span className="sr-only">{m.status}</span>
            </Th>
          </tr>
        </thead>
        <tbody>
          {data.codes.map((c) => (
            <tr key={c.id} className={c.active ? undefined : "text-muted-foreground"}>
              <Td>{m[c.type]}</Td>
              <Td className="font-mono">{c.code}</Td>
              <Td>{c.name}</Td>
              <Td className="font-mono">{c.phase ?? ""}</Td>
              <Td>
                <Badge tone={c.active ? "success" : "neutral"}>{c.active ? m.active : m.inactive}</Badge>
              </Td>
              <Td className="text-right">
                <Button
                  variant="ghost"
                  size="sm"
                  disabled={busy || !canManage}
                  aria-describedby={canManage ? undefined : "code-sets-locked"}
                  onClick={() => void toggle(c)}
                >
                  {c.active ? m.deactivate : m.activateSet}
                  <span className="sr-only"> {c.code}</span>
                </Button>
              </Td>
            </tr>
          ))}
        </tbody>
      </Table>
    </section>
  );
}
