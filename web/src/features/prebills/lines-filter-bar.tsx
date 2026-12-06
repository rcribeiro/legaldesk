import { useCallback, useMemo, useState, type MutableRefObject } from "react";

import { useApiClient } from "@/api/http";
import { useResolvedOptions } from "@/components/list/async-options";

import { GridFilter } from "@/components/list/grid-filter";
import { parseCondition, type Condition } from "@/components/list/list-query";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { entryLabel, type ReferenceEntryPage } from "@/features/reference-lists/reference-lists";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { usePreferences } from "@/shell/preferences-context";

import type { useGridQuery } from "./grid-query";
import {
  APPROVAL_STATES,
  BUILT_IN_FILTERS,
  CHANGED_FIELDS,
  freeSlot,
  lineFields,
  MAX_SAVED_FILTERS,
  MAX_SAVED_LENGTH,
  NARRATIVE_FIELD,
  savedFilters,
  usesFacts,
  type ApprovalState,
  type ChangedField,
} from "./line-filter";
import { lineFilterMessages } from "./line-filter-messages";
import { useGet } from "./use-get";

/** A Professional as `/api/professionals` lists it, for the Timekeeper field. */
type Person = { id: string; initials: string; name: string; displayName: string | null };
const personLabel = (p: Person) => `${p.initials} · ${p.displayName || p.name}`;
const NO_OPTIONS: readonly { value: string; label: string }[] = [];

/**
 * The entries' filter bar (docs/specs/prebill-review-ux-v2.md §6, step 8b1), above the grid of a section or of Todos os casos: the
 * Situação quick choice, "Filtrar" (`F`) with its conditions joined by E or OU, the chips, and the saved filters (three built-in, the
 * User's own in their preferences, at most 20). Everything lives in the address (`lf`, `ljoin`), so a link shows the same entries.
 */
