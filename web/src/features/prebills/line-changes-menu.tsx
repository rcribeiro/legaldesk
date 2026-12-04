import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { PrebillLine } from "./api";
import { changeMessages } from "./change-messages";
import { editMessages } from "./edit-messages";
import { lineChanges, originalText, restoreFieldWhyNot, type OriginalFormats, type RestoreField } from "./line-changes";
import { whyNot, type EditContext } from "./line-edits";

/**
 * The edited mark of a line (docs/specs/prebill-review-ux-v2.md §8, §2.4): the yellow ● in the marks column opens what changed, each
 * field with its original ("Data — era 05/10/26") and a ↺ that puts that field back; the last item puts the whole line back (`O`). Every
 * item that can't act says why. Kept small so the detail panel (step 6) can show the same list.
 */
export function LineChangesMenu({
  line,
  formats,
  editing,
  busy,
  onRestore,
}: {
  line: PrebillLine;
  formats: OriginalFormats;
  /** The section's edit rules; null when the grid is read-only (Todos os casos). */
  editing: EditContext | null;
  busy: boolean;
  /** Puts these fields back (all of them when undefined). */
  onRestore: (fields?: RestoreField[]) => void;
}) {
  const { m: c, format } = useI18n(changeMessages);
  const { m: e } = useI18n(editMessages);
  const changes = lineChanges(line);
  const readOnly = e["why.not-reviewer"];
  const whole = editing ? whyNot("restore-original", [line], editing) : null;
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <button
          type="button"
          className="rounded-xs px-0.5 text-[var(--ds-foreground-warning)] hover:bg-warning-surface focus-visible:outline-2 focus-visible:outline-ring"
          title={c.open}
          aria-label={c.open}
          onMouseDown={(ev) => ev.stopPropagation()}
          data-testid="line-edited"
        >
          <span aria-hidden>●</span>
        </button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="max-w-96" data-testid="line-changes">
        <p className="px-2 py-1 text-xs font-semibold text-muted-foreground">{c.title}</p>
        {changes.map((change) => {
          const why = editing ? restoreFieldWhyNot(line, change, editing) : "not-reviewer";
          const reason =
            why === null
              ? undefined
              : why === "follows-fields"
                ? c["why.follows-fields"]
                : editing
                  ? e[`why.${why}`]
                  : readOnly;
          return (
            <DropdownMenuItem
              key={change.field}
              disabled={busy || why !== null}
              reason={reason}
              onSelect={() => change.restore && onRestore([change.restore])}
              title={why === null ? c.restoreFieldHint : reason}
              data-testid="line-change"
              data-field={change.field}
            >
              <Icon name={change.restore ? "undo" : "info"} size="sm" />
              <span className="min-w-0 truncate">
                {format(c.restoreField, {
                  field: c[`field.${change.field}`],
                  value: originalText(line, change.field, formats),
                })}
              </span>
            </DropdownMenuItem>
          );
        })}
        <DropdownMenuItem
          className="mt-1 border-t"
          disabled={busy || !editing || whole !== null}
          reason={!editing ? readOnly : whole ? e[`why.${whole}`] : undefined}
          onSelect={() => onRestore()}
          data-testid="line-change-all"
        >
          <Icon name="restart_alt" size="sm" />
          <span>{c.restoreLine}</span>
          <kbd className="ml-auto text-[10px] text-muted-foreground">O</kbd>
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
