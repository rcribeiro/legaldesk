import { wallClock } from "@/api/problem-text";
import { Badge } from "@/components/ui/badge";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { inGraceWindow, type TimeEntryApproval } from "./api";
import { approvalMessages } from "./approval-messages";

/** An entry's Time Approval as a pill: Aprovado (success), Recusado (warning), Pendente or Reenviado (neutral), with who and when. */
export function ApprovalBadge({ approval }: { approval: TimeEntryApproval }) {
  const { m, format, dateTime } = useI18n(approvalMessages);
  if (approval.status === "Approved")
    return (
      <Badge
        tone="success"
        title={
          approval.approvedBy && approval.approvedAt
            ? format(m.approvedBy, { who: approval.approvedBy, when: dateTime(approval.approvedAt) })
            : undefined
        }
      >
        <Icon name="check_circle" size="sm" /> {m.approved}
      </Badge>
    );
  if (approval.status === "Rejected")
    return (
      <Badge
        tone="warning"
        title={
          approval.rejectedBy && approval.rejectedAt
            ? format(m.rejectedBy, { who: approval.rejectedBy, when: dateTime(approval.rejectedAt) })
            : undefined
        }
      >
        <Icon name="undo" size="sm" /> {m.rejected}
      </Badge>
    );
  return (
    <Badge
      title={approval.resubmittedAt ? format(m.resubmittedOn, { when: dateTime(approval.resubmittedAt) }) : undefined}
    >
      {approval.resubmittedAt ? m.resubmitted : m.pending}
    </Badge>
  );
}

/**
 * Why an entry was rejected and until when it can be fixed: the reasons, the reviewer's note, the worker's response and the
 * end of the Grace Window (the last day, "fim do dia"). `compact` fits under a list row's narrative.
 */
export function RejectionDetails({ approval, compact = false }: { approval: TimeEntryApproval; compact?: boolean }) {
  const { m, format, date } = useI18n(approvalMessages);
  // A migrated rejection may have no date; a resubmitted entry keeps its reasons until the reviewer acts again.
  if (approval.status !== "Rejected" && !approval.resubmittedAt) return null;
  const until = approval.graceUntil ? wallClock(approval.graceUntil, date, m.endOfDay) : null;
  return (
    <span className={compact ? "mt-1 block text-xs text-muted-foreground" : "flex flex-col gap-1 text-sm"}>
      {approval.reasons.length > 0 && (
        <span className="block">
          <span className="font-semibold">{m.reasons}:</span> {approval.reasons.map((r) => r.name).join("; ")}
        </span>
      )}
      {approval.note && (
        <span className="block">
          <span className="font-semibold">{m.note}:</span> {approval.note}
        </span>
      )}
      {approval.response && (
        <span className="block">
          <span className="font-semibold">{m.response}:</span> {approval.response}
        </span>
      )}
      {approval.status === "Rejected" && until && (
        <span className="block font-semibold">
          {format(inGraceWindow(approval) ? m.fixBy : m.fixByEnded, { date: until })}
        </span>
      )}
    </span>
  );
}
