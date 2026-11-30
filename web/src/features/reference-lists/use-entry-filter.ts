import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { useResolvedOptions } from "@/components/list/async-options";
import type { Condition, FilterField } from "@/components/list/list-query";
import { useI18n } from "@/i18n/i18n";

import { referenceListMessages } from "./messages";
import { entryLabel, type ReferenceEntryPage, type ReferenceListSlug } from "./reference-lists";

/**
 * An advanced-filter field for a Reference List column (a Matter's Office, a Client's Client Group): values are searched on
 * the server, inactive entries included (records keep them), and the chosen ones' labels resolved by id for the chips.
 */
export function useEntryFilter(
  list: ReferenceListSlug,
  key: string,
  label: string,
  conditions: Condition[],
): FilterField {
  const api = useApiClient();
  const { locale } = useI18n(referenceListMessages);
  const fetchEntries = useCallback(
    async (params: string) => {
      const result = await api.get<ReferenceEntryPage>(`/api/reference-lists/${list}?${params}`);
      return result.ok ? result.data.items.map((e) => ({ value: e.id, label: entryLabel(e, locale) })) : [];
    },
    [api, list, locale],
  );
  const resolve = useCallback(
    (ids: string[]) => fetchEntries(`pageSize=100&${ids.map((id) => `ids=${encodeURIComponent(id)}`).join("&")}`),
    [fetchEntries],
  );
  const search = useCallback(
    (text: string) => fetchEntries(`pageSize=10&search=${encodeURIComponent(text)}`),
    [fetchEntries],
  );
  const options = useResolvedOptions(conditions, key, resolve);
  return { key, label, type: "reference", nullable: true, options, search };
}
