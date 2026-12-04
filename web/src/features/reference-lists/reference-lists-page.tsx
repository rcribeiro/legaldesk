import { useState } from "react";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import {
  EmptyState,
  FilterBar,
  ListError,
  KeysetPager,
  KeysetRestartNotice,
  ResultCount,
  RowActionsTrigger,
  SkeletonRows,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useCursorRecovery, useKeysetUrl, useListUrl } from "@/components/list/use-list-url";
import { PlaceFields, type Place } from "@/components/address/place-fields";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { useApi } from "@/useApi";

import type { PickerOption } from "@/components/record-picker";

import { referenceListMessages } from "./messages";
import { ReferencePicker } from "./reference-picker";
import {
  entryName,
  isReferenceList,
  REFERENCE_LISTS,
  type ReferenceEntry,
  type ReferenceEntryPage,
  type ReferenceListSlug,
} from "./reference-lists";

type Editing = {
  id?: string;
  version?: number;
  code: string;
  name: string;
  nameEn: string;
  nameEs: string;
  active: boolean;
  practiceAreaId: string;
  /** The chosen Practice Area as the picker shows it (sub-areas only). */
  practiceArea: PickerOption | null;
  /** Offices only: where the office is (ADR-0054). */
  place: Place;
};

/** An Office's place as the dialog edits it. */
const placeOf = (entry?: ReferenceEntry): Place => ({
  country: entry?.countryCode ?? "BR",
  state: entry?.uf ?? null,
  city: entry?.municipalityName ?? null,
  municipalityCode: entry?.municipalityCode ?? null,
});

const LABEL: Record<
  ReferenceListSlug,
  "offices" | "practiceAreas" | "practiceSubareas" | "practiceGroups" | "clientGroups"
> = {
  offices: "offices",
  "practice-areas": "practiceAreas",
  "practice-subareas": "practiceSubareas",
  "practice-groups": "practiceGroups",
  "client-groups": "clientGroups",
};

/**
 * Reference Lists (Administração › Tabelas de apoio, docs/specs/pilot-fields.md §1): one tab per list, edited in a dialog.
 * Everyone reads; Users with `configuration.manage` change them. No delete, only deactivate (docs/ux/reference-patterns.md).
 */
