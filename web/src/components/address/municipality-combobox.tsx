import { useEffect, useId, useRef, useState } from "react";

import { useApiClient } from "@/api/http";
import { cn } from "@/lib/utils";
import { useI18n } from "@/i18n/i18n";

import { placeMessages } from "./messages";

export type Municipality = { ibgeCode: string; name: string; uf: string; active: boolean };

type Props = {
  /** Set by Field: the input's id and its accessible description and error state. */
  id?: string;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
  required?: boolean;
  /** Limits the search to one state (UF); empty searches the whole country. */
  uf?: string | null;
  /** The text shown: the chosen Municipality's name, or what the User is typing. */
  text: string;
  onTextChange: (text: string) => void;
  onSelect: (municipality: Municipality) => void;
  disabled?: boolean;
};

/**
 * A searchable list of IBGE Municipalities (ADR-0032), following the WAI-ARIA combobox pattern (list autocomplete): type
 * to search, arrows to move, Enter to choose, Escape to close. Results come from /api/localities/municipalities.
 */
export function MunicipalityCombobox({ uf, text, onTextChange, onSelect, disabled, ...field }: Props) {
  const api = useApiClient();
  const { m, format } = useI18n(placeMessages);
  const listId = useId();
  const [open, setOpen] = useState(false);
  const [options, setOptions] = useState<Municipality[]>([]);
  const [active, setActive] = useState(-1);
  const [status, setStatus] = useState<"idle" | "searching" | "done">("idle");
  const [query, setQuery] = useState<string | null>(null); // what the User typed since the last choice
  const blurTimer = useRef<number | undefined>(undefined);

  const search = query ?? "";
  const tooShort = search.trim().length < 2;

  useEffect(() => {
    if (!open || tooShort) return;
    let cancelled = false;
    const timer = window.setTimeout(() => {
      setStatus("searching");
      const params = new URLSearchParams({ search: search.trim(), limit: "20" });
      if (uf) params.set("uf", uf);
      void api.get<Municipality[]>(`/api/localities/municipalities?${params}`).then((r) => {
        if (cancelled) return;
        setOptions(r.ok ? r.data : []);
        setActive(r.ok && r.data.length > 0 ? 0 : -1);
        setStatus("done");
      });
    }, 250);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [api, open, search, tooShort, uf]);

  function choose(option: Municipality) {
    onSelect(option);
    setQuery(null);
    setOpen(false);
    setOptions([]);
    setStatus("idle");
  }

  function onKeyDown(e: React.KeyboardEvent<HTMLInputElement>) {
    if (e.key === "ArrowDown") {
      e.preventDefault();
      setOpen(true);
      setActive((i) => Math.min(i + 1, options.length - 1));
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      setActive((i) => Math.max(i - 1, 0));
    } else if (e.key === "Enter" && open && active >= 0 && options[active]) {
      e.preventDefault(); // choose, don't submit the form
      choose(options[active]);
    } else if (e.key === "Escape" && open) {
      e.preventDefault();
      setOpen(false);
    }
  }

  const showList = open && !tooShort && status === "done" && options.length > 0;
  const hint = !open
    ? null
    : tooShort
      ? m.typeMore
      : status === "searching"
        ? m.searching
        : options.length === 0
          ? m.noMatch
          : null;
  const optionId = (i: number) => `${listId}-option-${i}`;

  return (
    <div className="relative">
      <input
        {...field}
        type="text"
        role="combobox"
        aria-autocomplete="list"
        aria-expanded={showList}
        aria-controls={listId}
        aria-activedescendant={showList && active >= 0 ? optionId(active) : undefined}
        autoComplete="off"
        disabled={disabled}
        value={text}
        onChange={(e) => {
          setQuery(e.target.value);
          setOpen(true);
          onTextChange(e.target.value);
        }}
        onFocus={() => window.clearTimeout(blurTimer.current)}
        onBlur={() => {
          // Let a click on an option land before the list closes.
          blurTimer.current = window.setTimeout(() => setOpen(false), 150);
        }}
        onKeyDown={onKeyDown}
        className="h-[34px] w-full rounded-sm border border-input bg-background px-3 text-sm outline-none placeholder:text-muted-foreground focus-visible:ring-[3px] focus-visible:ring-ring disabled:opacity-60 aria-invalid:border-destructive"
      />
      <ul
        id={listId}
        role="listbox"
        aria-label={m.municipality}
        hidden={!showList}
        className="absolute z-20 mt-1 max-h-64 w-full overflow-auto rounded-sm border bg-popover py-1 text-sm text-popover-foreground shadow-xs"
      >
        {options.map((option, i) => (
          <li
            key={option.ibgeCode}
            id={optionId(i)}
            role="option"
            aria-selected={i === active}
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => choose(option)}
            onMouseEnter={() => setActive(i)}
            className={cn("cursor-pointer px-3 py-1.5", i === active && "bg-accent text-accent-foreground")}
          >
            {`${option.name} (${option.uf})`}
          </li>
        ))}
      </ul>
      <p
        role="status"
        aria-live="polite"
        className={cn("mt-1 text-xs text-muted-foreground", !hint && !showList && "sr-only")}
      >
        {hint ?? (showList ? format(m.results, { count: options.length }) : "")}
      </p>
    </div>
  );
}
