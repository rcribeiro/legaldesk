import type { ReactNode } from "react";

import { cn } from "@/lib/utils";

import { Icon } from "./icon";

/**
 * A quiet, lasting notice about the page (docs/ux/reference-patterns.md): what the User's Profile hides or limits here, said once
 * in a subtle banner under the title, never as loose small text. Not for the outcome of an act (that is `Banner`) nor for why one
 * button is disabled (that goes next to the button, `aria-describedby`).
 */
export function Notice({
  icon = "info",
  children,
  className,
  "data-testid": testId,
}: {
  icon?: string;
  children: ReactNode;
  className?: string;
  "data-testid"?: string;
}) {
  return (
    <p
      role="note"
      className={cn(
        "flex items-start gap-2 rounded-md border bg-muted px-3 py-1.5 text-sm text-foreground print:hidden",
        className,
      )}
      data-testid={testId}
    >
      <Icon name={icon} className="mt-px text-muted-foreground" />
      <span className="min-w-0">{children}</span>
    </p>
  );
}
