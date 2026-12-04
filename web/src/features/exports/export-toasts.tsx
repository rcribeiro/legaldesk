import { lazy, Suspense, useEffect } from "react";

import { useApiClient } from "@/api/http";
import { NOTIFICATIONS_CHANGED } from "@/features/notifications/notification-bell";

import { exportTracker, useTrackedExports } from "./export-tracker";
import { isFinal, type ExportView } from "./exports";

const ExportToastList = lazy(() => import("./export-toast-list").then((m) => ({ default: m.ExportToastList })));

/** How often a running Export's progress is read while the page is visible (Spec §4.3). */
const POLL_MS = 3_000;

/**
 * The toasts of the background Exports this tab started (ADR-0048 §7): a progress bar while it runs, its outcome when it ends,
 * and a link to My Exports. Mounted once in the shell, so it stays while the User opens other pages.
 */
export function ExportToasts() {
  const api = useApiClient();
  const tracked = useTrackedExports();
  const runningIds = tracked
    .filter((e) => !isFinal(e.state))
    .map((e) => e.id)
    .join(",");

  useEffect(() => {
    if (!runningIds) return;
    const timer = window.setInterval(() => {
      if (document.visibilityState !== "visible") return;
      for (const id of runningIds.split(",")) {
        void api.get<ExportView>(`/api/exports/${id}`).then((r) => {
          if (!r.ok) return;
          exportTracker.update(r.data);
          if (isFinal(r.data.state)) window.dispatchEvent(new Event(NOTIFICATIONS_CHANGED));
        });
      }
    }, POLL_MS);
    return () => window.clearInterval(timer);
  }, [api, runningIds]);

  if (tracked.length === 0) return null;
  return (
    <Suspense fallback={null}>
      <ExportToastList tracked={tracked} />
    </Suspense>
  );
}
