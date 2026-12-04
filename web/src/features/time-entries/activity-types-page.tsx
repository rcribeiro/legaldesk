import { useState } from "react";
import { Link } from "react-router";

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
import { Checkbox, Field, InlineForm, InlineFormActions, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { ActivityType } from "./api";
import { timeEntryMessages } from "./messages";

/**
 * Activity types (Tenant Admin): a short list edited in place, like Categories. No delete, only deactivate: entries
 * that use a type keep it, and an inactive type can no longer be chosen for new time.
 */
export function ActivityTypesPage() {
  const api = useApiClient();
  const { m } = useI18n(timeEntryMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const { sort, conditions, go, setSort, isDefaultSort, clearAll, api: listParams } = useListUrl("name");
  const advanced: FilterField[] = [
    { key: "name", label: m.activityTypeName, type: "text" },
    { key: "active", label: m.active, type: "boolean" },
    { key: "zeroesBillableTime", label: m.zeroesBillableTime, type: "boolean" },
    { key: "protectedFromTotalEdit", label: m.protectedFromTotalEdit, type: "boolean" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const list = useApi<ActivityType[]>(`/api/activity-types?r=${refresh}${listParams}`);
  const [editing, setEditing] = useState<{
    id?: string;
    version?: number;
    name: string;
    defaultNarrative?: string | null;
    zeroesBillableTime?: boolean;
    protectedFromTotalEdit?: boolean;
  } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  async function save(
    type: {
      id?: string;
      version?: number;
      name: string;
      active: boolean;
      defaultNarrative?: string | null;
      zeroesBillableTime?: boolean;
      protectedFromTotalEdit?: boolean;
    },
    done: string,
  ) {
    setBusy(true);
    setBanner(null);
    const body = {
      version: type.version,
      name: type.name.trim(),
      active: type.active,
      // Always sent: a missing value would clear it.
      defaultNarrative: type.defaultNarrative?.trim() || null,
      zeroesBillableTime: type.zeroesBillableTime ?? false,
      protectedFromTotalEdit: type.protectedFromTotalEdit ?? false,
    };
    const result = type.id
      ? await api.put<ActivityType>(`/api/activity-types/${type.id}`, body)
      : await api.post<ActivityType>("/api/activity-types", body);
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, message, pm, onFields("name")),
      });
      return;
    }
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: done });
    setRefresh((r) => r + 1);
  }

  const form = editing && (
    <InlineForm
      className="rounded-lg border p-4"
      noValidate
      data-tour="activity-type-form"
      onSubmit={(e) => {
        e.preventDefault();
        if (!editing.name.trim()) return setErrors({ name: pm.required });
        const current = list.status === "ok" ? list.data.find((t) => t.id === editing.id) : undefined;
        void save({ ...editing, active: current?.active ?? true }, m.activityTypeSaved);
      }}
    >
      <Field
        id="activity-type-name"
        label={m.activityTypeName}
        required
        error={errors.name}
        className="min-w-64 flex-1"
      >
        <Input
          value={editing.name}
          maxLength={100}
          autoFocus
          onChange={(e) => setEditing({ ...editing, name: e.target.value })}
        />
      </Field>
      <Field
        id="activity-type-default-narrative"
        label={m.defaultNarrative}
        help={m.defaultNarrativeHelp}
        className="min-w-64 flex-[2]"
      >
        <Textarea
          rows={2}
          maxLength={4000}
          value={editing.defaultNarrative ?? ""}
          onChange={(e) => setEditing({ ...editing, defaultNarrative: e.target.value })}
        />
      </Field>
      <Field
        id="activity-type-zeroes"
        label={m.zeroesBillableTime}
        help={m.zeroesBillableTimeHelp}
        className="min-w-64"
      >
        <Checkbox
          checked={editing.zeroesBillableTime ?? false}
          onChange={(e) => setEditing({ ...editing, zeroesBillableTime: e.target.checked })}
        />
      </Field>
      <Field
        id="activity-type-protected"
        label={m.protectedFromTotalEdit}
        help={m.protectedFromTotalEditHelp}
        className="min-w-64"
      >
        <Checkbox
          checked={editing.protectedFromTotalEdit ?? false}
          onChange={(e) => setEditing({ ...editing, protectedFromTotalEdit: e.target.checked })}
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
            setErrors({});
          }}
        >
          {m.cancel}
        </Button>
      </InlineFormActions>
    </InlineForm>
  );

  return (
    <section className="flex flex-col gap-4" aria-labelledby="activity-types-heading">
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <Link to="/time-entries" className="text-xs text-muted-foreground hover:underline">
            ← {m.backToTimesheet}
          </Link>
          <h1 id="activity-types-heading" className="text-xl font-semibold">
            {m.activityTypes}
          </h1>
        </div>
        <Button onClick={() => setEditing({ name: "" })} data-tour="new-activity-type">
          <Icon name="add" /> {m.newActivityType}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.activityTypesIntro}</p>

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}
      {form}

      <FilterBar filters={[]} values={{}} onChange={go} advanced={{ fields: advanced, conditions }} />

      {list.status === "error" && <ListError message={list.message} problems={list.problems} onClear={clearAll} />}
      <ResultCount count={list.status === "ok" ? list.data.length : null} />
      {list.status === "ok" && list.data.length === 0 && !editing && conditions.length === 0 ? (
        <EmptyState
          icon="work_history"
          title={m.activityTypesEmptyTitle}
          body={m.activityTypesEmptyBody}
          action={
            <Button onClick={() => setEditing({ name: "" })}>
              <Icon name="add" /> {m.newActivityType}
            </Button>
          }
        />
      ) : list.status === "ok" && list.data.length === 0 && conditions.length > 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <Table>
          <thead>
            <tr>
              {th("name", m.activityTypeName)}
              {th("active", m.status)}
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status === "error" ? null : list.status !== "ok" ? (
              <SkeletonRows columns={3} />
            ) : (
              list.data.map((t) => (
                <tr key={t.id} className={t.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                  <Td className="font-semibold">
                    {t.name}{" "}
                    {t.zeroesBillableTime && (
                      <Badge tone="neutral" title={m.zeroesBillableTimeHelp}>
                        {m.zeroesBillableTimeBadge}
                      </Badge>
                    )}{" "}
                    {t.protectedFromTotalEdit && (
                      <Badge tone="neutral" title={m.protectedFromTotalEditHelp}>
                        {m.protectedFromTotalEditBadge}
                      </Badge>
                    )}
                  </Td>
                  <Td>
                    <Badge tone={t.active ? "success" : "neutral"}>{t.active ? m.active : m.inactive}</Badge>
                  </Td>
                  <Td className="text-right">
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem
                          onSelect={() =>
                            setEditing({
                              id: t.id,
                              version: t.version,
                              name: t.name,
                              defaultNarrative: t.defaultNarrative,
                              zeroesBillableTime: t.zeroesBillableTime,
                              protectedFromTotalEdit: t.protectedFromTotalEdit,
                            })
                          }
                        >
                          <Icon name="edit" size="sm" /> {m.edit}
                        </DropdownMenuItem>
                        <DropdownMenuItem
                          onSelect={() =>
                            void save(
                              { ...t, active: !t.active },
                              t.active ? m.activityTypeDeactivated : m.activityTypeActivated,
                            )
                          }
                        >
                          <Icon name={t.active ? "block" : "check_circle"} size="sm" />{" "}
                          {t.active ? m.deactivate : m.activate}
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
  );
}
