import { useRef, useState } from "react";

import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import type { Condition, FilterField } from "./list-query";
import { listMessages } from "./messages";
import { AdvancedFilterPanel } from "./sort-filter";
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
}: {
  fields: FilterField[];
  conditions: Condition[];
  onChange: (conditions: Condition[]) => void;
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
  const apply = (next: Condition[]) => {
    onChange(next);
    refocus();
  };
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
            onCancel={() => setOpen(false)}
            onApply={(next) => {
              setOpen(false);
              apply(next);
            }}
          />
        )}
      </Dialog>
    </div>
  );
}
