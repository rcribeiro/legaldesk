import { useState } from "react";
import { Link } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { useCurrentUser } from "@/auth/current-user";
import {
  EmptyState,
  FilterBar,
  ListError,
  RowActionsTrigger,
  SkeletonRows,
  StatusTabs,
} from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { useListUrl } from "@/components/list/use-list-url";
import { DateInput } from "@/components/ui/date-input";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Dialog } from "@/components/ui/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Checkbox, Field, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import {
  matterCode,
  matterLabel,
  professionalLabel,
  TEAM_SEE_SEARCH,
  type ApprovalChange,
  type ApprovalItemResult,
  type ApprovalStatus,
  type PickedMatter,
  type ProfessionalOption,
  type RejectionReason,
  type ReviewPageData,
  type TimeEntry,
  type TimeEntrySettings,
} from "./api";
import { ApprovalBadge, RejectionDetails } from "./approval-badge";
import { approvalMessages } from "./approval-messages";
import { formatDuration } from "./duration";
import { timeEntryMessages } from "./messages";
import { MatterPicker } from "./matter-picker";
import { ProfessionalPicker } from "./professional-picker";

const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;
const STATUSES: ApprovalStatus[] = ["Pending", "Rejected", "Approved"];

/** The first day of the month before `today` (yyyy-MM-dd): the review period the screen opens on. */
function firstOfLastMonth(today: string): string {
  const d = new Date(`${today.slice(0, 7)}-01T00:00:00Z`);
  d.setUTCMonth(d.getUTCMonth() - 1);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
  return d.toISOString().slice(0, 10);
}

/**
 * Tempo › Revisão de horas (ADR-0042 §5; docs/specs/timesheet-policies.md, "Time Approval"): the entries the User may approve
 * in a period (the members they lead in Work Groups for time entries, on the days they led them; everyone's with
 * `time-entries.approve-any`), status tabs with counts, filter chips, keyset pages, and approve / reject (with reasons) / undo
 * for one entry or the selected ones. The server checks every entry again.
 */
