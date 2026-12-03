import { Fragment, useState } from "react";
import { Link } from "react-router";

import { RowActionsTrigger, SkeletonRows } from "@/components/list/list-controls";
import { accessMessages } from "@/auth/access-messages";
import type { SortKey } from "@/components/list/list-query";
import { SortableTh } from "@/components/list/sort-filter";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { ebillingMessages } from "@/features/ebilling/messages";
import { useCurrentUser } from "@/auth/current-user";
import { useI18n } from "@/i18n/i18n";

import { IssuesBadge } from "@/features/data-issues/issues-badge";

import { inGraceWindow, matterCode, type TimeEntry } from "./api";
import { ApprovalBadge, RejectionDetails } from "./approval-badge";
import { formatDuration } from "./duration";
import { copyMessages } from "./copy-messages";
import { sharedMessages } from "./shared-messages";
import { timeEntryMessages } from "./messages";

/** A menu item that, when disabled, shows its reason next to the label (docs/ux/reference-patterns.md). */
function ActionItem({
  icon,
  label,
  reason,
  onSelect,
}: {
  icon: string;
  label: string;
  reason: string | null;
  onSelect: () => void;
}) {
  return (
    <DropdownMenuItem disabled={!!reason} onSelect={onSelect}>
      <Icon name={icon} size="sm" /> {label}
      {reason && <span className="text-xs">— {reason}</span>}
    </DropdownMenuItem>
  );
}

/**
 * The week's (or day's) time entries, with the row "Ações" menu and sortable columns (the Professional, Matter and activity
 * type live in other tables, so they don't sort). `entries` is null while loading.
 */
