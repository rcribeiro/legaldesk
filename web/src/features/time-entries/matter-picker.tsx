import { useEffect, useRef, useState, type KeyboardEvent, type Ref } from "react";

import { useApiClient } from "@/api/http";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { loadMatter, matterLabel, type PickedMatter } from "./api";
import { timeEntryMessages } from "./messages";

type SearchItem = {
  id: string;
  number: string;
  title: string;
  clientId: string;
  clientCode: string;
  clientName: string;
  status: "Open" | "Closed";
  timeEntriesBlocked: boolean;
};

/**
 * Search Matters by title, number, client code or client name and pick one (debounced, like the Client picker).
 * Matters with time entries blocked are listed but cannot be chosen, and say why; closed Matters are labelled.
 * Receives `id` and the aria attributes from `Field`.
 */
export function MatterPicker({
  id,
  value,
  onChange,
  inputRef,
  clientId,
  "aria-invalid": invalid,
  "aria-describedby": describedBy,
}: {
  id?: string;
  value: PickedMatter | null;
  onChange: (matter: PickedMatter | null) => void;
  inputRef?: Ref<HTMLInputElement>;
  /** Only this Client's Matters (e.g. the Vacation Matter of the Complementary Time Client). */
  clientId?: string;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const { m } = useI18n(timeEntryMessages);
  const [search, setSearch] = useState("");
  const [results, setResults] = useState<{ query: string; items: SearchItem[] }>({ query: "", items: [] });
  const listRef = useRef<HTMLUListElement>(null);
  const query = search.trim();
  const searching = !value && query.length >= 2;

  useEffect(() => {
    if (!searching) return;
    const timer = setTimeout(() => {
      void api
        .get<{
          items: SearchItem[];
        }>(
          `/api/matters?active=true&pageSize=8&search=${encodeURIComponent(query)}${clientId ? `&clientId=${clientId}` : ""}`,
        )
        .then((r) => {
          if (r.ok) setResults({ query, items: r.data.items });
        });
    }, 250);
    return () => clearTimeout(timer);
  }, [api, query, searching, clientId]);

  const shown = searching ? results.items : [];
  const noneFound = searching && results.query === query && shown.length === 0;

  async function pick(item: SearchItem) {
    setSearch("");
    setResults({ query: "", items: [] });
    // A closed Matter accepts hours up to its close date, which only the Matter itself carries.
    const picked =
      item.status === "Closed"
        ? await loadMatter(api, item.id)
        : {
            id: item.id,
            number: item.number,
            title: item.title,
            clientId: item.clientId,
            clientCode: item.clientCode,
            clientName: item.clientName,
            closed: false,
            closedOn: null,
            timeEntriesBlocked: item.timeEntriesBlocked,
          };
    onChange(picked);
  }

  const moveFocus = (e: KeyboardEvent, step: number) => {
    const options = Array.from(listRef.current?.querySelectorAll<HTMLButtonElement>("button:not(:disabled)") ?? []);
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
          value={`${matterLabel(value)} — ${value.clientName}`}
          aria-invalid={invalid}
          aria-describedby={describedBy}
          className="pr-9"
        />
        <button
          type="button"
          aria-label={m.changeMatter}
          className="absolute top-1/2 right-2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
          onClick={() => onChange(null)}
        >
          <Icon name="close" size="sm" />
        </button>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-1">
      <Input
        id={id}
        ref={inputRef}
        type="search"
        autoComplete="off"
        placeholder={m.matterSearch}
        value={search}
        aria-invalid={invalid}
        aria-describedby={describedBy}
        onChange={(e) => setSearch(e.target.value)}
        onKeyDown={(e) => e.key === "ArrowDown" && moveFocus(e, 0)}
      />
      {shown.length > 0 && (
        <ul
          ref={listRef}
          className="max-h-72 overflow-y-auto rounded-sm border bg-card text-sm"
          role="listbox"
          aria-label={m.matter}
          onKeyDown={(e) => {
            if (e.key === "ArrowDown") moveFocus(e, 1);
            if (e.key === "ArrowUp") moveFocus(e, -1);
          }}
        >
          {shown.map((x) => (
            <li key={x.id}>
              <button
                type="button"
                role="option"
                aria-selected={false}
                disabled={x.timeEntriesBlocked}
                className="flex w-full flex-wrap items-center gap-x-2 px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none disabled:cursor-not-allowed disabled:hover:bg-transparent"
                onClick={() => void pick(x)}
              >
                <span className={x.timeEntriesBlocked ? "text-muted-foreground" : undefined}>
                  <span className="tabular-nums">
                    {x.clientCode}/{x.number}
                  </span>{" "}
                  · {x.title} <span className="text-muted-foreground">— {x.clientName}</span>
                </span>
                {x.status === "Closed" && <Badge>{m.matterClosed}</Badge>}
                {x.timeEntriesBlocked && <span className="text-xs text-muted-foreground">({m.matterBlocked})</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
      {noneFound && <p className="text-xs text-muted-foreground">{m.matterSearchHint}</p>}
    </div>
  );
}
