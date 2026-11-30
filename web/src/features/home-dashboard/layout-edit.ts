/**
 * Edit mode of the Home Dashboard as pure functions (docs/specs/home-dashboard.md §2, "Edit mode"), so `node --test` runs
 * them: moving, adding, removing and resizing Widgets, and the catalogue search (ignoring case and accents, as the menu).
 */
import { normalize } from "../../shell/nav.ts";
import type { CatalogueItem, LayoutWidget, WidgetSize } from "./api.ts";

export const MAX_WIDGETS = 24;

/** The list with the Widget at `from` moved to `to` (clamped to the list). */
export function move<T>(list: readonly T[], from: number, to: number): T[] {
  const target = Math.max(0, Math.min(list.length - 1, to));
  if (from === target || from < 0 || from >= list.length) return [...list];
  const next = [...list];
  const [item] = next.splice(from, 1);
  next.splice(target, 0, item as T);
  return next;
}

/** Adds a Widget at the end with its default size; refused when it is already there or the dashboard is full. */
export function add(list: readonly LayoutWidget[], item: CatalogueItem): LayoutWidget[] {
  if (list.some((w) => w.key === item.key) || list.length >= MAX_WIDGETS) return [...list];
  return [...list, { key: item.key, size: item.defaultSize, settings: null }];
}

export function remove(list: readonly LayoutWidget[], key: string): LayoutWidget[] {
  return list.filter((w) => w.key !== key);
}

export function resize(list: readonly LayoutWidget[], key: string, size: WidgetSize): LayoutWidget[] {
  return list.map((w) => (w.key === key ? { ...w, size } : w));
}

export function setSetting(list: readonly LayoutWidget[], key: string, name: string, value: string): LayoutWidget[] {
  return list.map((w) => (w.key === key ? { ...w, settings: { ...(w.settings ?? {}), [name]: value } } : w));
}

/** A Widget's setting as stored, or the default the Widget declares. */
export function settingOf(widget: LayoutWidget, item: CatalogueItem | undefined, name: string): string | undefined {
  return widget.settings?.[name] ?? item?.settings.find((s) => s.name === name)?.default;
}

/** Catalogue items whose title or description contains every word typed, ignoring case and accents. */
export function search<T extends { key: string }>(
  items: readonly T[],
  query: string,
  textOf: (item: T) => string,
): T[] {
  const words = normalize(query).split(" ").filter(Boolean);
  if (words.length === 0) return [...items];
  return items.filter((item) => {
    const text = normalize(textOf(item));
    return words.every((w) => text.includes(w));
  });
}

/** True when the edited list differs from the stored one (order, size or settings). */
export function changed(before: readonly LayoutWidget[], after: readonly LayoutWidget[]): boolean {
  const canonical = (l: readonly LayoutWidget[]) =>
    JSON.stringify(l.map((w) => [w.key, w.size, Object.entries(w.settings ?? {}).sort()]));
  return canonical(before) !== canonical(after);
}