export function LinesFilterBar({
  query,
  amounts,
  categories,
  professionals,
  matters,
  lineFacts,
  openRef,
}: {
  query: ReturnType<typeof useGridQuery>;
  amounts: boolean;
  categories: readonly { id: string; code: string; name: string }[];
  professionals: readonly { id: string; initials: string; name: string }[];
  /** Todos os casos: the listed Matters (the "Caso" field); null in one section. */
  matters: readonly { id: string; label: string }[] | null;
  /** The Pre-bill's lines carry the entry's facts (step 8b2a); false on older Pre-bills, which say why they don't offer them. */
  lineFacts: boolean;
  openRef?: MutableRefObject<(() => void) | null>;
}) {
  const { m, format, locale } = useI18n(lineFilterMessages);
  const preferences = usePreferences();
  const [naming, setNaming] = useState(false);
  const [name, setName] = useState("");
  const api = useApiClient();
  // The entry's facts keep what was true when the time was worked: every Activity Type (inactive ones named so) and every
  // Professional (those who have left too, searched on the server; #331 review). Activity Types are a short list (≤ a few hundred).
  const types = useGet<{ id: string; name: string; active: boolean }[]>(lineFacts ? "/api/activity-types" : null);
  const activityTypes = useMemo(
    () =>
      types.status === "ok"
        ? types.data.map((a) => ({ id: a.id, name: a.active ? a.name : format(m.inactive, { name: a.name }) }))
        : [],
    [types, format, m.inactive],
  );
  // Escritório and Grupo jurídico (step 8b2b): the Tenant's Offices and Practice Groups, a short Reference List each (≤ 100 read).
  const officeList = useGet<ReferenceEntryPage>(
    lineFacts ? "/api/reference-lists/offices?pageSize=100&sort=name" : null,
  );
  const groupList = useGet<ReferenceEntryPage>(
    lineFacts ? "/api/reference-lists/practice-groups?pageSize=100&sort=name" : null,
  );
  const offices = useMemo(
    () =>
      officeList.status === "ok" ? officeList.data.items.map((o) => ({ id: o.id, name: entryLabel(o, locale) })) : [],
    [officeList, locale],
  );
  const practiceGroups = useMemo(
    () =>
      groupList.status === "ok" ? groupList.data.items.map((o) => ({ id: o.id, name: entryLabel(o, locale) })) : [],
    [groupList, locale],
  );
  const resolvePeople = useCallback(
    async (ids: string[]) => {
      const r = await api.get<{ items: Person[] }>(
        `/api/professionals?pageSize=100${ids.map((id) => `&ids=${encodeURIComponent(id)}`).join("")}`,
      );
      return r.ok ? r.data.items.map((p) => ({ value: p.id, label: personLabel(p) })) : [];
    },
    [api],
  );
  const searchPeople = useCallback(
    async (text: string) => {
      const r = await api.get<{ items: Person[] }>(`/api/professionals?pageSize=8&search=${encodeURIComponent(text)}`);
      return r.ok ? r.data.items.map((p) => ({ value: p.id, label: personLabel(p) })) : [];
    },
    [api],
  );
  const workedByChosen = useResolvedOptions(query.conditions, "workedBy", resolvePeople);
  const workedByOptions = workedByChosen.length > 0 ? workedByChosen : NO_OPTIONS; // stable while nothing is chosen
  const workedBy = useMemo(() => ({ options: workedByOptions, search: searchPeople }), [workedByOptions, searchPeople]);
  const fields = useMemo(
    () =>
      lineFields(
        {
          day: m.day,
          billedAs: m.billedAs,
          category: m.category,
          matter: m.matter,
          billableHours: m.billableHours,
          workedHours: m.workedHours,
          value: m.value,
          state: m.state,
          stateBillable: m.stateBillable,
          stateNonBillable: m.stateNonBillable,
          edited: m.edited,
          changedField: m.changedField,
          changed: Object.fromEntries(CHANGED_FIELDS.map((f) => [f, m[`changed.${f}`]])) as Record<
            ChangedField,
            string
          >,
          aboveWorked: m.aboveWorked,
          instruction: m.instruction,
          workedBy: m.workedBy,
          activityType: m.activityType,
          productiveHours: m.productiveHours,
          billingReviewed: m.billingReviewed,
          approval: m.approval,
          approvalStates: Object.fromEntries(APPROVAL_STATES.map((s) => [s, m[`approval.${s}`]])) as Record<
            ApprovalState,
            string
          >,
          narrative: m.narrative,
          office: m.office,
          practiceGroup: m.practiceGroup,
        },
        { amounts, categories, professionals, matters, lineFacts, activityTypes, workedBy, offices, practiceGroups },
      ),
    [m, amounts, categories, professionals, matters, lineFacts, activityTypes, workedBy, offices, practiceGroups],
  );
  /** Why a saved filter can't be used here: the entry's facts on an older Pre-bill, or Descrição over Todos os casos. */
  const savedWhy = (conditions: readonly string[]) =>
    !lineFacts && usesFacts(conditions)
      ? m.factsMissing
      : matters && conditions.some((c) => c.startsWith(`${NARRATIVE_FIELD}:`))
        ? m.narrativeNeedsSection
        : undefined;
  const saved = savedFilters(preferences.values);
  const slot = freeSlot(preferences.values);
  const state = query.conditions.find((c) => c.field === "state" && c.op === "in")?.value ?? "";
  const setState = (value: string) => {
    const others = query.conditions.filter((c) => c.field !== "state");
    query.setConditions(value ? [...others, { field: "state", op: "in", value }] : others, query.join);
  };
  const apply = (conditions: readonly string[], join: "and" | "or") =>
    query.setConditions(
      conditions.map(parseCondition).filter((c): c is Condition => c !== null),
      join,
    );
  const current = query.conditions.map((c) => `${c.field}:${c.op}:${c.value}`);
  const save = () => {
    const value = JSON.stringify({ name: name.trim(), conditions: current, join: query.join });
    if (!slot || !name.trim() || value.length > MAX_SAVED_LENGTH) return;
    preferences.set(slot, value);
    setNaming(false);
    setName("");
  };
  const saveWhy =
    current.length === 0
      ? m.saveWhyEmpty
      : !slot
        ? format(m.saveWhyFull, { n: String(MAX_SAVED_FILTERS) })
        : // the name (≤ 60 characters, ≤ 120 once escaped) still has to fit, so saving never fails silently
          JSON.stringify({ name: "", conditions: current, join: query.join }).length > MAX_SAVED_LENGTH - 130
          ? m.saveWhyLong
          : undefined;

  return (
    <div className="flex shrink-0 flex-wrap items-center gap-2 text-xs" data-tour="lines-filter">
      <div role="radiogroup" aria-label={m.stateQuick} className="flex items-center gap-0.5 rounded-sm bg-muted p-0.5">
        {(["", "Billable", "NonBillable"] as const).map((v) => (
          <button
            key={v || "all"}
            type="button"
            role="radio"
            aria-checked={state === v}
            onClick={() => setState(v)}
            className={cn(
              "rounded-sm px-2 py-0.5",
              state === v ? "bg-background font-semibold shadow-xs" : "text-muted-foreground hover:bg-background/60",
            )}
            data-testid={`lines-state-${v || "all"}`}
          >
            {v === "" ? m.stateAll : v === "Billable" ? m.stateBillable : m.stateNonBillable}
          </button>
        ))}
      </div>
      <GridFilter
        fields={fields}
        conditions={query.conditions}
        join={query.join}
        onChange={(conditions, join) => query.setConditions(conditions, join)}
        openRef={openRef}
        extra={
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button type="button" variant="ghost" size="sm" data-testid="lines-saved-filters" data-tour="lines-saved">
                <Icon name="bookmarks" size="sm" /> {m.saved}
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="start" className="max-w-80">
              <p className="px-2 py-1 text-xs font-semibold text-muted-foreground">{m.builtIn}</p>
              {BUILT_IN_FILTERS.map((f) => (
                <DropdownMenuItem
                  key={f.id}
                  disabled={f.facts && !lineFacts}
                  reason={f.facts && !lineFacts ? m.factsMissing : undefined}
                  onSelect={() => apply(f.conditions, f.join)}
                  data-testid="lines-built-in"
                >
                  {m[`builtIn.${f.id}`]}
                </DropdownMenuItem>
              ))}
              <p className="px-2 py-1 text-xs font-semibold text-muted-foreground">{m.mine}</p>
              {saved.length === 0 && <p className="px-2 py-1 text-xs text-muted-foreground">{m.mineEmpty}</p>}
              {saved.map(({ slot: at, filter }) => (
                <div key={at} className="flex items-center">
                  <DropdownMenuItem
                    className="flex-1"
                    disabled={savedWhy(filter.conditions) !== undefined}
                    reason={savedWhy(filter.conditions)}
                    onSelect={() => apply(filter.conditions, filter.join)}
                    data-testid="lines-saved-filter"
                  >
                    {filter.name}
                  </DropdownMenuItem>
                  <DropdownMenuItem
                    onSelect={() => preferences.set(at, null)}
                    title={format(m.remove, { name: filter.name })}
                    aria-label={format(m.remove, { name: filter.name })}
                  >
                    <Icon name="delete" size="sm" />
                  </DropdownMenuItem>
                </div>
              ))}
              <DropdownMenuItem
                disabled={!!saveWhy}
                reason={saveWhy}
                onSelect={() => setNaming(true)}
                data-testid="lines-save-filter"
              >
                <Icon name="bookmark_add" size="sm" /> {m.saveAs}
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        }
      />
      {!lineFacts && (
        <span className="flex items-center gap-1 text-muted-foreground" data-testid="lines-facts-missing">
          <Icon name="info" size="sm" />
          {m.factsMissing}
        </span>
      )}
      {matters && (
        <span className="flex items-center gap-1 text-muted-foreground" data-testid="lines-narrative-section">
          <Icon name="info" size="sm" />
          {m.narrativeNeedsSection}
        </span>
      )}
      {!matters &&
        query.join === "or" &&
        query.conditions.length > 1 &&
        query.conditions.some((c) => c.field === NARRATIVE_FIELD) && (
          <span role="status" className="flex items-center gap-1 text-destructive" data-testid="lines-narrative-or">
            <Icon name="error" size="sm" />
            {m.narrativeNeedsAnd}
          </span>
        )}
      <Dialog
        open={naming}
        onOpenChange={setNaming}
        title={m.saveTitle}
        description={m.saveHint}
        closeLabel={m.cancel}
        className="max-w-md"
      >
        <form
          className="flex flex-col gap-3"
          onSubmit={(e) => {
            e.preventDefault();
            save();
          }}
        >
          <label className="flex flex-col gap-1 text-sm">
            {m.saveName}
            <Input
              value={name}
              maxLength={60}
              onChange={(e) => setName(e.target.value)}
              autoFocus
              data-testid="lines-save-name"
            />
          </label>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="ghost" onClick={() => setNaming(false)}>
              {m.cancel}
            </Button>
            <Button type="submit" disabled={!name.trim()}>
              {m.saveConfirm}
            </Button>
          </div>
        </form>
      </Dialog>
    </div>
  );
}
