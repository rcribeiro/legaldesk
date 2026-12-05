import { useI18n } from "@/i18n/i18n";

import type { IssueWait } from "./issue-wait";
import { issueWaitMessages } from "./issue-wait-messages";

/** An issue that hasn't ended, said truthfully: queued since when (with why it may not start) or running. */
export function IssueWaitNote({ wait, testId }: { wait: IssueWait; testId: string }) {
  const { m, format, time, dateTime } = useI18n(issueWaitMessages);
  if (wait.status === "running") {
    return (
      <span role="status" className="text-muted-foreground" data-testid={testId}>
        {m.running}
      </span>
    );
  }
  return (
    <span className="flex flex-col gap-1" data-testid={testId}>
      <span role="status" className="text-muted-foreground">
        {format(m.queuedSince, { time: time(wait.since) })}
      </span>
      {wait.warning && (
        <span
          role="alert"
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
    </span>
  );
}