export function ReferenceListsPage() {
  const api = useApiClient();
  const { can } = useAccess();
  const canEdit = can("configuration.manage");
  const { m, locale } = useI18n(referenceListMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const { params, sort, conditions, go, setSort, isDefaultSort, clearAll, api: listParams } = useListUrl("name");
  const raw = params.get("list");
  const list: ReferenceListSlug = isReferenceList(raw) ? raw : "offices";
  const search = params.get("search") ?? "";
  const active = params.get("active") ?? "";
  const areaFilter = params.get("practiceAreaId") ?? "";
  const keyset = useKeysetUrl();
  const pageSize = Number(params.get("pageSize") ?? "25") || 25;
  const [refresh, setRefresh] = useState(0);
  const query = new URLSearchParams({ pageSize: String(pageSize), r: String(refresh) });
  if (keyset.after) query.set("after", keyset.after);
  // A later page counts again when its first page's total isn't known (a link) or an edit changed it (refresh).
  if (keyset.after && (keyset.needsCount || refresh > 0)) query.set("count", "true");
  if (search) query.set("search", search);
  if (active) query.set("active", active);
  if (list === "practice-subareas" && areaFilter) query.set("practiceAreaId", areaFilter);
  const entries = useApi<ReferenceEntryPage>(`/api/reference-lists/${list}?${query.toString()}${listParams}`);
  // The API counts on the first page only: the next pages keep its total (ADR-0048).
  const total = entries.status === "ok" ? keyset.withSummary(entries.data).total : null;
  const recovery = useCursorRecovery(entries, keyset);
  // The areas, for the sub-areas' filter, column and dialog (a short list).
  const areas = useApi<ReferenceEntryPage>(
    list === "practice-subareas" ? "/api/reference-lists/practice-areas?pageSize=100" : null,
  );
  const [editing, setEditing] = useState<Editing | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "name", label: m.name, type: "text" },
    { key: "nameEn", label: m.nameEn, type: "text" },
    { key: "nameEs", label: m.nameEs, type: "text" },
    { key: "active", label: m.active, type: "boolean" },
    ...(list === "offices"
      ? ([
          { key: "countryCode", label: m.countryCode, type: "code" },
          { key: "municipalityCode", label: m.municipalityCode, type: "code" },
        ] satisfies FilterField[])
      : []),
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const message = (p: ApiProblem) =>
    p.code === "duplicate-code"
      ? m.duplicateCode
      : p.code === "duplicate-name"
        ? m.duplicateName
        : p.code in pm
          ? pm[p.code as keyof typeof pm]
          : p.message;

  const blank: Editing = {
    code: "",
    name: "",
    nameEn: "",
    nameEs: "",
    active: true,
    practiceAreaId: areaFilter,
    practiceArea: null,
    place: placeOf(),
  };
  const open = (entry?: ReferenceEntry) => {
    setErrors({});
    setBanner(null);
    setEditing(
      entry
        ? {
            id: entry.id,
            version: entry.version,
            code: entry.code ?? "",
            name: entry.name,
            nameEn: entry.nameEn ?? "",
            nameEs: entry.nameEs ?? "",
            active: entry.active,
            practiceAreaId: entry.practiceAreaId ?? "",
            practiceArea: entry.practiceArea
              ? { id: entry.practiceAreaId ?? "", label: entryName(entry.practiceArea, locale) }
              : null,
            place: placeOf(entry),
          }
        : blank,
    );
  };

  async function save(entry: Editing, done: string) {
    setBusy(true);
    setBanner(null);
    const body = {
      version: entry.version,
      code: entry.code,
      name: entry.name,
      nameEn: entry.nameEn,
      nameEs: entry.nameEs,
      active: entry.active,
      practiceAreaId: entry.practiceAreaId || null,
      // An Office's place; activating or deactivating sends it unchanged.
      ...(list === "offices"
        ? { countryCode: entry.place.country || "BR", municipalityCode: entry.place.municipalityCode || null }
        : {}),
    };
    const result = entry.id
      ? await api.put<ReferenceEntry>(`/api/reference-lists/${list}/${entry.id}`, body)
      : await api.post<ReferenceEntry>(`/api/reference-lists/${list}`, body);
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      const text = failureText(result, message, pm, onFields("code", "name", "nameEn", "nameEs", "practiceAreaId"));
      // In the dialog, the fields say what is wrong; a row action (deactivate) reports on the page.
      setBanner({ kind: "error", text });
      return;
    }
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: done });
    setRefresh((r) => r + 1);
  }

  const tabs = (
    <div role="tablist" aria-label={m.title} className="flex flex-wrap gap-1 border-b" data-tour="reference-list-tabs">
      {REFERENCE_LISTS.map((slug) => (
        <button
          key={slug}
          type="button"
          role="tab"
          aria-selected={slug === list}
          onClick={() => {
            setBanner(null);
            go({ list: slug, page: "", search: "", active: "", practiceAreaId: "", sort: "" }, []);
          }}
          className={cn(
            "-mb-px border-b-[3px] px-3 py-2 text-sm hover:bg-muted",
            slug === list ? "border-primary font-semibold text-foreground" : "border-transparent text-muted-foreground",
          )}
        >
          {m[LABEL[slug]]}
        </button>
      ))}
    </div>
  );

  const dialog = editing && (
    <Dialog
      open
      onOpenChange={(o) => !o && setEditing(null)}
      title={editing.id ? `${m.editEntry} · ${m[LABEL[list]]}` : `${m.newEntry} · ${m[LABEL[list]]}`}
      closeLabel={m.close}
      tour="reference-entry-form"
      footer={
        <>
          <Button type="button" variant="ghost" onClick={() => setEditing(null)}>
            {m.cancel}
          </Button>
          <Button type="submit" form="reference-entry-form" disabled={busy}>
            <Icon name="save" /> {m.save}
          </Button>
        </>
      }
    >
      <form
        id="reference-entry-form"
        className="flex flex-col gap-3"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          void save(editing, m.saved);
        }}
      >
        {banner?.kind === "error" && (
          <p role="alert" className="text-sm text-destructive">
            {banner.text}
          </p>
        )}
        {list === "practice-subareas" && (
          <Field
            id="entry-area"
            label={m.practiceArea}
            required
            help={m.practiceAreaHelp}
            error={errors.practiceAreaId}
          >
            <ReferencePicker
              list="practice-areas"
              readOnly={!!editing.id}
              value={editing.practiceArea}
              onPick={(o) => setEditing({ ...editing, practiceAreaId: o?.id ?? "", practiceArea: o })}
            />
          </Field>
        )}
        <Field id="entry-code" label={m.code} help={m.codeHelp} error={errors.code} className="w-40">
          <Input
            value={editing.code}
            maxLength={50}
            onChange={(e) => setEditing({ ...editing, code: e.target.value })}
          />
        </Field>
        <Field id="entry-name" label={m.name} required help={m.nameHelp} error={errors.name}>
          <Input
            value={editing.name}
            maxLength={100}
            autoFocus
            onChange={(e) => setEditing({ ...editing, name: e.target.value })}
          />
        </Field>
        <Field id="entry-name-en" label={m.nameEn} help={m.translationHelp} error={errors.nameEn}>
          <Input
            value={editing.nameEn}
            maxLength={100}
            onChange={(e) => setEditing({ ...editing, nameEn: e.target.value })}
          />
        </Field>
        <Field id="entry-name-es" label={m.nameEs} help={m.translationHelp} error={errors.nameEs}>
          <Input
            value={editing.nameEs}
            maxLength={100}
            onChange={(e) => setEditing({ ...editing, nameEs: e.target.value })}
          />
        </Field>
        {list === "offices" && (
          <fieldset className="flex flex-col gap-3" data-tour="office-location">
            <legend className="text-sm font-semibold">{m.location}</legend>
            <p className="text-xs text-muted-foreground">{m.locationHelp}</p>
            <PlaceFields
              idPrefix="office"
              value={editing.place}
              onChange={(change) => setEditing({ ...editing, place: { ...editing.place, ...change } })}
              errors={{
                ...(errors.countryCode ? { "office.country": errors.countryCode } : {}),
                ...(errors.municipalityCode ? { "office.municipalityCode": errors.municipalityCode } : {}),
              }}
              errorPrefix="office"
              municipalityRequired={false}
              foreignFields={false}
            />
          </fieldset>
        )}
      </form>
    </Dialog>
  );

  const rows = entries.status === "ok" ? entries.data.items : [];
  const empty = entries.status === "ok" && rows.length === 0;
  const filtered = !!search || !!active || !!areaFilter || conditions.length > 0;
  const columns = list === "practice-subareas" || list === "offices" ? 6 : 5;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="reference-lists-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="reference-lists-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
        <ExportButton list="reference-lists" query={`list=${list}&${query.toString()}${listParams}`} count={total} />
        {canEdit ? (
          <Button onClick={() => open()} data-tour="new-reference-entry">
            <Icon name="add" /> {m.newEntry}
          </Button>
        ) : (
          <Button disabled title={m.readOnly} data-tour="new-reference-entry">
            <Icon name="add" /> {m.newEntry}
          </Button>
        )}
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {tabs}
      <p className="text-xs text-muted-foreground">{m.inactiveHint}</p>
      {!canEdit && <p className="text-xs text-muted-foreground">{m.readOnly}</p>}

      {banner && !editing && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {dialog}

      <FilterBar
        search={search}
        placeholder={m.searchPlaceholder}
        tour="reference-list-filters"
        filters={[
          {
            key: "active",
            label: m.status,
            options: [
              { value: "true", label: m.active },
              { value: "false", label: m.inactive },
            ],
          },
          ...(list === "practice-subareas" && areas.status === "ok"
            ? [
                {
                  key: "practiceAreaId",
                  label: m.practiceArea,
                  options: areas.data.items.map((a) => ({ value: a.id, label: entryName(a, locale) })),
                },
              ]
            : []),
        ]}
        values={{ search, active, practiceAreaId: areaFilter }}
        onChange={(changes, next) => go({ ...changes, page: "" }, next)}
        advanced={{ fields: advanced, conditions }}
      />

      <KeysetRestartNotice show={recovery.restarted} />
      {entries.status === "error" && !recovery.invalid && (
        <ListError message={entries.message} problems={entries.problems} onClear={clearAll} />
      )}
      <ResultCount count={total} />
      {empty && !filtered ? (
        <EmptyState
          icon="list_alt"
          title={m.emptyTitle}
          body={m.emptyBody}
          action={
            canEdit ? (
              <Button onClick={() => open()}>
                <Icon name="add" /> {m.newEntry}
              </Button>
            ) : undefined
          }
        />
      ) : empty ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <Table>
          <thead>
            <tr>
              {th("code", m.code)}
              {th("name", m.name)}
              {list === "practice-subareas" && <Th>{m.practiceArea}</Th>}
              {list === "offices" && <Th>{m.municipality}</Th>}
              {th(locale === "es" ? "nameEs" : "nameEn", locale === "es" ? m.nameEs : m.nameEn)}
              {th("active", m.status)}
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {entries.status === "error" ? null : entries.status !== "ok" ? (
              <SkeletonRows columns={columns} />
            ) : (
              rows.map((e) => (
                <tr key={e.id} className="hover:bg-muted">
                  <Td className="font-semibold">{e.code}</Td>
                  <Td>{e.name}</Td>
                  {list === "practice-subareas" && <Td>{e.practiceArea ? entryName(e.practiceArea, locale) : ""}</Td>}
                  {list === "offices" && (
                    <Td className={e.municipalityName ? undefined : "text-muted-foreground"}>
                      {e.municipalityName
                        ? `${e.municipalityName}/${e.uf ?? ""}`
                        : e.countryCode && e.countryCode !== "BR"
                          ? e.countryCode
                          : m.noMunicipality}
                    </Td>
                  )}
                  <Td className="text-muted-foreground">{locale === "es" ? e.nameEs : e.nameEn}</Td>
                  <Td>
                    <Badge tone={e.active ? "success" : "neutral"}>{e.active ? m.active : m.inactive}</Badge>
                  </Td>
                  <Td className="text-right">
                    {canEdit && (
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => open(e)}>
                            <Icon name="edit" size="sm" /> {m.editEntry}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            onSelect={() =>
                              void save(
                                {
                                  id: e.id,
                                  version: e.version,
                                  code: e.code ?? "",
                                  name: e.name,
                                  nameEn: e.nameEn ?? "",
                                  nameEs: e.nameEs ?? "",
                                  active: !e.active,
                                  practiceAreaId: e.practiceAreaId ?? "",
                                  practiceArea: null,
                                  place: placeOf(e),
                                },
                                e.active ? m.deactivated : m.activated,
                              )
                            }
                          >
                            <Icon name={e.active ? "block" : "check_circle"} size="sm" />{" "}
                            {e.active ? m.deactivate : m.activate}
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
      )}
      {entries.status === "ok" && (entries.data.items.length > 0 || keyset.hasPrevious) && (
        <KeysetPager
          from={keyset.from}
          shown={entries.data.items.length}
          total={total}
          hasPrevious={keyset.hasPrevious}
          hasNext={entries.data.next !== null}
          onPrevious={() => keyset.previous(pageSize)}
          onNext={() => {
            if (entries.data.next) keyset.next(entries.data.next, entries.data.items.length, { total });
          }}
          label={lm.pages}
          pageSize={pageSize}
          onPageSize={(size) => go({ pageSize: String(size), page: "" })}
        />
      )}
    </section>
  );
}
