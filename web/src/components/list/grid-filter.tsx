import { useEffect, useRef, useState } from "react";

import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import type { Condition, FilterField } from "./list-query";
import { listMessages } from "./messages";
import { AdvancedFilterPanel, type Join } from "./sort-filter";
import { useConditionText } from "./use-list-url";

/**
 * The filter of a grid inside a page (docs/specs/prebill-review-ux-v2.md §6 "Other grids": the Pre-bill navigator, Profissionais,
 * the Caso tab's Payors): "Filtrar" opens the advanced filter's conditions in a dialog, so it fits a narrow column too; the applied
 * conditions show as chips, each removed by its ✕, and "Limpar filtros" removes them all. Focus returns to the button.
 * `data-filter-labels` keeps the chips' words for an Export of the list (ExportButton).
 */
export function GridFilter({
  fields,
  conditions,
  onChange,
  tour,
  className,
  compact = false,
  join,
  extra,
  openRef,
}: {
  fields: FilterField[];
  conditions: Condition[];
  /** `join` is the E/OU the dialog chose, when the grid offers OU (`join` given). */
  onChange: (conditions: Condition[], join?: Join) => void;
  /** Offers E/OU in the dialog and names it on the chips' row; absent: every condition. */
  join?: Join;
  /** Shown after the chips (e.g. the saved filters' menu). */
  extra?: React.ReactNode;
  /** Opens the dialog from outside (a key such as `F`). */
  openRef?: React.MutableRefObject<(() => void) | null>;
  tour?: string;
  className?: string;
  /** A narrow column: smaller button and chips. */
  compact?: boolean;
}) {
  const { m, format } = useI18n(listMessages);
  const [open, setOpen] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  const conditionText = useConditionText(fields);
  const known = conditions.filter((c) => fields.some((f) => f.key === c.field));
  const refocus = () => requestAnimationFrame(() => button.current?.focus({ preventScroll: true }));
  const apply = (next: Condition[], nextJoin: Join | undefined = join) => {
    onChange(next, nextJoin);
    refocus();
  };
  useEffect(() => {
    if (!openRef) return;
    openRef.current = () => setOpen(true);
    return () => {
      openRef.current = null;
    };
  }, [openRef]);
  if (fields.length === 0) return null;
  return (
    <div
      className={cn("flex flex-wrap items-center gap-1.5", compact ? "text-[11px]" : "text-xs", className)}
      data-tour={tour}
      data-filter-labels={JSON.stringify(known.map((c) => conditionText.text(c)))}
    >
      <Button
        ref={button}
        type="button"
        variant="outline"
        size="sm"
        className={compact ? "h-6 px-2 text-[11px]" : undefined}
        aria-haspopup="dialog"
        onClick={() => setOpen(true)}
        data-testid="grid-filter"
      >
        <Icon name="filter_list" size="sm" />
        {known.length ? format(m.gridFilterCount, { count: known.length }) : m.gridFilter}
      </Button>
      {join === "or" && known.length > 1 && (
        <span className="text-muted-foreground" data-testid="grid-filter-any">
          {m.joinAny}:
        </span>
      )}
      {known.map((c, i) => {
        const label = conditionText.text(c);
        return (
          <span
            key={`${i}-${c.field}-${c.op}-${c.value}`}
            data-condition-chip={c.field}
            className="inline-flex max-w-full items-center gap-1 rounded-[var(--ds-radius-pill)] border border-primary px-2 py-0.5"
          >
            <span className="truncate" title={label}>
              {label}
            </span>
            <button
              type="button"
              aria-label={format(m.removeFilter, { name: label })}
              onClick={() => apply(known.filter((_, j) => j !== i))}
            >
              <Icon name="close" size="sm" />
            </button>
          </span>
        );
      })}
      {known.length > 1 && (
        <button
          type="button"
          className="inline-flex items-center gap-1 text-[var(--ds-foreground-brand)] hover:underline"
          onClick={() => apply([])}
        >
          <Icon name="delete_sweep" size="sm" /> {m.clearFilters}
        </button>
      )}
      {extra}
      <Dialog
        open={open}
        onOpenChange={(o) => {
          setOpen(o);
          if (!o) refocus();
        }}
        title={m.gridFilterTitle}
        description={m.gridFilterHint}
        closeLabel={m.close}
        className="max-w-3xl"
      >
        {open && (
          <AdvancedFilterPanel
            id="grid-filter-panel"
            fields={fields}
            conditions={known}
            join={join}
            onCancel={() => setOpen(false)}
            onApply={(next, nextJoin) => {
              setOpen(false);
              apply(next, join === undefined ? undefined : nextJoin);
            }}
          />
        )}
      </Dialog>
    </div>
  );
}
