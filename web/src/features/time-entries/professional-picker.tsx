import { useEffect, useId, useRef, useState, type KeyboardEvent, type Ref } from "react";

import { useApiClient } from "@/api/http";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { professionalLabel, type ProfessionalOption } from "./api";
import { timeEntryMessages } from "./messages";

/**
 * Search active Professionals by name or initials and pick one (Tenant Admins; debounced, arrow keys move through the
 * options). With a `value` it shows the choice read-only with a clear button; without one it is a search box, which is
 * how the Timesheet filter uses it. Receives `id` and the aria attributes from `Field`.
 */
export function ProfessionalPicker({
  id,
  value,
  onChange,
  placeholder,
  label,
  inputRef,
  searchPath = "/api/professionals?status=Active&pageSize=8",
  required,
  "aria-invalid": invalid,
  "aria-describedby": describedBy,
}: {
  id?: string;
  value: ProfessionalOption | null;
  onChange: (professional: ProfessionalOption | null) => void;
  placeholder?: string;
  /** Accessible name when there is no `Field` label. */
  label?: string;
  inputRef?: Ref<HTMLInputElement>;
  /** Where to search, without `search=`: active Professionals by default; the Timesheet passes the User's team. */
  searchPath?: string;
  /** From `Field`: marks the search box as required for screen readers and the help panel. */
  required?: boolean;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const { m } = useI18n(timeEntryMessages);
  const listId = useId();
  const [search, setSearch] = useState("");
  const [results, setResults] = useState<{ query: string; items: ProfessionalOption[] }>({ query: "", items: [] });
  const listRef = useRef<HTMLUListElement>(null);
  const query = search.trim();
  const searching = !value && query.length >= 1;

  useEffect(() => {
    if (!searching) return;
    const timer = setTimeout(() => {
      void api
        .get<{
          items: ProfessionalOption[];
        }>(`${searchPath}&search=${encodeURIComponent(query)}`)
        .then((r) => {
          if (r.ok) setResults({ query, items: r.data.items });
        });
    }, 250);
    return () => clearTimeout(timer);
  }, [api, query, searching, searchPath]);

  const shown = searching ? results.items : [];
  const noneFound = searching && results.query === query && shown.length === 0;

  const moveFocus = (e: KeyboardEvent, step: number) => {
    const options = Array.from(listRef.current?.querySelectorAll<HTMLButtonElement>("button") ?? []);
    if (!options.length) return;
    e.preventDefault();
    const index = options.indexOf(document.activeElement as HTMLButtonElement);
    options[Math.min(options.length - 1, Math.max(0, index + step))]?.focus();
  };

  if (value) {
    return (
      <div className="relative">
        <Input
          id={id}
          ref={inputRef}
          readOnly
          aria-label={label}
          value={professionalLabel(value)}
          aria-invalid={invalid}
          aria-required={required || undefined}
          aria-describedby={describedBy}
          className="pr-9"
        />
        <button
          type="button"
          aria-label={m.changeProfessional}
          className="absolute top-1/2 right-2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
          onClick={() => onChange(null)}
        >
          <Icon name="close" size="sm" />
        </button>
      </div>
    );
  }

  return (
    <div className="relative flex flex-col gap-1">
      <Input
        id={id}
        ref={inputRef}
        role="combobox"
        aria-label={label}
        aria-autocomplete="list"
        aria-expanded={shown.length > 0}
        aria-controls={listId}
        autoComplete="off"
        placeholder={placeholder ?? m.professionalSearch}
        value={search}
        aria-invalid={invalid}
        aria-required={required || undefined}
        aria-describedby={describedBy}
        onChange={(e) => setSearch(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === "ArrowDown") moveFocus(e, 0);
          if (e.key === "Escape") setSearch("");
        }}
      />
      {shown.length > 0 && (
        <ul
          id={listId}
          ref={listRef}
          className="max-h-72 overflow-y-auto rounded-sm border bg-card text-sm"
          role="listbox"
          aria-label={label ?? m.professional}
          onKeyDown={(e) => {
            if (e.key === "ArrowDown") moveFocus(e, 1);
            if (e.key === "ArrowUp") moveFocus(e, -1);
          }}
        >
          {shown.map((p) => (
            <li key={p.id}>
              <button
                type="button"
                role="option"
                aria-selected={false}
                className="w-full px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none"
                onClick={() => {
                  setSearch("");
                  setResults({ query: "", items: [] });
                  onChange(p);
                }}
              >
                <span className="font-semibold">{p.initials}</span> · {p.displayName || p.name}
              </button>
            </li>
          ))}
        </ul>
      )}
      {noneFound && <p className="text-xs text-muted-foreground">{m.professionalSearchHint}</p>}
    </div>
  );
}
