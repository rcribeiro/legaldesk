import { cloneElement, useId, type ReactElement } from "react";

import { Icon } from "./icon";

/**
 * An action that may be unavailable (docs/ux/reference-patterns.md, "Disabled actions explain why"): with a `reason` the control is
 * disabled, the reason shows next to it with a lock, as its tooltip and as its description for screen readers (a disabled button
 * can't take focus, so the reason is never only a tooltip). Without one, the control is rendered as it is.
 */
export function DisabledReason({
  reason,
  children,
  "data-tour": tour,
}: {
  reason: string | undefined;
  children: ReactElement<{ disabled?: boolean; "aria-describedby"?: string }>;
  "data-tour"?: string;
}) {
  const id = useId();
  if (!reason) return tour ? <span data-tour={tour}>{children}</span> : children;
  return (
    <span className="flex items-center gap-2" title={reason} data-tour={tour}>
      {cloneElement(children, { disabled: true, "aria-describedby": id })}
      <span id={id} className="flex max-w-72 items-center gap-1 text-xs text-muted-foreground">
        <Icon name="lock" size="sm" />
        <span>{reason}</span>
      </span>
    </span>
  );
}
