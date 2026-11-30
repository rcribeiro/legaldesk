import type { PickerOption } from "@/components/record-picker";
import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { useResolvedOptions } from "@/components/list/async-options";
import type { Condition, FilterField } from "@/components/list/list-query";

/** A Professional as Clients and Matters carry it (ADR-0051): names resolved by Time & Expense. */
export type ProfessionalRef = { id: string; initials: string; name: string };

export function professionalOption(p: ProfessionalRef | null | undefined): PickerOption | null {
  return p ? { id: p.id, label: p.initials, detail: p.name } : null;
}

/** A row of /api/professionals, as pickers and filters read it. */
export type ProfessionalItem = { id: string; initials: string; name: string; displayName: string | null };

/**
 * An advanced-filter field for a Professional column of Clients and Matters (ADR-0051): Professionals are searched on the
 * server by initials or name, every status (a record may keep one who left), and the chosen ones' labels resolved by id.
 */
export function useProfessionalFilter(key: string, label: string, conditions: Condition[]): FilterField {
  const api = useApiClient();
  const fetchProfessionals = useCallback(
    async (params: string) => {
      const result = await api.get<{ items: ProfessionalItem[] }>(`/api/professionals?${params}`);
      return result.ok
        ? result.data.items.map((p) => ({ value: p.id, label: `${p.initials} · ${p.displayName || p.name}` }))
        : [];
    },
    [api],
  );
  const resolve = useCallback(
    (ids: string[]) => fetchProfessionals(`pageSize=100&${ids.map((id) => `ids=${encodeURIComponent(id)}`).join("&")}`),
    [fetchProfessionals],
  );
  const search = useCallback(
    (text: string) => fetchProfessionals(`pageSize=10&search=${encodeURIComponent(text)}`),
    [fetchProfessionals],
  );
  const options = useResolvedOptions(conditions, key, resolve);
  return { key, label, type: "reference", nullable: true, options, search };
}
