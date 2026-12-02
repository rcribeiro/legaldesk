import * as React from "react";

import { cn } from "@/lib/utils";

/** Form controls styled with the juriTIs DS Core tokens (field component: 34 px, radius/sm). */
const control =
  "h-[34px] w-full rounded-sm border border-input bg-background px-3 text-sm outline-none placeholder:text-muted-foreground focus-visible:ring-[3px] focus-visible:ring-ring disabled:opacity-60 read-only:bg-muted aria-invalid:border-destructive";

function Input({ className, ...props }: React.ComponentProps<"input">) {
  return <input data-slot="input" className={cn(control, className)} {...props} />;
}

function Textarea({ className, ...props }: React.ComponentProps<"textarea">) {
  return <textarea data-slot="textarea" className={cn(control, "h-auto min-h-20 py-2", className)} {...props} />;
}

function Select({ className, ...props }: React.ComponentProps<"select">) {
  return <select data-slot="select" className={cn(control, "pr-8", className)} {...props} />;
}

function Checkbox({ className, ...props }: Omit<React.ComponentProps<"input">, "type">) {
  return <input type="checkbox" className={cn("size-4 accent-[var(--primary)]", className)} {...props} />;
}

/** Label, required marker, the control, help and the error message, wired for screen readers. */
function Field({
  id,
  label,
  required,
  help,
  error,
  children,
  className,
}: {
  id: string;
  label: string;
  required?: boolean;
  help?: string;
  error?: string;
  children: React.ReactElement<{
    id?: string;
    "aria-invalid"?: boolean;
    "aria-describedby"?: string;
    required?: boolean;
  }>;
  className?: string;
}) {
  const describedBy = [help ? `${id}-help` : null, error ? `${id}-error` : null].filter(Boolean).join(" ") || undefined;
  return (
    <div className={cn("flex flex-col gap-1", className)} data-field={id}>
      <label htmlFor={id} className="text-xs font-semibold tracking-[0.06em] text-foreground">
        {label}
        {required && (
          <span aria-hidden="true" className="ml-0.5 text-destructive">
            *
          </span>
        )}
      </label>
      {React.cloneElement(children, { id, "aria-invalid": !!error, "aria-describedby": describedBy, required })}
      {help && (
        <p id={`${id}-help`} className="text-xs text-muted-foreground">
          {help}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} role="alert" className="text-xs text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}

/**
 * An inline add or edit form: Fields side by side with their buttons. Labels share one line and controls one row; a Field's
 * help or error goes under its own control without moving the others (top-aligned, never `items-end`). At phone width the
 * Fields stack, each at full width.
 */
function InlineForm({ className, ...props }: React.ComponentProps<"form">) {
  return (
    <form
      className={cn("flex flex-col gap-2 max-sm:*:w-full sm:flex-row sm:flex-wrap sm:items-start", className)}
      {...props}
    />
  );
}

/** The buttons of an InlineForm, lowered by one label line (text-xs, 1rem, plus the Field's gap-1) onto the controls' row. */
function InlineFormActions({ className, ...props }: React.ComponentProps<"div">) {
  return <div className={cn("flex flex-wrap gap-2 sm:mt-5", className)} {...props} />;
}

export { Checkbox, Field, InlineForm, InlineFormActions, Input, Select, Textarea };
