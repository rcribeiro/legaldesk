import { useEffect } from "react";
import { Link } from "react-router";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { NOTIFICATIONS_CHANGED } from "@/features/notifications/notification-bell";
import { useI18n } from "@/i18n/i18n";

import { exportTracker, useTrackedExports } from "./export-tracker";
import { isFinal, listName, shortDuration, type ExportView } from "./exports";
import { exportMessages } from "./messages";
import { ProgressBar } from "./progress-bar";

/** How often a running Export's progress is read while the page is visible (Spec §4.3). */
const POLL_MS = 3_000;

/**
 * The toasts of the background Exports this tab started (ADR-0048 §7): a progress bar while it runs, its outcome when it ends,
 * and a link to My Exports. Mounted once in the shell, so it stays while the User opens other pages.
 */
export function ExportToasts() {
  const api = useApiClient();
  const tracked = useTrackedExports();
  const { m, format, count, locale } = useI18n(exportMessages);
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
    <div className="fixed right-4 bottom-4 z-40 flex w-[min(24rem,calc(100%-2rem))] flex-col gap-2 print:hidden">
      {tracked.map((e) => {
        const list = listName(e, locale);
        const text =
          e.state === "Ready"
            ? format(m.toastReady, { list, count: count(e.rowsWritten) })
            : e.state === "Failed"
              ? format(m.toastFailed, { list })
              : e.state === "Canceled"
                ? format(m.toastCanceled, { list })
                : format(m.toastRunning, { list });
        return (
          <div
            key={e.id}
            role="status"
            data-testid="export-toast"
            className="flex flex-col gap-2 rounded-lg border bg-card p-3 text-sm text-card-foreground shadow-[var(--ds-elevation-sm)]"
          >
            <div className="flex items-start gap-2">
              <Icon
                name={e.state === "Ready" ? "check_circle" : e.state === "Failed" ? "error" : "downloading"}
                className={
                  e.state === "Ready" ? "text-success" : e.state === "Failed" ? "text-destructive" : "text-primary"
                }
              />
              <span className="mr-auto">{text}</span>
              {isFinal(e.state) && (
                <Button
                  variant="ghost"
                  size="icon"
                  aria-label={m.dismiss}
                  title={m.dismiss}
                  onClick={() => exportTracker.dismiss(e.id)}
                >
                  <Icon name="close" size="sm" />
                </Button>
              )}
            </div>
            {!isFinal(e.state) && (
              <ProgressBar
                percent={e.percent ?? 0}
                label={text}
                text={`${format(m.progress, { percent: e.percent ?? 0, written: count(e.rowsWritten), expected: count(e.rowsExpected) })}${
                  e.state === "Running"
                    ? ` · ${e.secondsLeft != null ? format(m.secondsLeft, { time: shortDuration(e.secondsLeft, locale) }) : m.calculating}`
                    : ""
                }`}
              />
            )}
            <Link to={`/exports?id=${e.id}`} className="self-start text-primary underline-offset-2 hover:underline">
              {m.toastLink}
            </Link>
          </div>
        );
      })}
    </div>
  );
}
