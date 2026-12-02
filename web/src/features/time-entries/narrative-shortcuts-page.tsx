import { useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import {
  EmptyState,
  FilterBar,
  ListError,
  ResultCount,
  RowActionsTrigger,
  SkeletonRows,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { shortcutMessages } from "./shortcut-messages";

export type NarrativeShortcut = {
  id: string;
  version: number;
  abbreviation: string;
  expansion: string;
  active: boolean;
};
type ShortcutPage = { items: NarrativeShortcut[]; total: number | null; next: string | null };
type Editing = { id?: string; version?: number; abbreviation: string; expansion: string; active: boolean };

/**
 * Administração › Termos de substituição (glossary: Narrative Shortcut; docs/specs/timesheet-productivity.md §3.8): the firm's
 * abbreviations, edited in place by Users with `configuration.manage`. No delete, only deactivate. Filtered, sorted by the
 * abbreviation and exported like any list (docs/ux/list-parity.md); 50 rows at a time, more on request (keyset on the server).
 */
export function NarrativeShortcutsPage() {
  const api = useApiClient();
  const { m } = useI18n(shortcutMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const { sort, conditions, go, setSort, isDefaultSort, clearAll, api: listParams } = useListUrl("abbreviation");
  const advanced: FilterField[] = [
    { key: "abbreviation", label: m.abbreviation, type: "text" },
    { key: "expansion", label: m.expansion, type: "text" },
    { key: "active", label: m.active, type: "boolean" },
  ];
  const query = listParams.replace(/^&/, "");
  const first = useApi<ShortcutPage>(`/api/narrative-shortcuts?r=${refresh}${listParams}`);
  // Pages after the first, read on request; a new filter, sort or save starts again from the first page.
  const [more, setMore] = useState<{ key: string; items: NarrativeShortcut[]; next: string | null } | null>(null);
  const pageKey = `${refresh}${listParams}`;
  const extra = more?.key === pageKey ? more : null;
  const rows = first.status === "ok" ? [...first.data.items, ...(extra?.items ?? [])] : [];
  const next = extra ? extra.next : first.status === "ok" ? first.data.next : null;
  const total = first.status === "ok" ? first.data.total : null;
  async function loadMore() {
    if (!next) return;
    const r = await api.get<ShortcutPage>(`/api/narrative-shortcuts?after=${encodeURIComponent(next)}${listParams}`);
    if (r.ok) setMore({ key: pageKey, items: [...(extra?.items ?? []), ...r.data.items], next: r.data.next });
  }
  const [editing, setEditing] = useState<Editing | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const message = (p: ApiProblem) => (m as Record<string, string>)[`code.${p.code}`] ?? p.message;

  async function save(s: Editing) {
    if (busy) return;
    setBusy(true);
    setBanner(null);
    const body = {
      version: s.version,
      abbreviation: s.abbreviation.trim(),
      expansion: s.expansion.trim(),
      active: s.active,
    };
    const r = s.id
      ? await api.put<NarrativeShortcut>(`/api/narrative-shortcuts/${s.id}`, body)
      : await api.post<NarrativeShortcut>("/api/narrative-shortcuts", body);
    setBusy(false);
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, message(p)])));
      setBanner({ kind: "error", text: r.status === 409 ? pm.conflict : r.problems.length ? pm.attention : r.message });
      return;
    }
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: m.saved });
    setRefresh((x) => x + 1);
  }

  const form = editing && (
    <form
      className="grid gap-3 rounded-lg border p-4 sm:grid-cols-4"
      noValidate
      data-tour="narrative-shortcut-form"
      aria-label={editing.id ? m.editShortcut : m.newShortcut}
      onSubmit={(e) => {
        e.preventDefault();
        void save(editing);
      }}
    >
      <Field
        id="shortcut-abbreviation"
        label={m.abbreviation}
        help={m.abbreviationHelp}
        required
        error={errors.abbreviation}
      >
        <Input
          value={editing.abbreviation}
          maxLength={50}
          autoFocus
          onChange={(e) => setEditing({ ...editing, abbreviation: e.target.value })}
        />
      </Field>
      <Field id="shortcut-expansion" label={m.expansion} required error={errors.expansion} className="sm:col-span-3">
        <Textarea
          rows={2}
          maxLength={4000}
          value={editing.expansion}
          onChange={(e) => setEditing({ ...editing, expansion: e.target.value })}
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

  return (
    <section className="flex flex-col gap-4" aria-labelledby="narrative-shortcuts-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="narrative-shortcuts-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
        <Button
          onClick={() => setEditing({ abbreviation: "", expansion: "", active: true })}
          data-tour="new-narrative-shortcut"
        >
          <Icon name="add" /> {m.newShortcut}
        </Button>
      </div>
      <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.text}
        </p>
      )}
      {form}
      <div className="flex flex-wrap items-start gap-2">
        <div className="flex-1">
          <FilterBar filters={[]} values={{}} onChange={go} advanced={{ fields: advanced, conditions }} />
        </div>
        <ExportButton list="narrative-shortcuts" query={query} count={total} />
      </div>
      {first.status === "error" && <ListError message={first.message} onClear={clearAll} />}
      <ResultCount count={total} />
      {first.status === "ok" && rows.length === 0 && !editing ? (
        conditions.length > 0 ? (
          <EmptyState icon="search_off" title={lm.noResults} />
        ) : (
          <EmptyState icon="short_text" title={m.empty} body={m.emptyBody} />
        )
      ) : (
        <div data-tour="narrative-shortcuts-list">
          <Table>
            <thead>
              <tr>
                <SortableTh
                  field="abbreviation"
                  label={m.abbreviation}
                  sort={sort}
                  onSort={setSort}
                  isDefault={isDefaultSort}
                />
                <Th>{m.expansion}</Th>
                <Th>{m.status}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {first.status !== "ok" ? (
                <SkeletonRows columns={4} />
              ) : (
                rows.map((s) => (
                  <tr key={s.id} className={s.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td className="font-semibold">{s.abbreviation}</Td>
                    <Td className="max-w-md truncate" title={s.expansion}>
                      {s.expansion}
                    </Td>
                    <Td>
                      <Badge tone={s.active ? "success" : "neutral"}>{s.active ? m.active : m.inactive}</Badge>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => setEditing({ ...s })}>
                            <Icon name="edit" size="sm" /> {m.edit}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => void save({ ...s, active: !s.active })}>
                            <Icon name={s.active ? "block" : "check_circle"} size="sm" />{" "}
                            {s.active ? m.deactivate : m.activate}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))
              )}
            </tbody>
          </Table>
          {next && (
            <div className="mt-2">
              <Button variant="outline" onClick={() => void loadMore()}>
                <Icon name="expand_more" /> {m.loadMore}
              </Button>
            </div>
          )}
        </div>
      )}
    </section>
  );
}
