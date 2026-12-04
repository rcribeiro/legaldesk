import { DropdownMenu as Menu } from "radix-ui";
import * as React from "react";

import { cn } from "@/lib/utils";

/** Accessible menu (Radix): keyboard navigation, focus management and typeahead built in. */
const DropdownMenu = Menu.Root;
const DropdownMenuTrigger = Menu.Trigger;

function DropdownMenuContent({ className, align = "end", ...props }: React.ComponentProps<typeof Menu.Content>) {
  return (
    <Menu.Portal>
      <Menu.Content
        align={align}
        sideOffset={4}
        className={cn(
          "z-50 min-w-44 rounded-sm border bg-popover p-1 text-sm text-popover-foreground shadow-xs",
          className,
        )}
        {...props}
      />
    </Menu.Portal>
  );
}

/** A menu item; when disabled, `reason` says why (shown as a tooltip and read by screen readers). */
function DropdownMenuItem({
  className,
  reason,
  disabled,
  children,
  ...props
}: React.ComponentProps<typeof Menu.Item> & { reason?: string }) {
  return (
    <Menu.Item
      disabled={disabled}
      title={disabled ? reason : undefined}
      className={cn(
        "flex cursor-pointer items-center gap-2 rounded-xs px-2 py-1.5 outline-none select-none data-[disabled]:cursor-not-allowed data-[disabled]:opacity-50 data-[highlighted]:bg-secondary data-[highlighted]:text-secondary-foreground",
        className,
      )}
      {...props}
    >
      {children}
      {disabled && reason && <span className="sr-only">({reason})</span>}
    </Menu.Item>
  );
}

export { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger };
