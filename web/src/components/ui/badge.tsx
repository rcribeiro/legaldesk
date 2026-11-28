import * as React from "react";

import { cn } from "@/lib/utils";

const tones = {
  success: "bg-[var(--ds-background-success-emphasis)] text-[var(--ds-foreground-success)]",
  neutral: "bg-muted text-muted-foreground",
  warning: "bg-[var(--ds-background-warning-emphasis)] text-[var(--ds-foreground-warning)]",
  danger: "bg-[var(--ds-background-danger-emphasis)] text-[var(--ds-foreground-danger)]",
} as const;

/** Status pill (DS semantic colours), e.g. Open = success, Closed = neutral. */
function Badge({
  tone = "neutral",
  className,
  ...props
}: React.ComponentProps<"span"> & { tone?: keyof typeof tones }) {
  return (
    <span
      className={cn(
        "inline-flex items-center rounded-[var(--ds-radius-pill)] px-2 py-0.5 text-xs font-semibold",
        tones[tone],
        className,
      )}
      {...props}
    />
  );
}

export { Badge };
