import { useEffect, useId, useState } from "react";

import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";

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
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const [text, setText] = useState("");
  const [results, setResults] = useState<PickerOption[]>([]);
  const listId = useId();
  const searching = text.trim().length >= 1;

  useEffect(() => {
    if (!searching) return;
    let current = true;
    const timer = setTimeout(() => {
      void search(text.trim()).then((found) => {
        if (current) setResults(found);
      });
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
  return (
    <div className="flex flex-col gap-1">
      <Input
        id={id}
        type="search"
        role="combobox"
        aria-expanded={shown.length > 0}
        aria-controls={listId}
        aria-autocomplete="list"
        aria-invalid={invalid}
        aria-describedby={describedBy}
        placeholder={placeholder}
        value={text}
        readOnly={readOnly}
        autoComplete="off"
        onChange={(e) => setText(e.target.value)}
      />
      {shown.length > 0 && (
        <ul
          id={listId}
          className="max-h-60 overflow-y-auto rounded-sm border bg-card text-sm"
          role="listbox"
          aria-label={placeholder}
        >
          {shown.map((o) => (
            <li key={o.id} role="presentation">
              <button
                type="button"
                role="option"
                aria-selected={false}
                className="w-full px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none"
                onClick={() => {
                  onChange(o);
                  setText("");
                  setResults([]);
                }}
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
