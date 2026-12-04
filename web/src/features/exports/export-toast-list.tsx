import { Link } from "react-router";

import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { exportTracker } from "./export-tracker";
import { isFinal, listName, shortDuration, type ExportView } from "./exports";
import { exportMessages } from "./messages";
import { ProgressBar } from "./progress-bar";

/**
 * The toasts themselves, loaded the first time this tab starts an Export (ExportToasts), so their text and progress bar stay
 * out of the entry bundle.
 */
export function ExportToastList({ tracked }: { tracked: ExportView[] }) {
  const { m, format, count, locale } = useI18n(exportMessages);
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
