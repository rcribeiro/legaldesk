import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { Input } from "@/components/ui/form";

export type PickedClient = { id: string; code: string; name: string; personId: string };

/** Search Clients by name, number or CNPJ/CPF and pick one. Used for a Matter's or a Billing Arrangement's Client. */
export function ClientPicker({
  id,
  label,
  onPick,
  required,
  "aria-invalid": invalid,
  "aria-describedby": describedBy,
}: {
  id: string;
  label: string;
  onPick: (client: PickedClient) => void;
  /** From `Field`: marks the search box as required for screen readers and the help panel. */
  required?: boolean;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const [search, setSearch] = useState("");
  const [results, setResults] = useState<PickedClient[]>([]);

  const searching = search.trim().length >= 2;

  useEffect(() => {
    if (!searching) return;
    // A slower answer to an earlier search must not replace the results of what the User typed since.
    let current = true;
    const timer = setTimeout(() => {
      void api
        .get<{ items: PickedClient[] }>(`/api/clients?pageSize=8&search=${encodeURIComponent(search.trim())}`)
        .then((r) => {
          if (current && r.ok) setResults(r.data.items);
        });
    }, 250);
    return () => {
      current = false;
      clearTimeout(timer);
    };
  }, [api, search, searching]);

  const shown = searching ? results : [];

  return (
    <div className="flex flex-col gap-1">
      <Input
        id={id}
        type="search"
        placeholder={label}
        aria-label={label}
        aria-required={required || undefined}
        aria-invalid={invalid}
        aria-describedby={describedBy}
        value={search}
        onChange={(e) => setSearch(e.target.value)}
      />
      {shown.length > 0 && (
        <ul className="rounded-sm border bg-card text-sm" role="listbox" aria-label={label}>
          {shown.map((c) => (
            <li key={c.id}>
              <button
                type="button"
                role="option"
                aria-selected={false}
                className="w-full px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none"
                onClick={() => {
                  onPick(c);
                  setSearch("");
                  setResults([]);
                }}
              >
                <span className="text-muted-foreground tabular-nums">{c.code}</span> · {c.name}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
