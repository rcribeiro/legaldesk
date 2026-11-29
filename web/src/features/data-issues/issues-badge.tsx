import { Badge } from "@/components/ui/badge";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { dataIssueMessages } from "./messages";

/** Marks a list row whose record has open Data Issues (ADR-0028); nothing when there are none. */
export function IssuesBadge({ count }: { count: number }) {
  const { m, format } = useI18n(dataIssueMessages);
  if (count <= 0) return null;
  const text = format(m.issuesCount, { count: String(count) });
  return (
    <Badge tone="warning" data-testid="issues-badge">
      <Icon name="report" size="sm" /> {text}
    </Badge>
  );
}