export function ReviewPage() {
  const api = useApiClient();
  const { can } = useAccess();
  const { today } = useCurrentUser();
  const { m, format, date, dateTime, count } = useI18n(approvalMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: tm } = useI18n(timeEntryMessages);
  const { params, go, clearAll } = useListUrl();
  const { confirm, dialog } = useConfirm();
  const status = (STATUSES.find((s) => s === params.get("status")) ?? "Pending") as ApprovalStatus;
  const from = ISO_DATE.test(params.get("from") ?? "") ? params.get("from")! : firstOfLastMonth(today);
  const to = ISO_DATE.test(params.get("to") ?? "") ? params.get("to")! : today;
  const professionalId = params.get("professionalId") ?? "";
  const matterId = params.get("matterId") ?? "";
  // "Com resposta": Pending entries the worker resubmitted with a response (only a Pending entry has one).
  const withResponse = params.get("withResponse") === "true" ? "true" : "";
  const after = params.get("after") ?? "";
  const pageSize = Number(params.get("pageSize") ?? "50");
  const [refresh, setRefresh] = useState(0);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [rejecting, setRejecting] = useState<TimeEntry[] | null>(null);
  const [history, setHistory] = useState<TimeEntry | null>(null);
  const [busy, setBusy] = useState(false);
  const [professional, setProfessional] = useState<ProfessionalOption | null>(null);
  const [matter, setMatter] = useState<PickedMatter | null>(null);

  const validPeriod = from <= to;
  const query = new URLSearchParams(
    Object.entries({
      status,
      from,
      to,
      professionalId,
      matterId,
      withResponse,
      after,
      pageSize: String(pageSize),
      r: String(refresh),
    }).filter(([, v]) => v),
  ).toString();
  const list = useApi<ReviewPageData>(validPeriod ? `/api/time-entries/review?${query}` : null);
  const settings = useApi<TimeEntrySettings>("/api/time-entries/settings");
  const graceDays = settings.status === "ok" ? (settings.data.rejectedGraceDays ?? 2) : 2;
  const items = list.status === "ok" ? list.data.items : null;

  // A new page or filter starts with nothing selected (ids of other pages never count: only this page's rows are sent).
  const change = (changes: Record<string, string>) => {
    setSelected(new Set());
    // Only Pending entries carry a response: choosing the filter opens the Pending tab.
    go({ after: "", ...changes, ...(changes.withResponse === "true" ? { status: "Pending" } : {}) });
  };
  const withResponseLabel =
    list.status === "ok"
      ? format(m.withResponseCount, { count: count(list.data.counts.withResponse) })
      : m.withResponse;
  const chosen = items?.filter((e) => selected.has(e.id)) ?? [];
  // Approve and undo need time-entries.approve, reject time-entries.reject (or approve-any for both): the Profile says what,
  // the Work Group whose time (ADR-0036 §11). A disabled action says why.
  const mayApprove = can("time-entries.approve") || can("time-entries.approve-any");
  const mayReject = can("time-entries.reject") || can("time-entries.approve-any");
  const reasonFor = (code: string | null) => (code ? ((m as Record<string, string>)[`code.${code}`] ?? code) : "");

  /** Sends one action for these entries and tells what happened, with the reasons of the ones refused. */
  async function act(
    entries: TimeEntry[],
    action: "Approve" | "Reject" | "Undo",
    reject?: { reasonIds: string[]; note: string },
  ) {
    setBusy(true);
    setBanner(null);
    const result = await api.post<{ results: ApprovalItemResult[]; done: number }>("/api/time-entries/approval", {
      action,
      items: entries.map((e) => ({ id: e.id, version: e.version })),
      ...(reject ?? {}),
    });
    setBusy(false);
    if (!result.ok) {
      setBanner({ kind: "error", text: result.problems.map((p) => reasonFor(p.code)).join(" ") || result.message });
      return false;
    }
    const refused = result.data.results.filter((r) => !r.ok);
    const done = result.data.done;
    const okText =
      action === "Approve"
        ? format(m.doneApproved, { count: count(done) })
        : action === "Reject"
          ? format(m.doneRejected, { count: count(done) })
          : m.doneUndone;
    const why = [...new Set(refused.map((r) => reasonFor(r.code)))].join("; ");
    setBanner(
      refused.length === 0
        ? { kind: "ok", text: okText }
        : {
            kind: done ? "ok" : "error",
            text: `${done ? `${okText} ` : ""}${format(m.notDone, { count: count(refused.length), reasons: why })}`,
          },
    );
    setSelected(new Set());
    setRefresh((r) => r + 1);
    return true;
  }

  async function undo(entries: TimeEntry[]) {
    if (await confirm({ title: m.confirmUndoTitle, description: m.confirmUndoBody, confirmLabel: m.undo }))
      await act(entries, "Undo");
  }

  const tabs = STATUSES.map((s) => ({
    value: s,
    label: s === "Pending" ? m.tabPending : s === "Rejected" ? m.tabRejected : m.tabApproved,
    count:
      list.status === "ok"
        ? list.data.counts[s === "Pending" ? "pending" : s === "Rejected" ? "rejected" : "approved"]
        : undefined,
    tone: s === "Approved" ? ("success" as const) : undefined,
    // Only Pending entries carry a response: with "Com resposta" on, the other tabs have nothing to show.
    disabled: !!withResponse && s !== "Pending",
    title: withResponse && s !== "Pending" ? m.onlyPendingWithResponse : undefined,
  }));
  const allOnPage = !!items?.length && items.every((e) => selected.has(e.id));
  const columns = 9;

  return (
    <section className="flex flex-col gap-4" aria-labelledby="review-heading">
      {dialog}
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto">
          <Link to="/time-entries" className="text-xs text-muted-foreground hover:underline">
            ← {tm.backToTimesheet}
          </Link>
          <h1 id="review-heading" className="text-xl font-semibold">
            {m.title}
          </h1>
        </div>
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
          {banner.text}
        </p>
      )}

      <div className="flex flex-wrap items-end gap-3" data-tour="review-filters">
        <Field id="review-from" label={m.from} help={m.fromHelp} quietHelp>
          <DateInput
            value={from}
            max={to}
            onChange={(e) => ISO_DATE.test(e.target.value) && change({ from: e.target.value })}
          />
        </Field>
        <Field id="review-to" label={m.to} help={m.toHelp} quietHelp>
          <DateInput
            value={to}
            min={from}
            onChange={(e) => ISO_DATE.test(e.target.value) && change({ to: e.target.value })}
          />
        </Field>
        <div className="w-64">
          <ProfessionalPicker
            value={null}
            label={m.filterProfessional}
            placeholder={m.filterProfessional}
            searchPath={can("time-entries.approve-any") ? undefined : TEAM_SEE_SEARCH}
            onChange={(picked) => {
              if (!picked) return;
              setProfessional(picked);
              change({ professionalId: picked.id });
            }}
          />
        </div>
        <div className="w-80">
          <MatterPicker
            value={null}
            onChange={(picked) => {
              if (!picked) return;
              setMatter(picked);
              change({ matterId: picked.id });
            }}
          />
        </div>
        <Button
          variant={withResponse ? "default" : "outline"}
          aria-pressed={!!withResponse}
          data-tour="review-with-response"
          onClick={() => change({ withResponse: withResponse ? "" : "true" })}
        >
          <Icon name="forum" /> {withResponseLabel}
        </Button>
      </div>
      <FilterBar
        filters={[
          {
            key: "professionalId",
            label: m.professional,
            chipOnly: true,
            options: professional ? [{ value: professional.id, label: professionalLabel(professional) }] : [],
          },
          {
            key: "matterId",
            label: m.matter,
            chipOnly: true,
            options: matter ? [{ value: matter.id, label: matterLabel(matter) }] : [],
          },
          {
            key: "withResponse",
            label: m.responseFilter,
            options: [{ value: "true", label: m.withResponse }],
          },
        ]}
        values={{ professionalId, matterId, withResponse }}
        onChange={(changes) => change(changes)}
      />

      <StatusTabs tabs={tabs} value={status} onChange={(value) => change({ status: value })} />

      <div className="flex flex-wrap items-center gap-2" data-tour="review-bulk">
        <span className="mr-auto text-sm text-muted-foreground" role="status">
          {format(m.selected, { count: count(chosen.length) })}
        </span>
        {status === "Pending" ? (
          <>
            <Button
              disabled={busy || chosen.length === 0 || !mayApprove}
              title={mayApprove ? undefined : m.approveNotPermitted}
              onClick={() => void act(chosen, "Approve")}
            >
              <Icon name="check" /> {m.approve}
            </Button>
            <Button
              variant="outline"
              disabled={busy || chosen.length === 0 || !mayReject}
              title={mayReject ? undefined : m.rejectNotPermitted}
              onClick={() => setRejecting(chosen)}
            >
              <Icon name="undo" /> {m.reject}
            </Button>
          </>
        ) : (
          <Button
            variant="outline"
            disabled={busy || chosen.length === 0 || !mayApprove}
            title={mayApprove ? undefined : m.approveNotPermitted}
            onClick={() => void undo(chosen)}
          >
            <Icon name="settings_backup_restore" /> {m.undo}
          </Button>
        )}
      </div>

      {list.status === "error" && <ListError message={list.message} problems={list.problems} onClear={clearAll} />}
      {items && items.length === 0 ? (
        <EmptyState
          icon="fact_check"
          title={m.emptyTitle}
          body={
            list.status === "ok" && !can("time-entries.approve-any") && sumCounts(list.data) === 0
              ? m.emptyNoTeam
              : m.emptyBody
          }
        />
      ) : (
        <div data-tour="review-list">
          <Table>
            <thead>
              <tr>
                <Th>
                  <Checkbox
                    aria-label={m.selectAll}
                    checked={allOnPage}
                    onChange={(e) => setSelected(e.target.checked ? new Set(items?.map((x) => x.id)) : new Set())}
                  />
                </Th>
                <Th>{m.date}</Th>
                <Th>{m.professional}</Th>
                <Th>{m.matter}</Th>
                <Th>{m.activity}</Th>
                <Th className="text-right">{m.time}</Th>
                <Th>{m.narrative}</Th>
                <Th>{m.status}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {items === null ? (
                <SkeletonRows columns={columns} />
              ) : (
                items.map((x) => (
                  <tr key={x.id} className="hover:bg-muted">
                    <Td>
                      <Checkbox
                        aria-label={format(m.selectEntry, { date: date(x.workedOn), who: x.professional.initials })}
                        checked={selected.has(x.id)}
                        onChange={(e) => {
                          const next = new Set(selected);
                          if (e.target.checked) next.add(x.id);
                          else next.delete(x.id);
                          setSelected(next);
                        }}
                      />
                    </Td>
                    <Td className="whitespace-nowrap tabular-nums">{date(x.workedOn)}</Td>
                    <Td title={x.professional.name} className="font-semibold">
                      {x.professional.initials}
                    </Td>
                    <Td className="max-w-56">
                      <span className="font-semibold tabular-nums">{matterCode(x.matter)}</span>
                      <span className="block truncate text-xs text-muted-foreground" title={x.matter.title}>
                        {x.matter.title}
                      </span>
                    </Td>
                    <Td>{x.activityType.name}</Td>
                    <Td className="text-right font-semibold tabular-nums">{formatDuration(x.minutes)}</Td>
                    <Td className="max-w-xs">
                      <span className="block truncate" title={x.narrative ?? ""}>
                        {x.narrative ?? ""}
                      </span>
                      <RejectionDetails approval={x.approval} compact />
                    </Td>
                    <Td>
                      <ApprovalBadge approval={x.approval} />
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          {x.approval.status === "Pending" ? (
                            <>
                              <DropdownMenuItem
                                disabled={busy || x.locked || !mayApprove}
                                onSelect={() => void act([x], "Approve")}
                              >
                                <Icon name="check" size="sm" /> {m.approve}
                                {x.locked && <span className="text-xs">— {m.lockedReason}</span>}
                                {!x.locked && !mayApprove && <span className="text-xs">— {m.approveNotPermitted}</span>}
                              </DropdownMenuItem>
                              <DropdownMenuItem
                                disabled={busy || x.locked || !mayReject}
                                onSelect={() => setRejecting([x])}
                              >
                                <Icon name="undo" size="sm" /> {m.reject}
                                {!x.locked && !mayReject && <span className="text-xs">— {m.rejectNotPermitted}</span>}
                              </DropdownMenuItem>
                            </>
                          ) : (
                            <DropdownMenuItem
                              disabled={busy || x.locked || !mayApprove}
                              onSelect={() => void undo([x])}
                            >
                              <Icon name="settings_backup_restore" size="sm" /> {m.undo}
                              {x.locked && <span className="text-xs">— {m.lockedReason}</span>}
                              {!x.locked && !mayApprove && <span className="text-xs">— {m.approveNotPermitted}</span>}
                            </DropdownMenuItem>
                          )}
                          <DropdownMenuItem onSelect={() => setHistory(x)}>
                            <Icon name="history" size="sm" /> {m.history}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))
              )}
            </tbody>
          </Table>
        </div>
      )}

      <nav className="flex flex-wrap items-center justify-end gap-2 text-sm" aria-label={m.title}>
        <Button variant="outline" size="sm" disabled={!after} onClick={() => change({ after: "" })}>
          {m.firstPage}
        </Button>
        <Button
          variant="outline"
          size="sm"
          disabled={list.status !== "ok" || !list.data.next}
          onClick={() => list.status === "ok" && list.data.next && go({ after: list.data.next })}
        >
          {m.nextPage}
        </Button>
      </nav>

      {rejecting && (
        <RejectDialog
          entries={rejecting}
          graceDays={graceDays}
          busy={busy}
          onCancel={() => setRejecting(null)}
          onReject={async (reasonIds, note) => {
            if (await act(rejecting, "Reject", { reasonIds, note })) setRejecting(null);
          }}
        />
      )}
      {history && <HistoryDialog entry={history} onClose={() => setHistory(null)} dateTime={dateTime} />}
    </section>
  );
}

