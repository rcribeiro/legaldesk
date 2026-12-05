import { useMemo, useState, type MutableRefObject } from "react";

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
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { usePreferences } from "@/shell/preferences-context";

import type { useGridQuery } from "./grid-query";
import {
  BUILT_IN_FILTERS,
  CHANGED_FIELDS,
  freeSlot,
  lineFields,
  MAX_SAVED_FILTERS,
  MAX_SAVED_LENGTH,
  savedFilters,
  type ChangedField,
} from "./line-filter";
import { lineFilterMessages } from "./line-filter-messages";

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
  openRef,
}: {
  query: ReturnType<typeof useGridQuery>;
  amounts: boolean;
  categories: readonly { id: string; code: string; name: string }[];
  professionals: readonly { id: string; initials: string; name: string }[];
  /** Todos os casos: the listed Matters (the "Caso" field); null in one section. */
  matters: readonly { id: string; label: string }[] | null;
  openRef?: MutableRefObject<(() => void) | null>;
}) {
  const { m, format } = useI18n(lineFilterMessages);
  const preferences = usePreferences();
  const [naming, setNaming] = useState(false);
  const [name, setName] = useState("");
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
        },
        { amounts, categories, professionals, matters },
      ),
    [m, amounts, categories, professionals, matters],
  );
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
                <DropdownMenuItem key={f.id} onSelect={() => apply(f.conditions, f.join)} data-testid="lines-built-in">
                  {m[`builtIn.${f.id}`]}
                </DropdownMenuItem>
              ))}
              <p className="px-2 py-1 text-xs font-semibold text-muted-foreground">{m.mine}</p>
              {saved.length === 0 && <p className="px-2 py-1 text-xs text-muted-foreground">{m.mineEmpty}</p>}
              {saved.map(({ slot: at, filter }) => (
                <div key={at} className="flex items-center">
                  <DropdownMenuItem
                    className="flex-1"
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
