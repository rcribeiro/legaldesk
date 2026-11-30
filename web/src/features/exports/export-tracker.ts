import { useSyncExternalStore } from "react";

import type { ExportView } from "./exports";

/**
 * The background Exports this tab follows (the toast with the progress bar, ADR-0048 §7). Kept for the tab's life, so the toast
 * stays while the User opens other pages; the Export itself runs in the worker whatever happens to the tab.
 */
let tracked: ExportView[] = [];
const listeners = new Set<() => void>();

function emit() {
  for (const listener of listeners) listener();
}

export const exportTracker = {
  track(e: ExportView) {
    tracked = [...tracked.filter((t) => t.id !== e.id), e];
    emit();
  },
  update(e: ExportView) {
    if (!tracked.some((t) => t.id === e.id)) return;
    tracked = tracked.map((t) => (t.id === e.id ? e : t));
    emit();
  },
  dismiss(id: string) {
    tracked = tracked.filter((t) => t.id !== id);
    emit();
  },
  subscribe(listener: () => void) {
    listeners.add(listener);
    return () => listeners.delete(listener);
  },
  snapshot: () => tracked,
};

export function useTrackedExports(): ExportView[] {
  return useSyncExternalStore(exportTracker.subscribe, exportTracker.snapshot, exportTracker.snapshot);
}
