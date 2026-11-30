import { useEffect, useState } from "react";

import type { Condition } from "./list-query";

export type FilterOption = { value: string; label: string };

/**
 * The labels of the values a list's conditions chose for one searched reference field (`FilterField.search`), so its chips
 * read "Sócio responsável é AFS · Ana" rather than an id. Resolved with one request for the ids in the URL (`?ids=`), again
 * only when they change.
 */
export function useResolvedOptions(
  conditions: Condition[],
  key: string,
  resolve: (ids: string[]) => Promise<FilterOption[]>,
): FilterOption[] {
  const ids = [
    ...new Set(
      conditions
        .filter((c) => c.field === key && (c.op === "in" || c.op === "notIn"))
        .flatMap((c) => c.value.split(",").filter(Boolean)),
    ),
  ].sort();
  const wanted = ids.join(",");
  const [resolved, setResolved] = useState<{ key: string; options: FilterOption[] }>({ key: "", options: [] });
  useEffect(() => {
    if (!wanted) return;
    let current = true;
    void resolve(wanted.split(",")).then((options) => {
      if (current) setResolved({ key: wanted, options });
    });
    return () => {
      current = false;
    };
  }, [wanted, resolve]);
  return wanted && resolved.key === wanted ? resolved.options : [];
}
