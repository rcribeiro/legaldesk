import { useState } from "react";

import { failureText, onFields } from "@/api/failure-text";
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
import { SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { formatDuration, parseDuration } from "@/features/time-entries/duration";
import { useApi } from "@/useApi";

import { professionalMessages } from "./messages";

type Category = {
  id: string;
  code: string;
  name: string;
  active: boolean;
  /** Daily Hour Limit in minutes (ADR-0044); null when only the 24-hour day applies. */
  dailyLimitMinutes: number | null;
  version: number;
  professionals: number;
};

type Editing = { id?: string; version?: number; code: string; name: string; limit: string };

/**
 * Categories of Professionals (Tenant Admin, docs/specs/professionals.md): a short list edited in place. No delete, only
 * deactivate (docs/ux/reference-patterns.md): periods that use a Category keep it.
 */
export function CategoriesPage() {
  const api = useApiClient();
  const { m } = useI18n(professionalMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const { sort, conditions, go, setSort, isDefaultSort, clearAll, api: listParams } = useListUrl("name,code");
  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "name", label: m.categoryName, type: "text" },
    { key: "active", label: m.active, type: "boolean" },
    { key: "professionals", label: m.activeProfessionals, type: "number" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const list = useApi<Category[]>(`/api/professional-categories?r=${refresh}${listParams}`);
  const [editing, setEditing] = useState<Editing | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  async function save(category: {
    id?: string;
    version?: number;
    code: string;
    name: string;
    active: boolean;
    dailyLimitMinutes: number | null;
  }) {
    setBusy(true);
    setBanner(null);
    const body = {
      version: category.version,
      code: category.code,
      name: category.name,
      active: category.active,
      dailyLimitMinutes: category.dailyLimitMinutes,
    };
    const result = category.id
      ? await api.put<Category>(`/api/professional-categories/${category.id}`, body)
      : await api.post<Category>("/api/professional-categories", body);
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, message, pm, onFields("code", "name", "dailyLimitMinutes")),
      });
      return;
    }
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: m.categorySaved });
    setRefresh((r) => r + 1);
  }

  const form = editing && (
    <form
      className="flex flex-wrap items-end gap-2 rounded-lg border p-4"
      noValidate
      data-tour="category-form"
      onSubmit={(e) => {
        e.preventDefault();
        const current = list.status === "ok" ? list.data.find((c) => c.id === editing.id) : undefined;
        const limit = editing.limit.trim() ? parseDuration(editing.limit) : null;
        if (editing.limit.trim() && (limit === null || limit > 24 * 60)) {
          setErrors({ dailyLimitMinutes: pm["invalid-daily-limit"] });
          setBanner({ kind: "error", text: pm.attention });
          return;
        }
        void save({ ...editing, active: current?.active ?? true, dailyLimitMinutes: limit });
      }}
    >
      <Field id="category-code" label={m.code} required error={errors.code} className="w-32">
        <Input
          value={editing.code}
          maxLength={10}
          autoFocus
          onChange={(e) => setEditing({ ...editing, code: e.target.value })}
        />
      </Field>
      <Field id="category-name" label={m.categoryName} required error={errors.name} className="min-w-64 flex-1">
        <Input
          value={editing.name}
          maxLength={100}
          onChange={(e) => setEditing({ ...editing, name: e.target.value })}
        />
      </Field>
      <Field
        id="category-daily-limit"
        label={m.dailyHourLimit}
        help={m.dailyHourLimitHelp}
        error={errors.dailyLimitMinutes}
        className="w-56"
      >
        <Input
          inputMode="decimal"
          autoComplete="off"
          placeholder="6:00"
          value={editing.limit}
          onChange={(e) => setEditing({ ...editing, limit: e.target.value })}
        />
      </Field>
      <Button type="submit" disabled={busy}>
        <Icon name="save" /> {m.save}
      </Button>
      <Button type="button" variant="ghost" onClick={() => setEditing(null)}>
        {m.cancel}
      </Button>
    </form>
  );

  return (
    <section className="flex flex-col gap-4" aria-labelledby="categories-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="categories-heading" className="mr-auto text-xl font-semibold">
          {m.categories}
        </h1>
        <Button onClick={() => setEditing({ code: "", name: "", limit: "" })} data-tour="new-category">
          <Icon name="add" /> {m.newCategory}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.categoriesIntro}</p>
      <p className="text-xs text-muted-foreground">{m.inactiveCategoryHint}</p>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {form}

      <FilterBar filters={[]} values={{}} onChange={go} advanced={{ fields: advanced, conditions }} />

      {list.status === "error" && <ListError message={list.message} problems={list.problems} onClear={clearAll} />}
      <ResultCount count={list.status === "ok" ? list.data.length : null} />
      {list.status === "ok" && list.data.length === 0 && !editing && conditions.length === 0 ? (
        <EmptyState
          icon="category"
          title={m.categoriesEmptyTitle}
          body={m.categoriesEmptyBody}
          action={
            <Button onClick={() => setEditing({ code: "", name: "", limit: "" })}>
              <Icon name="add" /> {m.newCategory}
            </Button>
          }
        />
      ) : list.status === "ok" && list.data.length === 0 && conditions.length > 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <Table>
          <thead>
            <tr>
              {th("code", m.code)}
              {th("name", m.categoryName)}
              {th("active", m.status)}
              <Th>{m.dailyHourLimit}</Th>
              {th("professionals", m.activeProfessionals)}
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok"
              ? list.status === "loading" && <SkeletonRows columns={6} />
              : list.data.map((c) => (
                  <tr key={c.id} className="hover:bg-muted">
                    <Td className="font-semibold">{c.code}</Td>
                    <Td>{c.name}</Td>
                    <Td>
                      <Badge tone={c.active ? "success" : "neutral"}>{c.active ? m.active : m.inactive}</Badge>
                    </Td>
                    <Td className="tabular-nums">
                      {c.dailyLimitMinutes ? formatDuration(c.dailyLimitMinutes) : m.noDailyHourLimit}
                    </Td>
                    <Td className="tabular-nums">{c.professionals}</Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem
                            onSelect={() =>
                              setEditing({
                                id: c.id,
                                version: c.version,
                                code: c.code,
                                name: c.name,
                                limit: c.dailyLimitMinutes ? formatDuration(c.dailyLimitMinutes) : "",
                              })
                            }
                          >
                            <Icon name="edit" size="sm" /> {m.editCategory}
                          </DropdownMenuItem>
                          <DropdownMenuItem onSelect={() => void save({ ...c, active: !c.active })}>
                            <Icon name={c.active ? "block" : "check_circle"} size="sm" />{" "}
                            {c.active ? m.deactivateCategory : m.activateCategory}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))}
          </tbody>
        </Table>
      )}
    </section>
  );
}
