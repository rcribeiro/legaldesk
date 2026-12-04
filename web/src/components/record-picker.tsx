import { useEffect, useId, useState } from "react";

import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { defineMessages } from "@/i18n/locale";

const messages = defineMessages({
  "pt-BR": { noResults: "Nenhum resultado.", failed: "Não foi possível buscar. Tente de novo." },
  en: { noResults: "No results.", failed: "The search failed. Try again." },
  es: { noResults: "Sin resultados.", failed: "No se pudo buscar. Inténtalo de nuevo." },
});

export type PickerOption = { id: string; label: string; detail?: string };

/**
 * Pick one record by typing part of its name or code: the chosen record shows with a clear button; typing searches
 * (`search` is called after 250 ms with what was typed, at least one character). Used for Reference List entries and
 * Professionals. `id` goes on the text input, so a `<Field>` label points at it.
 */
export function RecordPicker({
  id,
  value,
  onChange,
  search,
  placeholder,
  clearLabel,
  readOnly,
  required,
  "aria-invalid": invalid,
  "aria-describedby": describedBy,
}: {
  id?: string;
  value: PickerOption | null;
  onChange: (option: PickerOption | null) => void;
  search: (text: string) => Promise<PickerOption[]>;
  placeholder: string;
  clearLabel: string;
  readOnly?: boolean;
  /** From `Field`: marks the search box as required for screen readers and the help panel. */
  required?: boolean;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const { m } = useI18n(messages);
  const [text, setText] = useState("");
  const [results, setResults] = useState<PickerOption[]>([]);
  // "done" once the latest search answered (to say "no results"); "failed" when it couldn't.
  const [state, setState] = useState<"idle" | "done" | "failed">("idle");
  const [active, setActive] = useState(-1);
  const listId = useId();
  const searching = text.trim().length >= 1;

  useEffect(() => {
    if (!searching) return;
    let current = true;
    const timer = setTimeout(() => {
      search(text.trim()).then(
        (found) => {
          if (!current) return;
          setResults(found);
          setActive(found.length ? 0 : -1);
          setState("done");
        },
        () => current && setState("failed"),
      );
    }, 250);
    return () => {
      current = false;
      clearTimeout(timer);
    };
  }, [search, text, searching]);

  if (value) {
    return (
      <div className="flex items-center gap-1">
        <Input
          id={id}
          value={value.detail ? `${value.label} · ${value.detail}` : value.label}
          readOnly
          aria-invalid={invalid}
          aria-required={required || undefined}
          aria-describedby={describedBy}
        />
        {!readOnly && (
          <Button
            type="button"
            variant="ghost"
            size="icon"
            aria-label={clearLabel}
            title={clearLabel}
            onClick={() => onChange(null)}
          >
            <Icon name="close" />
          </Button>
        )}
      </div>
    );
  }

  const shown = searching ? results : [];
  const pick = (o: PickerOption) => {
    onChange(o);
    setText("");
    setResults([]);
    setState("idle");
    setActive(-1);
  };
  return (
    <div className="flex flex-col gap-1">
      <Input
        id={id}
        type="search"
        role="combobox"
        aria-expanded={shown.length > 0}
        aria-activedescendant={active >= 0 && shown[active] ? `${listId}-${active}` : undefined}
        aria-controls={listId}
        aria-autocomplete="list"
        aria-invalid={invalid}
        aria-required={required || undefined}
        aria-describedby={describedBy}
        placeholder={placeholder}
        value={text}
        readOnly={readOnly}
        autoComplete="off"
        onChange={(e) => {
          setText(e.target.value);
          setState("idle");
        }}
        onKeyDown={(e) => {
          // Arrow keys move through the results, Enter picks one, Escape closes them (WAI-ARIA combobox pattern).
          if (e.key === "ArrowDown" && shown.length) {
            e.preventDefault();
            setActive((a) => (a + 1) % shown.length);
          } else if (e.key === "ArrowUp" && shown.length) {
            e.preventDefault();
            setActive((a) => (a <= 0 ? shown.length - 1 : a - 1));
          } else if (e.key === "Enter" && active >= 0 && shown[active]) {
            e.preventDefault();
            pick(shown[active]);
          } else if (e.key === "Escape" && shown.length) {
            e.stopPropagation();
            setResults([]);
            setActive(-1);
          }
        }}
      />
      {searching && state === "done" && shown.length === 0 && (
        <p role="status" className="text-xs text-muted-foreground">
          {m.noResults}
        </p>
      )}
      {searching && state === "failed" && (
        <p role="alert" className="text-xs text-destructive">
          {m.failed}
        </p>
      )}
      {shown.length > 0 && (
        <ul
          id={listId}
          className="max-h-60 overflow-y-auto rounded-sm border bg-card text-sm"
          role="listbox"
          aria-label={placeholder}
        >
          {shown.map((o, i) => (
            <li key={o.id} role="presentation">
              <button
                id={`${listId}-${i}`}
                type="button"
                role="option"
                tabIndex={-1}
                aria-selected={i === active}
                className={cn(
                  "w-full px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none",
                  i === active && "bg-accent",
                )}
                onMouseEnter={() => setActive(i)}
                onClick={() => pick(o)}
              >
                {o.label}
                {o.detail && <span className="text-muted-foreground"> · {o.detail}</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
