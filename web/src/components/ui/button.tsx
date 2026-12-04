import { cva, type VariantProps } from "class-variance-authority";
import { Slot } from "radix-ui";
import * as React from "react";

import { cn } from "@/lib/utils";

const buttonVariants = cva(
  "inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-sm text-sm font-semibold transition-all disabled:pointer-events-none disabled:opacity-50 outline-none focus-visible:ring-[3px] focus-visible:ring-ring [&_[data-slot=icon]]:pointer-events-none",
  {
    variants: {
      variant: {
        default: "bg-primary text-primary-foreground shadow-xs hover:bg-primary-hover active:bg-primary-active",
        /* DS "secondary outlined": white, brand border and text (LegalDesk 12 secondary buttons). */
        outline:
          "border border-[var(--ds-border-brand-base)] bg-background text-[var(--ds-foreground-brand)] hover:bg-secondary active:bg-secondary-hover",
        /* DS "secondary": brand-emphasis fill, used for the toolbar's icon buttons. */
        secondary:
          "border border-[var(--ds-border-brand-emphasis)] bg-secondary text-secondary-foreground hover:bg-secondary-hover",
        ghost: "hover:bg-accent hover:text-accent-foreground",
        /* DS "danger": confirms an action that deletes or discards (e.g. in a ConfirmDialog). */
        destructive:
          "bg-destructive-surface text-[var(--ds-foreground-light)] shadow-xs hover:bg-[color-mix(in_srgb,var(--destructive)_88%,black)] active:bg-[color-mix(in_srgb,var(--destructive)_80%,black)]",
        /* On the brand header bar. */
        header:
          "rounded-none text-header-foreground hover:bg-header-hover focus-visible:ring-header-foreground focus-visible:ring-inset",
      },
      size: {
        default: "h-[34px] px-3",
        sm: "h-6 px-2 text-xs",
        lg: "h-10 px-4 text-base",
        icon: "size-[34px] p-0",
      },
    },
    defaultVariants: { variant: "default", size: "default" },
  },
);

function Button({
  className,
  variant,
  size,
  asChild = false,
  ...props
}: React.ComponentProps<"button"> & VariantProps<typeof buttonVariants> & { asChild?: boolean }) {
  const Comp = asChild ? Slot.Root : "button";
  return <Comp data-slot="button" className={cn(buttonVariants({ variant, size, className }))} {...props} />;
}

export { Button };
