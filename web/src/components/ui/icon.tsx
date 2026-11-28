import * as React from "react";

import { cn } from "@/lib/utils";

/** juriTIs DS Core icon sizes: symbol sm = font-size/sm, md = font-size/lg, lg = font-size/2xl. */
const sizes = { sm: "text-[12px]", md: "text-[16px]", lg: "text-[20px]" } as const;

type IconProps = Omit<React.ComponentProps<"span">, "children"> & {
  /** Material Icons ligature name, e.g. "login", "dark_mode". Browse at https://fonts.google.com/icons?icon.set=Material+Icons */
  name: string;
  /** DS "symbol outline" (default) or "symbol solid". */
  variant?: "outline" | "solid";
  size?: keyof typeof sizes;
  /** Accessible name. Omit for decorative icons next to visible text (they are then hidden from assistive tech). */
  label?: string;
};

function Icon({ name, variant = "outline", size = "md", label, className, ...props }: IconProps) {
  return (
    <span
      data-slot="icon"
      translate="no"
      aria-hidden={label ? undefined : true}
      aria-label={label}
      role={label ? "img" : undefined}
      className={cn(
        "inline-block shrink-0 [font-feature-settings:'liga'] leading-none font-normal tracking-normal whitespace-nowrap normal-case not-italic [-webkit-font-smoothing:antialiased] select-none",
        variant === "outline" ? "font-[Material_Icons_Outlined]" : "font-[Material_Icons]",
        sizes[size],
        className,
      )}
      {...props}
    >
      {name}
    </span>
  );
}

export { Icon };