const sumCounts = (d: ReviewPageData) => d.counts.pending + d.counts.rejected + d.counts.approved;

/** The reasons dialog (DS dialog, never the browser's prompt): at least one active reason and an optional note. */
function RejectDialog({
  entries,
  graceDays,
  busy,
  onCancel,
  onReject,
}: {
  entries: TimeEntry[];
  graceDays: number;
  busy: boolean;
  onCancel: () => void;
  onReject: (reasonIds: string[], note: string) => Promise<void>;
}) {
  const { m, format, count } = useI18n(approvalMessages);
  const reasons = useApi<RejectionReason[]>("/api/rejection-reasons?active=true");
  const [chosen, setChosen] = useState<string[]>([]);
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onCancel()}
      title={format(m.rejectTitle, { count: count(entries.length) })}
      description={format(m.rejectDescription, { days: count(graceDays) })}
      closeLabel={m.close}
      tour="reject-dialog"
      footer={
        <>
          <Button variant="ghost" onClick={onCancel}>
            {m.cancel}
          </Button>
          <Button
            disabled={busy}
            onClick={() => {
              if (chosen.length === 0) return setError(m.reasonsRequired);
              void onReject(chosen, note.trim());
            }}
          >
            <Icon name="undo" /> {m.reject}
          </Button>
        </>
      }
    >
      <fieldset className="flex flex-col gap-2" aria-describedby={error ? "reject-reasons-error" : undefined}>
        <legend className="mb-1 text-sm font-semibold">{m.reasons}</legend>
        {reasons.status === "ok" && reasons.data.length === 0 && <p className="text-sm">{m.noReasons}</p>}
        {reasons.status === "ok" &&
          reasons.data.map((r) => (
            <label key={r.id} className="flex items-center gap-2 text-sm">
              <Checkbox
                checked={chosen.includes(r.id)}
                onChange={(e) => {
                  setError(null);
                  setChosen(e.target.checked ? [...chosen, r.id] : chosen.filter((id) => id !== r.id));
                }}
              />
              {r.name}
            </label>
          ))}
        {error && (
          <p id="reject-reasons-error" role="alert" className="text-xs text-destructive">
            {error}
          </p>
        )}
      </fieldset>
      <Field id="reject-note" label={m.note}>
        <Textarea
          rows={3}
          maxLength={2000}
          placeholder={m.notePlaceholder}
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
      </Field>
    </Dialog>
  );
}

