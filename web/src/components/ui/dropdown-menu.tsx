import { DropdownMenu as Menu } from "radix-ui";
import * as React from "react";

import { Icon } from "@/components/ui/icon";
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
        className={cn("z-50 min-w-44 rounded-sm border bg-card p-1 text-sm text-card-foreground shadow-xs", className)}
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

const itemClass =
  "flex cursor-pointer items-center gap-2 rounded-xs py-1.5 pr-2 pl-7 relative outline-none select-none data-[disabled]:cursor-not-allowed data-[disabled]:opacity-50 data-[highlighted]:bg-secondary data-[highlighted]:text-secondary-foreground";

/** A menu item that is on or off (e.g. an optional column), with a check mark when on; the menu stays open. */
function DropdownMenuCheckboxItem({ className, children, ...props }: React.ComponentProps<typeof Menu.CheckboxItem>) {
  return (
    <Menu.CheckboxItem className={cn(itemClass, className)} onSelect={(e) => e.preventDefault()} {...props}>
      <Menu.ItemIndicator className="absolute left-2 inline-flex">
        <Icon name="check" />
      </Menu.ItemIndicator>
      {children}
    </Menu.CheckboxItem>
  );
}

/** One choice among a few (e.g. the row density), with a dot on the current one. */
const DropdownMenuRadioGroup = Menu.RadioGroup;

function DropdownMenuRadioItem({ className, children, ...props }: React.ComponentProps<typeof Menu.RadioItem>) {
  return (
    <Menu.RadioItem className={cn(itemClass, className)} {...props}>
      <Menu.ItemIndicator className="absolute left-2 inline-flex">
        <span aria-hidden className="size-2 rounded-full bg-current" />
      </Menu.ItemIndicator>
      {children}
    </Menu.RadioItem>
  );
}

/** A heading inside a menu (not selectable). */
function DropdownMenuLabel({ className, ...props }: React.ComponentProps<typeof Menu.Label>) {
  return <Menu.Label className={cn("px-2 py-1 text-xs font-semibold text-muted-foreground", className)} {...props} />;
}

export {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuTrigger,
};
