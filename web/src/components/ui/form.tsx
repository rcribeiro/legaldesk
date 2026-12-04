import * as React from "react";

import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";
import { cn } from "@/lib/utils";

// Only filter bars use it: loaded with the first one, never in the entry bundle.
const FieldHelpTip = React.lazy(() => import("./field-help-tip").then((m) => ({ default: m.FieldHelpTip })));

const fieldMessages = defineMessages({
  "pt-BR": { changed: "(alterado, não salvo)" },
  en: { changed: "(changed, not saved)" },
  es: { changed: "(modificado, sin guardar)" },
});

/**
 * Form controls styled with the juriTIs DS Core tokens (field component: 34 px, radius/sm). Inside a compact record form
 * (`data-density="compact"`, docs/ux/reference-patterns.md "Record pages") they are 28 px high, and a read-only one has a
 * dashed border.
 */
const control =
  "h-[34px] w-full rounded-sm border border-input bg-background px-3 text-sm outline-none placeholder:text-muted-foreground focus-visible:ring-[3px] focus-visible:ring-ring disabled:opacity-60 read-only:bg-muted aria-invalid:border-destructive in-data-[density=compact]:h-7 in-data-[density=compact]:px-2 in-data-[density=compact]:read-only:border-dashed";

function Input({ className, ...props }: React.ComponentProps<"input">) {
  return <input data-slot="input" className={cn(control, className)} {...props} />;
}

function Textarea({ className, ...props }: React.ComponentProps<"textarea">) {
  return (
    <textarea
      data-slot="textarea"
      className={cn(
        control,
        "h-auto min-h-20 py-2 in-data-[density=compact]:h-auto in-data-[density=compact]:min-h-[52px]",
        className,
      )}
      {...props}
    />
  );
}

function Select({ className, ...props }: React.ComponentProps<"select">) {
  return <select data-slot="select" className={cn(control, "pr-8", className)} {...props} />;
}

function Checkbox({ className, ...props }: Omit<React.ComponentProps<"input">, "type">) {
  return <input type="checkbox" className={cn("size-4 accent-[var(--primary)]", className)} {...props} />;
}

/**
 * Label, required marker, the control, help and the error message, wired for screen readers. `changed` marks a field whose
 * value differs from what is saved (an amber dot after the label). Compact inside a record form.
 */
function Field({
  id,
  label,
  required,
  help,
  quietHelp,
  error,
  changed,
  children,
  className,
}: {
  id: string;
  label: string;
  required?: boolean;
  help?: string;
  /**
   * The help is not shown under the control, for compact filter bars where a line of text would break the row: an info
   * button next to the label opens it (FieldHelpTip), screen readers read it with the control, and the help panel lists it.
   */
  quietHelp?: boolean;
  error?: string;
  changed?: boolean;
  children: React.ReactElement<{
    id?: string;
    "aria-invalid"?: boolean;
    "aria-describedby"?: string;
    required?: boolean;
  }>;
  className?: string;
}) {
  const labelElement = (
    <label
      htmlFor={id}
      className="text-xs font-semibold tracking-[0.06em] text-foreground in-data-[density=compact]:text-[11px] in-data-[density=compact]:tracking-normal"
    >
      {label}
      {required && (
        <span aria-hidden="true" className="ml-0.5 text-destructive">
          *
        </span>
      )}
      {changed && <ChangedMark />}
    </label>
  );
  const describedBy = [help ? `${id}-help` : null, error ? `${id}-error` : null].filter(Boolean).join(" ") || undefined;
  return (
    <div
      className={cn("flex min-w-0 flex-col gap-1 in-data-[density=compact]:gap-0.5", className)}
      data-field={id}
      data-changed={changed || undefined}
    >
      {/* The label row is as tall as the info button, with or without it, so controls side by side in a filter bar line up. */}
      <div className="flex min-h-5 items-center gap-1 in-data-[density=compact]:min-h-0">
        {labelElement}
        {quietHelp && help && (
          // The help stays off the row; the info button next to the label shows it to sighted users.
          <React.Suspense fallback={<span className="size-5" />}>
            <FieldHelpTip help={help} helpId={`${id}-help`} />
          </React.Suspense>
        )}
      </div>
      {React.cloneElement(children, { id, "aria-invalid": !!error, "aria-describedby": describedBy, required })}
      {help && (
        <p
          id={`${id}-help`}
          className={quietHelp ? "sr-only" : "text-xs text-muted-foreground in-data-[density=compact]:text-[11px]"}
        >
          {help}
        </p>
      )}
      {error && (
        <p
          id={`${id}-error`}
          role="alert"
          className="text-xs text-destructive in-data-[density=compact]:text-[11px] in-data-[density=compact]:font-semibold"
        >
          {error}
        </p>
      )}
    </div>
  );
}

/** The amber dot of a value that differs from what is saved, with its words for screen readers. */
function ChangedMark() {
  const { m } = useI18n(fieldMessages);
  return (
    <>
      <span aria-hidden="true" className="ml-1 text-warning">
        ●
      </span>
      <span className="sr-only"> {m.changed}</span>
    </>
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

export { ChangedMark, Checkbox, Field, InlineForm, InlineFormActions, Input, Select, Textarea };