export function TimeEntriesTable({
  entries,
  showProfessional,
  showBillableTime = false,
  showProductiveTime = false,
  sortsByBilling = false,
  onEdit,
  onDuplicate,
  onCopy,
  onCopyToMatters,
  onShare,
  onDelete,
  mayChange,
  mayDelete = mayChange,
  mayRecord = mayChange,
  mayChangeBilledAs,
  isClosed = () => false,
  reclassification = false,
  sort,
  onSort,
  isDefaultSort,
}: {
  entries: TimeEntry[] | null;
  sort: SortKey[];
  onSort: (keys: SortKey[]) => void;
  isDefaultSort: boolean;
  showProfessional: boolean;
  /** Show each entry's Billable Time, read-only (ADR-0053 §1). */
  showBillableTime?: boolean;
  /** Show each entry's Productive Time, read-only (Tenant Setting `timeExpense.showProductiveTime`, with Billable Time). */
  showProductiveTime?: boolean;
  /** Sorting by billing details (Billable Time, billing status) needs `time-entries.view-billing`; otherwise plain headers. */
  sortsByBilling?: boolean;
  /** The Active Profile records this entry's Professional's time (ADR-0036). */
  mayChange: (entry: TimeEntry) => boolean;
  /** Whether the User may delete or duplicate the entry; `mayChange` when not given (Work Group rights differ, ADR-0043). */
  mayDelete?: (entry: TimeEntry) => boolean;
  mayRecord?: (entry: TimeEntry) => boolean;
  /** The Active Profile may change only who this entry is billed as or whether it is billable (a reviewer's correction). */
  mayChangeBilledAs: (entry: TimeEntry) => boolean;
  /** The entry's day is closed by the Cut-off for this User (ADR-0042). */
  isClosed?: (entry: TimeEntry) => boolean;
  /** A Reclassification Window may let this User edit some closed entries (the server decides). */
  reclassification?: boolean;
  onEdit: (entry: TimeEntry) => void;
  onDuplicate: (entry: TimeEntry) => void;
  /** Opens "Copiar para outros dias…" (docs/specs/timesheet-productivity.md §3.2). */
  onCopy: (entry: TimeEntry) => void;
  /** Opens "Copiar para outros casos…" (docs/specs/timesheet-productivity.md §3.4). */
  onCopyToMatters: (entry: TimeEntry) => void;
  /** Opens "Vincular a colegas…" (docs/specs/timesheet-productivity.md §3.10); absent where sharing isn't offered. */
  onShare?: (entry: TimeEntry) => void;
  onDelete: (entry: TimeEntry) => void;
}) {
  const { m, date, format } = useI18n(timeEntryMessages);
  const { today } = useCurrentUser();
  const { m: lm } = useI18n(listMessages);
  const { m: am } = useI18n(accessMessages);
  const { m: cm } = useI18n(copyMessages);
  const { m: sm } = useI18n(sharedMessages);
  const [confirming, setConfirming] = useState<string | null>(null);
  const { m: em } = useI18n(ebillingMessages);
  // The e-billing codes column shows only when some listed entry has codes (ADR-0037), so firms without e-billing never see it.
  const showCodes = !!entries?.some((x) => x.ebilling);
  const productive = showBillableTime && showProductiveTime;
  const columns = (showProfessional ? 10 : 9) + (showCodes ? 1 : 0) + (showBillableTime ? 1 : 0) + (productive ? 1 : 0);

  return (
    <div data-tour="time-entries-list">
      {/* On the Timesheet's data page the region around it scrolls, so its header sticks there. */}
      <Table scroll="page">
        <thead>
          <tr>
            <SortableTh field="workedOn" label={m.date} sort={sort} onSort={onSort} isDefault={isDefaultSort} />
            {showProfessional && <Th>{m.professional}</Th>}
            <Th>{m.matter}</Th>
            <Th>{m.activityType}</Th>
            {showCodes && <Th>{em.codesColumn}</Th>}
            <SortableTh
              field="minutes"
              label={showBillableTime ? m.workedTime : m.time}
              sort={sort}
              onSort={onSort}
              isDefault={isDefaultSort}
              align="right"
            />
            {showBillableTime &&
              (sortsByBilling ? (
                <SortableTh
                  field="billableMinutes"
                  label={m.billableTime}
                  sort={sort}
                  onSort={onSort}
                  isDefault={isDefaultSort}
                  align="right"
                />
              ) : (
                <Th className="text-right">{m.billableTime}</Th>
              ))}
            {productive &&
              (sortsByBilling ? (
                <SortableTh
                  field="productiveMinutes"
                  label={m.productiveTime}
                  sort={sort}
                  onSort={onSort}
                  isDefault={isDefaultSort}
                  align="right"
                />
              ) : (
                <Th className="text-right">{m.productiveTime}</Th>
              ))}
            <Th>{m.narrative}</Th>
            <SortableTh field="billable" label={m.billable} sort={sort} onSort={onSort} isDefault={isDefaultSort} />
            <SortableTh
              field="approvalStatus"
              label={m.approval}
              sort={sort}
              onSort={onSort}
              isDefault={isDefaultSort}
            />
            {sortsByBilling ? (
              <SortableTh
                field="billingStatus"
                label={m.status}
                sort={sort}
                onSort={onSort}
                isDefault={isDefaultSort}
              />
            ) : (
              <Th>{m.status}</Th>
            )}
            <Th>
              <span className="sr-only">{lm.actions}</span>
            </Th>
          </tr>
        </thead>
        <tbody>
          {entries === null ? (
            <SkeletonRows columns={columns} />
          ) : (
            entries.map((x) => {
              const blocked = x.matter.timeEntriesBlocked ? m.matterBlocked : null;
              const permitted = mayChange(x);
              const notPermitted = permitted ? null : am.notPermitted;
              // A Rejected entry's Grace Window opens its own closed day (ADR-0042 §4).
              const periodClosed = isClosed(x) && !inGraceWindow(x.approval) ? m.periodClosedShort : null;
              const deleteNotPermitted = mayDelete(x) ? null : am.notPermitted;
              const approved = x.approval?.status === "Approved" ? m.approvedShort : null;
              const changeReason = x.locked
                ? m.lockedShort
                : (approved ?? blocked ?? deleteNotPermitted ?? periodClosed);
              const editReason = x.locked
                ? m.lockedShort
                : approved
                  ? approved
                  : permitted
                    ? (blocked ?? (reclassification ? null : periodClosed))
                    : mayChangeBilledAs(x)
                      ? null
                      : notPermitted;
              // Duplicating dates the copy today, which a Matter closed before today refuses.
              const closedBeforeToday = x.matter.closed && x.matter.closedOn && x.matter.closedOn < today;
              const duplicateReason =
                (mayRecord(x) ? null : am.notPermitted) ??
                blocked ??
                (closedBeforeToday ? format(m.matterClosedOn, { date: date(x.matter.closedOn!) }) : null);
              return (
                <Fragment key={x.id}>
                  <tr className="hover:bg-muted">
                    <Td className="whitespace-nowrap tabular-nums">{date(x.workedOn)}</Td>
                    {showProfessional && (
                      <Td title={x.professional.name} className="font-semibold">
                        {x.professional.initials}
                      </Td>
                    )}
                    <Td className="max-w-56">
                      <Link
                        to={`/matters/${x.matter.id}`}
                        className="font-semibold text-[var(--ds-foreground-brand)] tabular-nums hover:underline"
                      >
                        {matterCode(x.matter)}
                      </Link>
                      <span className="block truncate text-xs text-muted-foreground" title={x.matter.title}>
                        {x.matter.title}
                      </span>
                    </Td>
                    <Td>{x.activityType.name}</Td>
                    {showCodes && (
                      <Td className="font-mono text-xs whitespace-nowrap" title={x.ebilling?.codeSet ?? ""}>
                        {x.ebilling ? [x.ebilling.task, x.ebilling.activity].filter(Boolean).join(" · ") : ""}
                      </Td>
                    )}
                    <Td className="text-right font-semibold tabular-nums">{formatDuration(x.minutes)}</Td>
                    {showBillableTime && (
                      <Td
                        className="text-right whitespace-nowrap tabular-nums"
                        title={x.billableMinutesSet ? undefined : m.billableFollows}
                      >
                        {x.billableMinutes !== null && formatDuration(x.billableMinutes)}
                        {x.billableMinutes !== null && x.billableMinutes > x.minutes && (
                          <span className="block text-xs text-muted-foreground">{m.aboveWorked}</span>
                        )}
                      </Td>
                    )}
                    {productive && (
                      <Td
                        className="text-right whitespace-nowrap tabular-nums"
                        title={x.productiveMinutesSet ? undefined : m.productiveFollows}
                      >
                        {x.productiveMinutes != null && formatDuration(x.productiveMinutes)}
                      </Td>
                    )}
                    <Td className="max-w-xs">
                      <span className="block truncate" title={x.narrative ?? ""}>
                        {x.narrative ?? ""}
                      </span>
                      {x.approval?.status === "Rejected" && <RejectionDetails approval={x.approval} compact />}
                    </Td>
                    <Td>{x.billable ? m.yes : m.no}</Td>
                    <Td>{x.approval && <ApprovalBadge approval={x.approval} />}</Td>
                    <Td>
                      <span className="flex flex-wrap gap-1">
                        {x.locked && (
                          <Badge title={m.lockedReason}>
                            <Icon name="lock" size="sm" /> {m.locked}
                          </Badge>
                        )}
                        {x.billingStatus === "Billed" && <Badge tone="success">{m.billed}</Badge>}
                        {x.billingStatus === "WrittenOff" && <Badge>{m.writtenOff}</Badge>}
                        {x.copied && <Badge>{cm.copied}</Badge>}
                        <IssuesBadge count={x.openIssues} />
                      </span>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <ActionItem icon="edit" label={m.edit} reason={editReason} onSelect={() => onEdit(x)} />
                          <ActionItem
                            icon="content_copy"
                            label={m.duplicateToday}
                            reason={duplicateReason}
                            onSelect={() => onDuplicate(x)}
                          />
                          <ActionItem
                            icon="date_range"
                            label={cm.copyToDays}
                            reason={mayRecord(x) ? blocked : am.notPermitted}
                            onSelect={() => onCopy(x)}
                          />
                          {onShare && (
                            <ActionItem
                              icon="group_add"
                              label={sm.share}
                              reason={mayRecord(x) ? null : am.notPermitted}
                              onSelect={() => onShare(x)}
                            />
                          )}
                          <ActionItem
                            icon="call_split"
                            label={cm.copyToMatters}
                            reason={mayRecord(x) ? null : am.notPermitted}
                            onSelect={() => onCopyToMatters(x)}
                          />
                          <ActionItem
                            icon="delete"
                            label={m.delete}
                            reason={changeReason}
                            onSelect={() => setConfirming(x.id)}
                          />
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                  {confirming === x.id && (
                    <tr className="bg-muted">
                      <Td colSpan={columns}>
                        <div className="flex flex-wrap items-center gap-2" role="group" aria-label={m.delete}>
                          <span className="mr-auto text-sm">
                            {m.confirmDelete} ({date(x.workedOn)} · {formatDuration(x.minutes)} · {matterCode(x.matter)}
                            )
                          </span>
                          <Button
                            size="sm"
                            autoFocus
                            onClick={() => {
                              setConfirming(null);
                              onDelete(x);
                            }}
                          >
                            <Icon name="delete" size="sm" /> {m.delete}
                          </Button>
                          <Button size="sm" variant="ghost" onClick={() => setConfirming(null)}>
                            {m.cancel}
                          </Button>
                        </div>
                      </Td>
                    </tr>
                  )}
                </Fragment>
              );
            })
          )}
        </tbody>
      </Table>
    </div>
  );
}
