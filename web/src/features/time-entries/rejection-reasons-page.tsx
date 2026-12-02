import { useState } from "react";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { EmptyState, ListError, ResultCount, RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, InlineForm, InlineFormActions, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { RejectionReason } from "./api";
import { approvalMessages } from "./approval-messages";
import { timeEntryMessages } from "./messages";

/**
 * Administração › Motivos de recusa (glossary: Rejection Reason; docs/specs/timesheet-policies.md): the reasons reviewers pick
 * when rejecting time, edited in place by Users with `configuration.manage`. No delete, only deactivate: past rejections keep
 * their reasons.
 */
export function RejectionReasonsPage() {
  const api = useApiClient();
  const { m } = useI18n(approvalMessages);
  const { m: tm } = useI18n(timeEntryMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const list = useApi<RejectionReason[]>(`/api/rejection-reasons?r=${refresh}`);
  const [editing, setEditing] = useState<{ id?: string; version?: number; name: string } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) => (m as Record<string, string>)[`code.${p.code}`] ?? p.message;

  async function save(reason: { id?: string; version?: number; name: string; active: boolean }, done: string) {
    setBusy(true);
    setBanner(null);
    const body = { version: reason.version, name: reason.name.trim(), active: reason.active };
    const result = reason.id
      ? await api.put<RejectionReason>(`/api/rejection-reasons/${reason.id}`, body)
      : await api.post<RejectionReason>("/api/rejection-reasons", body);
    setBusy(false);
    if (!result.ok) {
      const onName = result.problems.find((p) => p.path === "name");
      setError(onName ? message(onName) : null);
      setBanner({ kind: "error", text: failureText(result, message, pm, onFields("name")) });
      return;
    }
    setError(null);
    setEditing(null);
    setBanner({ kind: "ok", text: done });
    setRefresh((r) => r + 1);
  }

  const form = editing && (
    <InlineForm
      className="rounded-lg border p-4"
      noValidate
      data-tour="rejection-reason-form"
      aria-label={editing.id ? m.editReason : m.newReason}
      onSubmit={(e) => {
        e.preventDefault();
        if (!editing.name.trim()) return setError(m["code.required"]);
        const current = list.status === "ok" ? list.data.find((r) => r.id === editing.id) : undefined;
        void save({ ...editing, active: current?.active ?? true }, m.saved);
      }}
    >
      <Field
        id="rejection-reason-name"
        label={m.reasonName}
        help={m.reasonNameHelp}
        required
        error={error ?? undefined}
        className="min-w-64 flex-1"
      >
        <Input
          value={editing.name}
          maxLength={200}
          autoFocus
          onChange={(e) => setEditing({ ...editing, name: e.target.value })}
        />
      </Field>
      <InlineFormActions>
        <Button type="submit" disabled={busy}>
          <Icon name="save" /> {m.save}
        </Button>
        <Button
          type="button"
          variant="ghost"
          onClick={() => {
            setEditing(null);
            setError(null);
          }}
        >
          {m.cancel}
        </Button>
      </InlineFormActions>
    </InlineForm>
  );

  return (
    <section className="flex flex-col gap-4" aria-labelledby="rejection-reasons-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="rejection-reasons-heading" className="mr-auto text-xl font-semibold">
          {m.reasonsTitle}
        </h1>
        <Button onClick={() => setEditing({ name: "" })} data-tour="new-rejection-reason">
          <Icon name="add" /> {m.newReason}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.reasonsIntro}</p>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.text}
        </p>
      )}
      {form}

      {list.status === "error" && (
        <ListError message={list.message} problems={list.problems} onClear={() => setRefresh((r) => r + 1)} />
      )}
      <ResultCount count={list.status === "ok" ? list.data.length : null} />
      {list.status === "ok" && list.data.length === 0 && !editing ? (
        <EmptyState
          icon="playlist_remove"
          title={m.reasonsEmpty}
          body={m.reasonsEmptyBody}
          action={
            <Button onClick={() => setEditing({ name: "" })}>
              <Icon name="add" /> {m.newReason}
            </Button>
          }
        />
      ) : (
        <div data-tour="rejection-reasons-list">
          <Table>
            <thead>
              <tr>
                <Th>{m.reasonName}</Th>
                <Th>{tm.status}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {list.status === "error" ? null : list.status !== "ok" ? (
                <SkeletonRows columns={3} />
              ) : (
                list.data.map((r) => (
                  <tr key={r.id} className={r.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td className="font-semibold">{r.name}</Td>
                    <Td>
                      <Badge tone={r.active ? "success" : "neutral"}>{r.active ? m.active : m.inactive}</Badge>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => setEditing({ id: r.id, version: r.version, name: r.name })}>
                            <Icon name="edit" size="sm" /> {m.edit}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => void save({ ...r, active: !r.active }, m.saved)}>
                            <Icon name={r.active ? "block" : "check_circle"} size="sm" />{" "}
                            {r.active ? tm.deactivate : tm.activate}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))
              )}
            </tbody>
          </Table>
        </div>
      )}
    </section>
  );
}
