import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { useResolvedOptions } from "@/components/list/async-options";
import type { Condition, FilterField } from "@/components/list/list-query";

type ClientItem = { id: string; code: string; name: string };

/**
 * An advanced-filter field for the Invoice's Client (docs/specs/invoices.md §3.4.5): Clients are searched on the server by name or
 * code; the chosen ones' labels are read one by one (a filter holds a few).
 */
export function useClientFilter(key: string, label: string, conditions: Condition[]): FilterField {
  const api = useApiClient();
  const resolve = useCallback(
    async (ids: string[]) => {
      const found = await Promise.all(
        ids.map((id) => api.get<{ id: string; code: string; person: { name: string } }>(`/api/clients/${id}`)),
      );
      return found.flatMap((r) =>
        r.ok ? [{ value: r.data.id, label: `${r.data.code} · ${r.data.person.name}` }] : [],
      );
    },
    [api],
  );
  const search = useCallback(
    async (text: string) => {
      const r = await api.get<{ items: ClientItem[] }>(`/api/clients?pageSize=10&search=${encodeURIComponent(text)}`);
      return r.ok ? r.data.items.map((c) => ({ value: c.id, label: `${c.code} · ${c.name}` })) : [];
    },
    [api],
  );
  const options = useResolvedOptions(conditions, key, resolve);
  return { key, label, type: "reference", options, search };
}
