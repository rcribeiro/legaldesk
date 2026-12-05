/**
 * Which preview items the Tenant Admin applies (docs/specs/workflow-templates.md §3.5). Items pair by "view follows edit": an item's
 * `requires` must be applied with it, so ticking it ticks them, and unticking one unticks whatever requires it. A disabled item
 * (a privileged Profile, for a User not acting as the Administrator) is never selected. Pure, so `node --test` runs it.
 */
export type SelectableItem = { id: string; selected: boolean; disabled: string | null; requires: string[] };

export function initialSelection(items: readonly SelectableItem[]): Set<string> {
  return new Set(items.filter((i) => i.selected && !i.disabled).map((i) => i.id));
}

export function toggle(
  items: readonly SelectableItem[],
  selected: ReadonlySet<string>,
  id: string,
  on: boolean,
): Set<string> {
  const byId = new Map(items.map((i) => [i.id, i]));
  const next = new Set(selected);
  if (on) {
    const todo = [id];
    const ticked = new Set<string>();
    while (todo.length) {
      const item = byId.get(todo.pop()!);
      if (!item || ticked.has(item.id)) continue;
      if (item.disabled) return next; // a required item this User can't apply: nothing is ticked
      ticked.add(item.id);
      todo.push(...item.requires);
    }
    for (const t of ticked) next.add(t);
    return next;
  }
  const todo = [id];
  while (todo.length) {
    const current = todo.pop()!;
    if (!next.delete(current) && current !== id) continue;
    for (const item of items) if (item.requires.includes(current) && next.has(item.id)) todo.push(item.id);
  }
  return next;
}

/** The ids sent to apply, in the preview's order. */
export function selectedIds(items: readonly SelectableItem[], selected: ReadonlySet<string>): string[] {
  return items.filter((i) => selected.has(i.id)).map((i) => i.id);
}
