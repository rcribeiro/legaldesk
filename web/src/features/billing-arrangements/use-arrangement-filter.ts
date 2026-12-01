import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { useResolvedOptions } from "@/components/list/async-options";
import type { Condition, FilterField } from "@/components/list/list-query";

import type { ArrangementPage } from "./api";

/**
 * An advanced-filter field for the Billing Arrangements that bill a record (the Matters list's `billingArrangementId`,
 * docs/specs/billing-arrangements.md §7.1): arrangements are searched on the server, the chosen ones' labels resolved by id.
 */
export function useArrangementFilter(key: string, label: string, conditions: Condition[]): FilterField {
  const api = useApiClient();
  const fetchArrangements = useCallback(
    async (params: string) => {
      const result = await api.get<ArrangementPage>(`/api/billing-arrangements?${params}`);
      return result.ok
        ? result.data.items.map((a) => ({ value: a.id, label: `${a.code} · ${a.name} (${a.client.name})` }))
        : [];
    },
    [api],
  );
  const resolve = useCallback(
    (ids: string[]) => fetchArrangements(`pageSize=100&${ids.map((id) => `ids=${encodeURIComponent(id)}`).join("&")}`),
    [fetchArrangements],
  );
  const search = useCallback(
    (text: string) => fetchArrangements(`pageSize=10&search=${encodeURIComponent(text)}`),
    [fetchArrangements],
  );
  const options = useResolvedOptions(conditions, key, resolve);
  return { key, label, type: "reference", options, search };
}
