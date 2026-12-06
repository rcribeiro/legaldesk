import { useI18n } from "@/i18n/i18n";

import type { IssueWait } from "./issue-wait";
import { issueWaitMessages } from "./issue-wait-messages";

/** An issue that hasn't ended, said truthfully: queued since when (with why it may not start) or running. */
export function IssueWaitNote({ wait, testId }: { wait: IssueWait; testId: string }) {
  const { m, format, time, dateTime } = useI18n(issueWaitMessages);
  // One polite live region that stays mounted while the issue is followed: polled every 2 s, it is announced only when its words
  // change (queued → a warning → running), never re-read on every poll and never interrupting (no role="alert").
  return (
    <span role="status" aria-live="polite" className="flex flex-col gap-1" data-testid={testId}>
      {wait.status === "running" ? (
        <span className="text-muted-foreground">{m.running}</span>
      ) : (
        <>
          <span className="text-muted-foreground">{format(m.queuedSince, { time: time(wait.since) })}</span>
          {wait.warning && (
            <span
              className="rounded-sm bg-[var(--ds-background-warning-emphasis)] px-2 py-1 text-[var(--ds-foreground-warning)]"
              data-testid={`${testId}-warning`}
            >
              {wait.warning === "busy"
                ? m.busy
                : wait.seenAt
                  ? format(m.silent, { time: dateTime(wait.seenAt) })
                  : m.silentNever}
            </span>
          )}
        </>
      )}
    </span>
  );
}
