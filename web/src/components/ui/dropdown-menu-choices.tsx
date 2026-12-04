import * as React from "react";

import { DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { cn } from "@/lib/utils";

// Menu items for choices (on/off, one of a few, a heading), built on DropdownMenuItem with the ARIA roles Radix's own checkbox and
// radio items use: Radix's CheckboxItem/RadioItem would pull more of its menu module into the JavaScript every page loads.

type ItemProps = Omit<React.ComponentProps<typeof DropdownMenuItem>, "onSelect" | "role">;

/** A menu item that is on or off (e.g. an optional column), with a check mark when on; the menu stays open. */
function DropdownMenuCheckboxItem({
  checked,
  onCheckedChange,
  className,
  children,
  ...props
}: ItemProps & { checked: boolean; onCheckedChange: (checked: boolean) => void }) {
  return (
    <DropdownMenuItem
      role="menuitemcheckbox"
      aria-checked={checked}
      data-state={checked ? "checked" : "unchecked"}
      className={cn("relative pl-7", className)}
      onSelect={(e) => {
        e.preventDefault();
        onCheckedChange(!checked);
      }}
      {...props}
    >
      {checked && (
        <span className="absolute left-2 inline-flex">
          <Icon name="check" />
        </span>
      )}
      {children}
    </DropdownMenuItem>
  );
}

/** One choice among a few (e.g. the row density), with a dot on the current one; picking one closes the menu. */
function DropdownMenuRadioItem({
  checked,
  onPick,
  className,
  children,
  ...props
}: ItemProps & { checked: boolean; onPick: () => void }) {
  return (
    <DropdownMenuItem
      role="menuitemradio"
      aria-checked={checked}
      data-state={checked ? "checked" : "unchecked"}
      className={cn("relative pl-7", className)}
      onSelect={onPick}
      {...props}
    >
      {checked && (
        <span className="absolute left-2 inline-flex">
          <span aria-hidden className="size-2 rounded-full bg-current" />
        </span>
      )}
      {children}
    </DropdownMenuItem>
  );
}

/** A heading inside a menu (not selectable). */
function DropdownMenuLabel({ className, ...props }: React.ComponentProps<"div">) {
  return (
    <div
      role="presentation"
      className={cn("px-2 py-1 text-xs font-semibold text-muted-foreground", className)}
      {...props}
    />
  );
}

export { DropdownMenuCheckboxItem, DropdownMenuLabel, DropdownMenuRadioItem };
