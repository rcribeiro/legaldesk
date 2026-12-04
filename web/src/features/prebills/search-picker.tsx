import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { Input } from "@/components/ui/form";

export type Picked = { id: string; label: string };

/**
 * Search as you type (2+ characters, 250 ms) and pick one: arrangements or Clients. `path(text)` is the
 * list endpoint's URL for that text; `toPicked` turns its items into labels. At most the endpoint's page (≤ 10) is held.
 */
export function SearchPicker<T>({
  id,
  label,
  path,
  toPicked,
  onPick,
  disabled,
  title,
  placeholder,
  "aria-describedby": describedBy,
}: {
  id: string;
  label: string;
  path: (text: string) => string;
  toPicked: (item: T) => Picked;
  onPick: (picked: Picked) => void;
  disabled?: boolean;
  title?: string;
  /** The hint inside the box; the label by default (when no visible label sits above it). */
  placeholder?: string;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const [search, setSearch] = useState("");
  const [results, setResults] = useState<Picked[]>([]);
  const searching = search.trim().length >= 2;

  useEffect(() => {
    if (!searching) return;
    let current = true; // a slower answer to an earlier search never replaces the newer one
    const timer = setTimeout(() => {
      void api.get<{ items: T[] }>(path(search.trim())).then((r) => {
        if (current && r.ok) setResults(r.data.items.map(toPicked));
      });
    }, 250);
    return () => {
      current = false;
      clearTimeout(timer);
    };
    // path and toPicked are inline lambdas of the caller; the search text is what triggers a new query
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [api, search, searching]);

  const shown = searching ? results : [];
  return (
    <div className="flex flex-col gap-1" title={title}>
      <Input
        id={id}
        type="search"
        placeholder={placeholder ?? label}
        aria-label={label}
        aria-describedby={describedBy}
        value={search}
        disabled={disabled}
        onChange={(e) => setSearch(e.target.value)}
      />
      {shown.length > 0 && (
        <ul className="rounded-sm border bg-card text-sm" role="listbox" aria-label={label}>
          {shown.map((p) => (
            <li key={p.id}>
              <button
                type="button"
                role="option"
                aria-selected={false}
                className="w-full px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none"
                onClick={() => {
                  onPick(p);
                  setSearch("");
                  setResults([]);
                }}
              >
                {p.label}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
