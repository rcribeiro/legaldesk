import { Dialog as Radix } from "radix-ui";
import * as React from "react";

import { cn } from "@/lib/utils";

import { Button } from "./button";
import { Icon } from "./icon";

/**
 * A modal dialog styled with the juriTIs DS Core tokens (DS "modal": surface, radius/md, elevation, backdrop). Focus moves into
 * it and returns on close; Esc and the close button dismiss it (WAI-ARIA dialog pattern, via Radix). `footer` holds the actions,
 * primary last.
 */
export function Dialog({
  open,
  onOpenChange,
  title,
  description,
  closeLabel,
  children,
  footer,
  className,
  tour,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description?: string;
  closeLabel: string;
  children?: React.ReactNode;
  footer?: React.ReactNode;
  className?: string;
  tour?: string;
}) {
  return (
    <Radix.Root open={open} onOpenChange={onOpenChange}>
      <Radix.Portal>
        <Radix.Overlay className="fixed inset-0 z-50 bg-[color-mix(in_srgb,var(--ds-background-backdrop)_30%,transparent)]" />
        <Radix.Content
          data-tour={tour}
          // Without a description the dialog is named by its title only: never the title read again as its body.
          {...(description ? {} : { "aria-describedby": undefined })}
          className={cn(
            "fixed top-1/2 left-1/2 z-50 flex max-h-[90vh] w-[calc(100%-2rem)] max-w-lg -translate-x-1/2 -translate-y-1/2 flex-col rounded-md border bg-background shadow-[var(--ds-elevation-sm)] outline-none",
            className,
          )}
        >
          <div className="flex items-center gap-2 border-b px-4 py-3">
            <Radix.Title className="mr-auto text-base font-semibold">{title}</Radix.Title>
            <Radix.Close asChild>
              <Button variant="ghost" size="icon" aria-label={closeLabel} title={closeLabel}>
                <Icon name="close" />
              </Button>
            </Radix.Close>
          </div>
          {description && (
            <Radix.Description className="px-4 pt-3 text-sm text-muted-foreground">{description}</Radix.Description>
          )}
          <div className="flex flex-col gap-3 overflow-y-auto p-4">{children}</div>
          {footer && <div className="flex flex-wrap justify-end gap-2 border-t px-4 py-3">{footer}</div>}
        </Radix.Content>
      </Radix.Portal>
    </Radix.Root>
  );
}
