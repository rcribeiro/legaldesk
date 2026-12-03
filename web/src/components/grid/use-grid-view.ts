import { usePreferences } from "@/shell/preferences-context";

import { isDensity, type Density } from "./grid-model";

/** Stored when every optional column is hidden (an empty value would read as "never chosen"). */
const NONE = "-";

/**
 * A grid's view as the User left it, per kind of grid (docs/specs/prebill-review-ux-v2.md §3: densities and optional columns are
 * User Preferences): `grid.<kind>.density` and `grid.<kind>.columns` (the optional columns shown, in no order). Unknown column ids
 * in a stored value are ignored, so a column removed later does no harm.
 */
export function useGridView(kind: string, optional: readonly string[], defaults: readonly string[] = []) {
  const preferences = usePreferences();
  const densityKey = `grid.${kind}.density`;
  const columnsKey = `grid.${kind}.columns`;
  const stored = preferences.values[densityKey];
  const density: Density = isDensity(stored) ? stored : "compact";
  const raw = preferences.values[columnsKey];
  const shown = new Set(
    raw === undefined ? defaults : raw === NONE ? [] : raw.split(",").filter((id) => optional.includes(id)),
  );
  return {
    density,
    setDensity: (next: Density) => preferences.set(densityKey, next === "compact" ? null : next),
    shown,
    toggle: (id: string, on: boolean) => {
      const next = new Set(shown);
      if (on) next.add(id);
      else next.delete(id);
      const value = optional.filter((c) => next.has(c));
      preferences.set(columnsKey, value.length === 0 ? NONE : value.join(","));
    },
  };
}
