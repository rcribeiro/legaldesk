import { Link } from "react-router";

import { useCurrentUser } from "@/auth/current-user";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { dataIssueMessages, describeIssue, type DataIssue } from "./messages";

/**
 * The open Data Issues of one or more records, shown at the top of their screen (ADR-0028): what is wrong, the value the
 * legacy system had, and what to do. Renders nothing when there is nothing open. `refresh` reloads after a save.
 */
export function DataIssuesNotice({
  records,
  refresh = 0,
}: {
  records: { entity: string; id: string }[];
  refresh?: number;
}) {
  const url = (r?: { entity: string; id: string }) =>
    r ? `/api/data-issues/record/${r.entity}/${r.id}?r=${refresh}` : null;
  const first = useApi<DataIssue[]>(url(records[0]));
  const second = useApi<DataIssue[]>(url(records[1]));
  const { m, format } = useI18n(dataIssueMessages);
  const { user } = useCurrentUser();
  const canMerge = user.roles.includes("tenant-admin");
  const open = [first, second].flatMap((r) => (r.status === "ok" ? r.data : [])).filter((i) => i.status === "Open");
  if (open.length === 0) return null;

  return (
    <section
      role="status"
      aria-labelledby="data-issues-notice"
      className="rounded-lg border border-[var(--ds-border-warning-base)] bg-[var(--ds-background-warning-emphasis)] p-4 text-sm"
      data-testid="data-issues-notice"
    >
      <h2 id="data-issues-notice" className="flex items-center gap-2 font-semibold text-[var(--ds-foreground-warning)]">
        <Icon name="report" /> {format(m.noticeTitle, { count: String(open.length) })}
      </h2>
      <p className="mt-1">{m.noticeIntro}</p>
      <ul className="mt-3 flex flex-col gap-2">
        {open.map((issue) => {
          const { label, help } = describeIssue(m, issue.code);
          return (
            <li key={issue.id}>
              <span className="font-semibold">{label}.</span> {help}
              {issue.legacyValue && (
                <span className="block text-xs">
                  {m.legacyValue}: <span className="font-mono">{issue.legacyValue}</span>
                </span>
              )}
              {canMerge && issue.code === "possible-duplicate" && issue.entity === "person" && (
                <Button asChild size="sm" variant="outline" className="mt-1">
                  <Link to={`/persons/merge?personId=${issue.recordId}`}>
                    <Icon name="merge" size="sm" /> {m.mergeRecords}
                  </Link>
                </Button>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
