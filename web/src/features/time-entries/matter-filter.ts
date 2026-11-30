import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { useResolvedOptions } from "@/components/list/async-options";
import type { Condition, FilterField } from "@/components/list/list-query";

import { matterLabel, type PickedMatter } from "./api";

type LookupItem = PickedMatter & { code?: string };

/**
 * An advanced-filter field for a Matter column (docs/specs/matter-search.md): Matters are searched on the server with the
 * Matter picker's search (codes, CNPJ, words), and the chosen ones' labels read by id (a few, so one request each).
 */
export function useMatterFilter(key: string, label: string, conditions: Condition[]): FilterField {
  const api = useApiClient();
  const resolve = useCallback(
    async (ids: string[]) =>
      (
        await Promise.all(
          ids.map((id) =>
            api.get<{ id: string; code?: string; number: string; title: string; client: { code: string } }>(
              `/api/matters/${id}`,
            ),
          ),
        )
      ).flatMap((r) =>
        r.ok ? [{ value: r.data.id, label: matterLabel({ ...r.data, clientCode: r.data.client.code }) }] : [],
      ),
    [api],
  );
  const search = useCallback(
    async (text: string) => {
      const r = await api.get<{ items: LookupItem[] }>(`/api/matters/lookup?limit=10&q=${encodeURIComponent(text)}`);
      return r.ok ? r.data.items.map((m) => ({ value: m.id, label: `${matterLabel(m)} — ${m.clientName}` })) : [];
    },
    [api],
  );
  const options = useResolvedOptions(conditions, key, resolve);
  return { key, label, type: "reference", options, search };
}