/** An entry's approval history, newest first. */
function HistoryDialog({
  entry,
  onClose,
  dateTime,
}: {
  entry: TimeEntry;
  onClose: () => void;
  dateTime: (iso: string) => string;
}) {
  const { m, format } = useI18n(approvalMessages);
  const rows = useApi<ApprovalChange[]>(`/api/time-entries/${entry.id}/approval-history`);
  const label = (h: ApprovalChange) => {
    const quality: Record<string, string> = {
      approve: m.action_approve,
      reject: m.action_reject,
      undo: m.action_undo,
      resubmit: m.action_resubmit,
    };
    // A billing "undo" is the Billing Review's undo; the quality one keeps its own label.
    const key =
      `history.${h.kind !== "Quality" && h.action === "undo" ? "undo-review-billing" : h.action}` as keyof typeof m;
    const text = h.kind !== "Quality" && key in m ? m[key] : (quality[h.action] ?? (key in m ? m[key] : h.action));
    const prebill = h.kind === "Prebill" ? h.changes?.find((c) => c.field === "prebill")?.after : undefined;
    return prebill === undefined || prebill === null
      ? text
      : `${text} ${format(m["history.onPrebill"], { number: String(prebill) })}`;
  };
  return (
    <Dialog open onOpenChange={(open) => !open && onClose()} title={m.historyTitle} closeLabel={m.close}>
      {rows.status === "ok" && rows.data.length === 0 && <p className="text-sm">{m.historyEmpty}</p>}
      {rows.status === "ok" && (
        <ol className="flex flex-col gap-2 text-sm">
          {rows.data.map((h, i) => (
            <li key={i} className="border-b pb-2 last:border-b-0">
              <span className="font-semibold">{label(h)}</span> · {h.changedBy} · {dateTime(h.changedAt)}
              {h.reasons && (
                <span className="block">
                  {m.reasons}: {h.reasons}
                </span>
              )}
              {h.text && <span className="block text-muted-foreground">{h.text}</span>}
            </li>
          ))}
        </ol>
      )}
    </Dialog>
  );
}
