import { useState } from "react";

/**
 * What a keyset list's first page answered (its total and tab counts) while a later page is shown: the API counts on the first
 * page only (ADR-0048), so the page keeps them. `key` is the list's query without its cursor (filters, sort, page size); a new key
 * forgets the old answer. Null when the list was opened at a later page from a link (the pager then shows "51–100").
 */
export function useFirstPage<T>(key: string, value: T | null | undefined): T | null {
  const [kept, setKept] = useState<{ key: string; value: T } | null>(null);
  if (value !== null && value !== undefined && (kept?.key !== key || kept.value !== value)) {
    setKept({ key, value });
  }

  return value ?? (kept?.key === key ? kept.value : null);
}
