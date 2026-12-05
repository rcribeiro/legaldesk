import type { ReactNode } from "react";
import { Popover } from "radix-ui";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";

/**
 * The Pre-bill header's *Editar total* (owner, 2026-12-05: "I couldn't tell why it was greyed out"). Available, it opens the dialog.
 * Unavailable, it stays focusable (`aria-disabled`, dimmed) and a click, Enter or Space opens a popover with the reason, so the
 * reason never depends on hovering; screen readers get it as the button's description. The header has no room for an inline note.
 */
export function EditTotalHeaderButton({
  why,
  onOpen,
  children,
}: {
  why: string | undefined;
  onOpen: () => void;
  children: ReactNode;
}) {
  if (!why)
    return (
      <Button variant="outline" size="sm" onClick={onOpen} data-testid="prebill-edit-total">
        {children}
      </Button>
    );
  return (
    <Popover.Root>
      <Popover.Trigger asChild>
        <Button
          variant="outline"
          size="sm"
          aria-disabled="true"
          aria-description={why}
          className="opacity-50"
          data-testid="prebill-edit-total"
        >
          {children}
          <Icon name="lock" size="sm" />
        </Button>
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content
          side="bottom"
          align="end"
          sideOffset={4}
          className="z-50 max-w-80 rounded-md border bg-popover p-3 text-xs text-popover-foreground shadow-[var(--ds-elevation-sm)]"
          data-testid="prebill-edit-total-why"
        >
          {why}
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}

/** The menu item's class when it carries an {@link EditTotalMenuLabel}: the item isn't dimmed as a whole, only its label. */
export const EDIT_TOTAL_ITEM = "items-start data-[disabled]:opacity-100";

/**
 * A row or section menu item's label for Edit Total: when it is unavailable, the reason is written under the label, so it reads
 * without hovering.
 * Only the label is dimmed, so the reason keeps its contrast (the item's `reason` still gives the tooltip and the screen-reader text, so this copy is hidden from them).
 */
export function EditTotalMenuLabel({ label, why }: { label: string; why: string | undefined }) {
  return (
    <span className="flex min-w-0 flex-col">
      <span className={why ? "opacity-50" : undefined}>{label}</span>
      {why && (
        <span
          aria-hidden="true"
          className="max-w-72 text-xs whitespace-normal text-muted-foreground"
          data-testid="edit-total-why"
        >
          {why}
        </span>
      )}
    </span>
  );
}
