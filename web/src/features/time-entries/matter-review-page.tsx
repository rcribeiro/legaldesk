import { useState } from "react";
import { Link, useParams } from "react-router";

import { useApiClient } from "@/api/http";
import { useAccess } from "@/auth/access";
import { useCurrentUser } from "@/auth/current-user";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows, StatusTabs } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { useListUrl } from "@/components/list/use-list-url";
import { DateInput } from "@/components/ui/date-input";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Dialog } from "@/components/ui/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Checkbox, Field, Input, Select, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { ClientPicker, type PickedClient } from "@/features/matters/client-picker";

import {
  matterCode,
  type ActivityType,
  type ApprovalItemResult,
  type PickedMatter,
  type BillingReviewItemResult,
  type ProfessionalOption,
  type RejectionReason,
  type MatterEntriesPageData,
  type MatterReviewPageData,
  type MatterReviewRole,
  type TimeEntry,
  type TimeEntrySettings,
} from "./api";
import { ApprovalBadge } from "./approval-badge";
import { formatDuration, parseDuration, productiveMinutes } from "./duration";
import { matterReviewMessages } from "./matter-review-messages";
import { NO_CODES, type EntryCodeValues } from "@/features/ebilling/api";

import { EbillingFields } from "./ebilling-fields";
import { MatterPicker } from "./matter-picker";
import { ProfessionalPicker } from "./professional-picker";

const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/;
type Tab = "Pending" | "Reviewed" | "";

/** The day after the same day last month (yyyy-MM-dd): the screen opens on one month, so a large route answers at once. */
function oneMonthBefore(today: string): string {
  const d = new Date(`${today}T00:00:00Z`);
  d.setUTCMonth(d.getUTCMonth() - 1);
  d.setUTCDate(d.getUTCDate() + 1);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value (the firm's today, from useCurrentUser), not today
  return d.toISOString().slice(0, 10);
}

/** The period and tab in the address, as both levels read them. */
function usePeriod() {
  const { today } = useCurrentUser();
  const list = useListUrl();
  const { params } = list;
  const from = ISO_DATE.test(params.get("from") ?? "") ? params.get("from")! : oneMonthBefore(today);
  const to = ISO_DATE.test(params.get("to") ?? "") ? params.get("to")! : today;
  const raw = params.get("status");
  const status: Tab = raw === "Reviewed" ? "Reviewed" : raw === "all" ? "" : "Pending";
  return { ...list, from, to, status, after: params.get("after") ?? "" };
}

/**
 * Tempo › Revisão por caso (ADR-0053; docs/specs/time-review-by-matter.md §3.8), level 1: the Matters of the User's route
 * (Responsible Partner, Matter Reviewer, Other Reviewer) with entries in the period, their sums and the two reviews' counts,
 * keyset pages by Matter Code. The server re-reads each Matter's reviewers for every action.
 */
export function MatterReviewPage() {
  const api = useApiClient();
  const { can } = useAccess();
  const { m, format, count } = useI18n(matterReviewMessages);
  const { m: lm } = useI18n(listMessages);
  const { params, go, clearAll, from, to, status, after } = usePeriod();
  const { confirm, dialog } = useConfirm();
  const onlyResponsible = params.get("onlyResponsible") === "true";
  const clientId = params.get("clientId") ?? "";
  const [client, setClient] = useState<PickedClient | null>(null);
  const [refresh, setRefresh] = useState(0);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const query = new URLSearchParams(
    Object.entries({
      from,
      to,
      status,
      after,
      clientId,
      onlyResponsible: onlyResponsible ? "true" : "",
      r: String(refresh),
    }).filter(([, v]) => v),
  ).toString();
  const list = useApi<MatterReviewPageData>(from <= to ? `/api/time-entries/matter-review/matters?${query}` : null);
  const items = list.status === "ok" ? list.data.items : null;
  // The tabs' counts come with the first page; later pages keep them.
  const [counts, setCounts] = useState<{ pending: number; reviewed: number } | null>(null);
  const fresh = list.status === "ok" ? list.data.counts : null;
  // A first page sets them (null on a mass-litigation route: tabs without numbers); later pages keep them.
  if (list.status === "ok" && !after && fresh !== counts) setCounts(fresh); // adjusting state while rendering (React's derived state)
  const narrow = list.status === "ok" && !!list.data.narrowFilter;
  const mayReview = can("time-entries.billing-review");
  const roleLabel = (role: MatterReviewRole) =>
    role === "Responsible" ? m.roleResponsible : role === "Reviewer" ? m.roleReviewer : m.roleOther;
  const change = (changes: Record<string, string>) => go({ after: "", ...changes });

  async function markAll(row: MatterReviewPageData["items"][number]) {
    const matter = `${matterCode(row.matter)} ${row.matter.title}`;
    const ok = await confirm({
      title: m.markAllTitle,
      description: format(m.markAllBody, { count: count(row.pending), matter }),
      confirmLabel: m.markAll,
    });
    if (!ok) return;
    const result = await api.post<{ done: number }>("/api/time-entries/billing-review/matter", {
      matterId: row.matter.id,
      from,
      to,
      expectedPending: row.pending,
    });
    setBanner(
      result.ok
        ? { kind: "ok", text: format(m.markAllDone, { count: count(result.data.done) }) }
        : { kind: "error", text: result.problems[0]?.message ?? result.message },
    );
    setRefresh((r) => r + 1);
  }

  return (
    <section className="flex flex-col gap-4" aria-labelledby="matter-review-heading">
      {dialog}
      <h1 id="matter-review-heading" className="text-xl font-semibold">
        {m.title}
      </h1>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.text}
        </p>
      )}
      <div className="flex flex-wrap items-end gap-3" data-tour="matter-review-filters">
        <Field id="matter-review-from" label={m.from} help={m.fromHelp} quietHelp>
          <DateInput
            value={from}
            max={to}
            onChange={(e) => ISO_DATE.test(e.target.value) && change({ from: e.target.value })}
          />
        </Field>
        <Field id="matter-review-to" label={m.to} help={m.toHelp} quietHelp>
          <DateInput
            value={to}
            min={from}
            onChange={(e) => ISO_DATE.test(e.target.value) && change({ to: e.target.value })}
          />
        </Field>
        <Field id="matter-review-client" label={m.client} help={m.clientHelp} quietHelp className="w-72">
          {clientId ? (
            <Button
              variant="outline"
              onClick={() => {
                setClient(null);
                change({ clientId: "" });
              }}
            >
              <Icon name="close" size="sm" /> {client ? `${client.code} · ${client.name}` : m.client}
            </Button>
          ) : (
            <ClientPicker
              id="matter-review-client"
              label={m.client}
              onPick={(picked) => {
                setClient(picked);
                change({ clientId: picked.id });
              }}
            />
          )}
        </Field>
        <div data-field="matter-review-only-responsible">
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              checked={onlyResponsible}
              aria-describedby="matter-review-only-responsible-help"
              onChange={(e) => change({ onlyResponsible: e.target.checked ? "true" : "" })}
            />
            {m.onlyResponsible}
          </label>
          <p id="matter-review-only-responsible-help" className="sr-only">
            {m.onlyResponsibleHelp}
          </p>
        </div>
      </div>
      <StatusTabs
        value={status === "" ? "all" : status}
        onChange={(value) => change({ status: value })}
        tabs={[
          { value: "Pending", label: m.tabPending, count: counts?.pending },
          {
            value: "Reviewed",
            label: m.tabReviewed,
            count: counts?.reviewed,
            tone: "success",
          },
          {
            value: "all",
            label: m.tabAll,
            count: counts ? counts.pending + counts.reviewed : undefined,
          },
        ]}
      />
      {list.status === "error" && <ListError message={list.message} problems={list.problems} onClear={clearAll} />}
      {narrow ? (
        <p role="status" className="rounded-sm border bg-muted p-3 text-sm">
          <Icon name="filter_alt" className="mr-1 align-[-2px]" />
          {m.narrowFilter}
        </p>
      ) : items && items.length === 0 ? (
        <EmptyState icon="fact_check" title={m.emptyTitle} body={m.emptyBody} />
      ) : (
        <div data-tour="matter-review-list" data-testid="matter-review-list">
          <Table>
            <thead>
              <tr>
                <Th>{m.matter}</Th>
                <Th>{m.role}</Th>
                <Th className="text-right">{m.entries}</Th>
                <Th className="text-right">{m.worked}</Th>
                <Th className="text-right">{m.billable}</Th>
                <Th className="text-right">{m.difference}</Th>
                <Th>{m.pendingReviewed}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {items === null ? (
                <SkeletonRows columns={8} />
              ) : (
                items.map((row) => (
                  <tr key={row.matter.id} className="hover:bg-muted">
                    <Td className="max-w-64">
                      <Link
                        to={`/time-entries/matter-review/${row.matter.id}?${new URLSearchParams({ from, to }).toString()}`}
                        className="font-semibold tabular-nums hover:underline"
                      >
                        {matterCode(row.matter)}
                      </Link>
                      <span
                        className="block truncate text-xs text-muted-foreground"
                        title={`${row.matter.clientName} · ${row.matter.title}`}
                      >
                        {row.matter.clientName} · {row.matter.title}
                      </span>
                    </Td>
                    <Td>{roleLabel(row.role)}</Td>
                    <Td className="text-right tabular-nums">{row.entries}</Td>
                    <Td className="text-right tabular-nums">{formatDuration(row.workedMinutes)}</Td>
                    <Td className="text-right tabular-nums">
                      {formatDuration(row.billableMinutes)}
                      {row.aboveWorked && <span className="block text-xs text-muted-foreground">{m.aboveWorked}</span>}
                    </Td>
                    <Td className="text-right tabular-nums">
                      {formatDuration(Math.abs(row.workedMinutes - row.billableMinutes))}
                    </Td>
                    <Td>
                      <span className="tabular-nums">
                        {row.pending} / {row.reviewed}
                      </span>
                      <span className="flex flex-wrap gap-1">
                        {row.approvalPending > 0 && (
                          <Badge tone="warning">
                            {format(m.approvalPendingCount, { count: count(row.approvalPending) })}
                          </Badge>
                        )}
                        {row.rejected > 0 && (
                          <Badge tone="neutral">{format(m.rejectedCount, { count: count(row.rejected) })}</Badge>
                        )}
                      </span>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem asChild>
                            <Link
                              to={`/time-entries/matter-review/${row.matter.id}?${new URLSearchParams({ from, to }).toString()}`}
                            >
                              <Icon name="list" size="sm" /> {m.open}
                            </Link>
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={!mayReview || row.pending === 0}
                            onSelect={() => void markAll(row)}
                          >
                            <Icon name="done_all" size="sm" /> {m.markAll}
                            {!mayReview && <span className="text-xs">— {m.notPermitted}</span>}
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
      {list.status === "ok" && list.data.next && (
        <Button variant="outline" className="self-start" onClick={() => go({ after: list.data.next! })}>
          {m.more}
        </Button>
      )}
    </section>
  );
}

/**
 * Revisão por caso, level 2: one Matter's entries in the period, newest first, with the billing actions (mark reviewed, undo,
 * Billable Time, billable flag, Narrative) one by one or on the selected ones. Every action is answered per entry.
 */
export function MatterReviewEntriesPage() {
  const { matterId } = useParams();
  const api = useApiClient();
  const { can } = useAccess();
  const { m, format, count, date } = useI18n(matterReviewMessages);
  const { m: lm } = useI18n(listMessages);
  const { go, clearAll, from, to, status, after } = usePeriod();
  const [refresh, setRefresh] = useState(0);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [narrative, setNarrative] = useState<{ entry: TimeEntry; text: string } | null>(null);
  // Review edits (docs/specs/time-review-by-matter.md §3.6): transfer, a new day, and recording on this Matter.
  const [transfer, setTransfer] = useState<{
    entries: TimeEntry[];
    to: PickedMatter | null;
    codes: EntryCodeValues;
  } | null>(null);
  const [newDay, setNewDay] = useState<{ entry: TimeEntry; day: string } | null>(null);
  const [recording, setRecording] = useState<{
    who: ProfessionalOption | null;
    activityTypeId: string;
    day: string;
    time: string;
    narrative: string;
    codes: EntryCodeValues;
  } | null>(null);
  const types = useApi<ActivityType[]>(recording ? "/api/activity-types?active=true" : null);
  const [cut, setCut] = useState<{ entry: TimeEntry; text: string; justification: string } | null>(null);
  // Productive Time (prebill-review.md §3.11): shown only with the Tenant Setting on; edited with edit-productive-time.
  const [productive, setProductive] = useState<{ entry: TimeEntry; text: string } | null>(null);
  const timeSettings = useApi<TimeEntrySettings>("/api/time-entries/settings");
  const showProductive = timeSettings.status === "ok" && !!timeSettings.data.showProductiveTime;
  const increment = timeSettings.status === "ok" ? timeSettings.data.incrementMinutes : 1;
  const [rejecting, setRejecting] = useState<{ entries: TimeEntry[]; reasonIds: string[]; note: string } | null>(null);
  const [billedAs, setBilledAs] = useState<{ entry: TimeEntry; who: ProfessionalOption | null } | null>(null);
  const reasons = useApi<RejectionReason[]>(rejecting ? "/api/rejection-reasons?active=true" : null);
  const query = new URLSearchParams(
    Object.entries({ matterId: matterId ?? "", from, to, status, after, r: String(refresh) }).filter(([, v]) => v),
  ).toString();
  const list = useApi<MatterEntriesPageData>(from <= to ? `/api/time-entries/matter-review/entries?${query}` : null);
  const items = list.status === "ok" ? list.data.items : null;
  const chosen = items?.filter((e) => selected.has(e.id)) ?? [];
  const reasonFor = (code: string | null) => (code ? ((m as Record<string, string>)[`code.${code}`] ?? code) : "");
  const change = (changes: Record<string, string>) => {
    setSelected(new Set());
    go({ after: "", ...changes });
  };

  async function act(
    action: string,
    entries: TimeEntry[],
    values?: (e: TimeEntry) => Record<string, unknown>,
    justification?: string,
  ) {
    setBusy(true);
    setBanner(null);
    const result = await api.post<{ results: BillingReviewItemResult[]; done: number }>(
      "/api/time-entries/billing-review",
      {
        action,
        items: entries.map((e) => ({ id: e.id, version: e.version, ...(values?.(e) ?? {}) })),
        justification: justification || null,
      },
    );
    setBusy(false);
    if (!result.ok) {
      setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
      return false;
    }
    const refused = result.data.results.filter((r) => !r.ok);
    const done = format(m.done, { count: count(result.data.done) });
    const why = [...new Set(refused.map((r) => reasonFor(r.code)))].join("; ");
    setBanner(
      refused.length === 0
        ? { kind: "ok", text: done }
        : {
            kind: result.data.done ? "ok" : "error",
            text: `${result.data.done ? `${done} ` : ""}${format(m.notDone, { count: count(refused.length), reasons: why })}`,
          },
    );
    setSelected(new Set());
    setRefresh((r) => r + 1);
    return refused.length === 0;
  }

  /** Quality actions on the Matter route (ADR-0053 §3, §3.5): approve, reject with reasons, undo; answered per entry. */
  async function approval(
    action: "Approve" | "Reject" | "Undo",
    entries: TimeEntry[],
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
      setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
      return false;
    }
    const refused = result.data.results.filter((r) => !r.ok);
    const done = format(m.done, { count: count(result.data.done) });
    const why = [...new Set(refused.map((r) => reasonFor(r.code)))].join("; ");
    setBanner(
      refused.length === 0
        ? { kind: "ok", text: done }
        : {
            kind: result.data.done ? "ok" : "error",
            text: `${result.data.done ? `${done} ` : ""}${format(m.notDone, { count: count(refused.length), reasons: why })}`,
          },
    );
    setSelected(new Set());
    setRefresh((r) => r + 1);
    return refused.length === 0;
  }

  const mayApprove = can("time-entries.approve") || can("time-entries.approve-any");
  const mayReject = can("time-entries.reject") || can("time-entries.approve-any");
  const mayBilledAs = can("time-entries.change-billed-as");
  const mayTransfer = can("time-entries.transfer");
  const mayEditDay = can("time-entries.edit-day");
  const mayRecord = can("time-entries.record-on-review");

  /** A review edit's answer per entry (transfer or a new day), told in the banner like the billing actions. */
  async function reviewEdit(path: string, body: unknown) {
    setBusy(true);
    setBanner(null);
    const result = await api.post<{ results: BillingReviewItemResult[]; done: number }>(path, body);
    setBusy(false);
    if (!result.ok) {
      setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
      return false;
    }
    const refused = result.data.results.filter((r) => !r.ok);
    const done = format(m.done, { count: count(result.data.done) });
    const why = [...new Set(refused.map((r) => r.message ?? reasonFor(r.code)))].join("; ");
    setBanner(
      refused.length === 0
        ? { kind: "ok", text: done }
        : {
            kind: result.data.done ? "ok" : "error",
            text: `${result.data.done ? `${done} ` : ""}${format(m.notDone, { count: count(refused.length), reasons: why })}`,
          },
    );
    setSelected(new Set());
    setRefresh((r) => r + 1);
    return refused.length === 0;
  }

  async function record() {
    if (!recording?.who || !matterId) return;
    const minutes = parseDuration(recording.time);
    setBusy(true);
    const result = await api.post<TimeEntry>("/api/time-entries", {
      professionalId: recording.who.id,
      matterId,
      activityTypeId: recording.activityTypeId,
      workedOn: recording.day,
      minutes,
      narrative: recording.narrative.trim(),
      ebilling: recording.codes,
      onReview: true,
    });
    setBusy(false);
    if (!result.ok) {
      setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
      return;
    }
    setRecording(null);
    setBanner({ kind: "ok", text: m.recorded });
    setRefresh((r) => r + 1);
  }
  const mayReview = can("time-entries.billing-review");
  const mayCut = can("time-entries.edit-billable-time");
  const mayBillable = can("time-entries.set-billable");
  const mayNarrative = can("time-entries.edit-narrative");
  const mayProductive = can("time-entries.edit-productive-time");
  // What the typed time saves as: rounded up to the Billing Increment, never above the worked time (Durations.ProductiveMinutes).
  const productiveTyped = productive
    ? (() => {
        const typed = parseDuration(productive.text);
        return typed === null ? null : productiveMinutes(typed, increment, productive.entry.minutes);
      })()
    : null;
  const allOnPage = !!items?.length && items.every((e) => selected.has(e.id));
  const reviewed = (e: TimeEntry) => e.billingReview?.status === "Reviewed";
  const why = (e: TimeEntry) => (e.locked ? m.locked : reviewed(e) ? m.reviewedReason : null);

  return (
    <section className="flex flex-col gap-4" aria-labelledby="matter-entries-heading">
      <div>
        <Link
          to={`/time-entries/matter-review?${new URLSearchParams({ from, to }).toString()}`}
          className="text-xs text-muted-foreground hover:underline"
        >
          ← {m.back}
        </Link>
        <h1 id="matter-entries-heading" className="text-xl font-semibold">
          {items?.[0] ? `${matterCode(items[0].matter)} · ${items[0].matter.title}` : m.title}
        </h1>
      </div>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.text}
        </p>
      )}
      <div className="flex flex-wrap items-end gap-3">
        <Field id="matter-entries-from" label={m.from} help={m.fromHelp} quietHelp>
          <DateInput
            value={from}
            max={to}
            onChange={(e) => ISO_DATE.test(e.target.value) && change({ from: e.target.value })}
          />
        </Field>
        <Field id="matter-entries-to" label={m.to} help={m.toHelp} quietHelp>
          <DateInput
            value={to}
            min={from}
            onChange={(e) => ISO_DATE.test(e.target.value) && change({ to: e.target.value })}
          />
        </Field>
      </div>
      <StatusTabs
        value={status === "" ? "all" : status}
        onChange={(value) => change({ status: value })}
        tabs={[
          { value: "Pending", label: m.tabPending },
          { value: "Reviewed", label: m.tabReviewed, tone: "success" },
          { value: "all", label: m.tabAll },
        ]}
      />
      <div className="flex flex-wrap items-center gap-2" data-tour="matter-review-bulk">
        <span className="mr-auto text-sm text-muted-foreground" role="status">
          {format(m.selected, { count: count(chosen.length) })}
        </span>
        <Button
          disabled={busy || chosen.length === 0 || !mayReview}
          title={mayReview ? undefined : m.notPermitted}
          onClick={() => void act("mark-reviewed", chosen)}
        >
          <Icon name="done" /> {m.markReviewed}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayReview}
          title={mayReview ? undefined : m.notPermitted}
          onClick={() => void act("undo", chosen)}
        >
          <Icon name="settings_backup_restore" /> {m.undoReview}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayBillable}
          title={mayBillable ? undefined : m.notPermitted}
          onClick={() => void act("set-billable", chosen, () => ({ billable: false }))}
        >
          <Icon name="money_off" /> {m.markNotBillable}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayBillable}
          title={mayBillable ? undefined : m.notPermitted}
          onClick={() => void act("set-billable", chosen, () => ({ billable: true }))}
        >
          <Icon name="attach_money" /> {m.markBillable}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayApprove}
          title={mayApprove ? undefined : m.approveNotPermitted}
          onClick={() => void approval("Approve", chosen)}
        >
          <Icon name="check" /> {m.approve}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayReject}
          title={mayReject ? undefined : m.rejectNotPermitted}
          onClick={() => setRejecting({ entries: chosen, reasonIds: [], note: "" })}
        >
          <Icon name="undo" /> {m.reject}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayApprove}
          title={mayApprove ? undefined : m.approveNotPermitted}
          onClick={() => void approval("Undo", chosen)}
        >
          <Icon name="settings_backup_restore" /> {m.undoApproval}
        </Button>
        <Button
          variant="outline"
          disabled={busy || chosen.length === 0 || !mayTransfer}
          title={mayTransfer ? undefined : m.notPermitted}
          onClick={() => setTransfer({ entries: chosen, to: null, codes: NO_CODES })}
        >
          <Icon name="drive_file_move" /> {m.transfer}
        </Button>
        <Button
          variant="outline"
          disabled={busy || !mayRecord}
          title={mayRecord ? undefined : m.notPermitted}
          data-tour="matter-review-record"
          onClick={() =>
            setRecording({ who: null, activityTypeId: "", day: to, time: "", narrative: "", codes: NO_CODES })
          }
        >
          <Icon name="more_time" /> {m.recordHere}
        </Button>
      </div>
      {(!mayReview || !mayApprove || !mayReject || !mayBillable || !mayTransfer || !mayRecord) && (
        <p className="text-xs text-muted-foreground" id="matter-review-disabled-reasons">
          {format(m.disabledReasons, {
            actions: [
              !mayReview && m.markReviewed,
              !mayBillable && m.markNotBillable,
              !mayApprove && m.approve,
              !mayReject && m.reject,
              !mayTransfer && m.transfer,
              !mayRecord && m.recordHere,
            ]
              .filter(Boolean)
              .join(", "),
          })}
        </p>
      )}
      {list.status === "error" && <ListError message={list.message} problems={list.problems} onClear={clearAll} />}
      {items && items.length === 0 ? (
        <EmptyState icon="fact_check" title={m.emptyTitle} body={m.emptyBody} />
      ) : (
        <div data-tour="matter-review-entries">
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
                <Th>{m.activity}</Th>
                <Th>{m.narrative}</Th>
                <Th className="text-right">{m.worked}</Th>
                <Th className="text-right">{m.billable}</Th>
                {showProductive && (
                  <Th className="text-right" data-tour="matter-review-productive">
                    {m.productive}
                  </Th>
                )}
                <Th>{m.billableFlag}</Th>
                <Th>{m.quality}</Th>
                <Th>{m.review}</Th>
                <Th>
                  <span className="sr-only">{lm.actions}</span>
                </Th>
              </tr>
            </thead>
            <tbody>
              {items === null ? (
                <SkeletonRows columns={showProductive ? 12 : 11} />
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
                      {x.billedAs && x.billedAs.id !== x.professional.id && (
                        <span
                          className="block text-xs font-normal text-muted-foreground"
                          title={format(m.billedAsMarker, { name: x.billedAs.name })}
                          data-testid="billed-as-marker"
                        >
                          <Icon name="swap_horiz" size="sm" /> {x.billedAs.initials}
                          <span className="sr-only">{format(m.billedAsMarker, { name: x.billedAs.name })}</span>
                        </span>
                      )}
                    </Td>
                    <Td>{x.activityType.name}</Td>
                    <Td className="max-w-xs">
                      <span className="block truncate" title={x.narrative ?? ""}>
                        {x.narrative ?? ""}
                      </span>
                    </Td>
                    <Td className="text-right tabular-nums">{formatDuration(x.minutes)}</Td>
                    <Td className="text-right tabular-nums">
                      <Button
                        variant="ghost"
                        size="sm"
                        disabled={!mayCut || !!why(x)}
                        title={why(x) ?? (mayCut ? undefined : m.notPermitted)}
                        aria-label={format(m.billableTimeLabel, {
                          date: date(x.workedOn),
                          who: x.professional.initials,
                        })}
                        onClick={() =>
                          setCut({ entry: x, text: formatDuration(x.billableMinutes ?? x.minutes), justification: "" })
                        }
                      >
                        {formatDuration(x.billableMinutes ?? x.minutes)}
                      </Button>
                      {(x.billableMinutes ?? x.minutes) > x.minutes && (
                        <span className="block text-xs text-muted-foreground">{m.aboveWorked}</span>
                      )}
                    </Td>
                    {showProductive && (
                      <Td className="text-right tabular-nums">
                        <Button
                          variant="ghost"
                          size="sm"
                          disabled={!mayProductive || !!why(x)}
                          title={why(x) ?? (mayProductive ? undefined : m.notPermitted)}
                          aria-label={format(m.productiveTimeLabel, {
                            date: date(x.workedOn),
                            who: x.professional.initials,
                          })}
                          onClick={() =>
                            setProductive({ entry: x, text: formatDuration(x.productiveMinutes ?? x.minutes) })
                          }
                        >
                          {formatDuration(x.productiveMinutes ?? x.minutes)}
                        </Button>
                      </Td>
                    )}
                    <Td>
                      {x.billable ? (
                        <Icon name="check" label={m.billableFlag} />
                      ) : (
                        <Icon name="remove" label={m.markNotBillable} />
                      )}
                    </Td>
                    <Td>
                      <ApprovalBadge approval={x.approval} />
                    </Td>
                    <Td>
                      <Badge tone={reviewed(x) ? "success" : "neutral"}>
                        {reviewed(x) ? m.reviewed : m.notReviewed}
                      </Badge>
                      {x.locked && <Icon name="lock" className="ml-1" label={m.locked} />}
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem
                            disabled={busy || !mayReview || x.locked}
                            onSelect={() => void act(reviewed(x) ? "undo" : "mark-reviewed", [x])}
                          >
                            <Icon name={reviewed(x) ? "settings_backup_restore" : "done"} size="sm" />{" "}
                            {reviewed(x) ? m.undoReview : m.markReviewed}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={busy || !mayNarrative || !!why(x)}
                            onSelect={() => setNarrative({ entry: x, text: x.narrative ?? "" })}
                          >
                            <Icon name="edit_note" size="sm" /> {m.editNarrative}
                            {why(x) && <span className="text-xs">— {why(x)}</span>}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={busy || !mayBilledAs || !!why(x)}
                            onSelect={() => setBilledAs({ entry: x, who: null })}
                          >
                            <Icon name="person_search" size="sm" /> {m.changeBilledAs}
                            {why(x) && <span className="text-xs">— {why(x)}</span>}
                            {!why(x) && !mayBilledAs && <span className="text-xs">— {m.notPermitted}</span>}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            disabled={busy || !mayEditDay || x.locked || x.approval.status === "Approved"}
                            onSelect={() => setNewDay({ entry: x, day: x.workedOn })}
                          >
                            <Icon name="event" size="sm" /> {m.editDay}
                            {x.approval.status === "Approved" && !x.locked && (
                              <span className="text-xs">— {m.approvedReason}</span>
                            )}
                            {!mayEditDay && <span className="text-xs">— {m.notPermitted}</span>}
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
      {list.status === "ok" && list.data.next && (
        <Button variant="outline" className="self-start" onClick={() => go({ after: list.data.next! })}>
          {m.moreEntries}
        </Button>
      )}
      <Dialog
        open={!!cut}
        onOpenChange={(open) => !open && setCut(null)}
        title={
          cut
            ? format(m.billableTimeLabel, { date: date(cut.entry.workedOn), who: cut.entry.professional.initials })
            : ""
        }
        closeLabel={m.cancel}
        footer={
          cut && (
            <>
              <Button
                variant="ghost"
                onClick={() =>
                  void act("set-billable-time", [cut.entry], () => ({ billableMinutes: null })).then(
                    (ok) => ok && setCut(null),
                  )
                }
              >
                {m.follow}
              </Button>
              <Button
                disabled={busy || parseDuration(cut.text) === null}
                onClick={() =>
                  void act(
                    "set-billable-time",
                    [cut.entry],
                    () => ({ billableMinutes: parseDuration(cut.text) }),
                    cut.justification,
                  ).then((ok) => ok && setCut(null))
                }
              >
                {m.save}
              </Button>
            </>
          )
        }
      >
        {cut && (
          <div className="flex flex-col gap-3">
            <Field id="matter-review-billable" label={m.billable}>
              <Input value={cut.text} onChange={(e) => setCut({ ...cut, text: e.target.value })} />
            </Field>
            <Field id="matter-review-justification" label={m.justification} help={m.justificationHelp}>
              <Input
                value={cut.justification}
                maxLength={2000}
                onChange={(e) => setCut({ ...cut, justification: e.target.value })}
              />
            </Field>
          </div>
        )}
      </Dialog>
      <Dialog
        open={!!productive}
        onOpenChange={(open) => !open && setProductive(null)}
        title={
          productive
            ? format(m.productiveTimeLabel, {
                date: date(productive.entry.workedOn),
                who: productive.entry.professional.initials,
              })
            : ""
        }
        closeLabel={m.cancel}
        footer={
          productive && (
            <>
              <Button
                variant="ghost"
                disabled={busy}
                onClick={() =>
                  void act("set-productive-time", [productive.entry], () => ({ productiveMinutes: null })).then(
                    (ok) => ok && setProductive(null),
                  )
                }
              >
                {m.follow}
              </Button>
              <Button
                disabled={busy || productiveTyped === null}
                onClick={() =>
                  void act("set-productive-time", [productive.entry], () => ({
                    productiveMinutes: productiveTyped,
                  })).then((ok) => ok && setProductive(null))
                }
              >
                {m.save}
              </Button>
            </>
          )
        }
      >
        {productive && (
          <Field
            id="matter-review-productive"
            label={m.productive}
            help={m.productiveHelp}
            error={
              parseDuration(productive.text) !== null && productiveTyped === null
                ? m["code.productive-above-worked"]
                : undefined
            }
          >
            <Input value={productive.text} onChange={(e) => setProductive({ ...productive, text: e.target.value })} />
          </Field>
        )}
      </Dialog>
      <Dialog
        open={!!narrative}
        onOpenChange={(open) => !open && setNarrative(null)}
        title={m.narrativeTitle}
        closeLabel={m.cancel}
        footer={
          narrative && (
            <Button
              disabled={busy || !narrative.text.trim()}
              onClick={() =>
                void act("edit-narrative", [narrative.entry], () => ({ narrative: narrative.text })).then(
                  (ok) => ok && setNarrative(null),
                )
              }
            >
              {m.save}
            </Button>
          )
        }
      >
        {narrative && (
          <Field id="matter-review-narrative" label={m.narrative}>
            <Textarea
              value={narrative.text}
              maxLength={4000}
              rows={6}
              onChange={(e) => setNarrative({ ...narrative, text: e.target.value })}
            />
          </Field>
        )}
      </Dialog>
      <Dialog
        open={!!rejecting}
        onOpenChange={(open) => !open && setRejecting(null)}
        title={m.rejectTitle}
        closeLabel={m.cancel}
        footer={
          rejecting && (
            <Button
              disabled={busy || rejecting.reasonIds.length === 0}
              onClick={() =>
                void approval("Reject", rejecting.entries, {
                  reasonIds: rejecting.reasonIds,
                  note: rejecting.note,
                }).then((ok) => ok && setRejecting(null))
              }
            >
              {m.reject}
            </Button>
          )
        }
      >
        {rejecting && (
          <div className="flex flex-col gap-3">
            <fieldset className="flex flex-col gap-1">
              <legend className="text-xs font-semibold">{m.reasons}</legend>
              {(reasons.status === "ok" ? reasons.data : []).map((r) => (
                <label key={r.id} className="flex items-center gap-2 text-sm">
                  <Checkbox
                    checked={rejecting.reasonIds.includes(r.id)}
                    onChange={(e) =>
                      setRejecting({
                        ...rejecting,
                        reasonIds: e.target.checked
                          ? [...rejecting.reasonIds, r.id]
                          : rejecting.reasonIds.filter((id) => id !== r.id),
                      })
                    }
                  />
                  {r.name}
                </label>
              ))}
            </fieldset>
            <Field id="matter-review-reject-note" label={m.note}>
              <Textarea
                value={rejecting.note}
                maxLength={2000}
                onChange={(e) => setRejecting({ ...rejecting, note: e.target.value })}
              />
            </Field>
          </div>
        )}
      </Dialog>
      <Dialog
        open={!!billedAs}
        onOpenChange={(open) => !open && setBilledAs(null)}
        title={m.changeBilledAs}
        description={m.billedAsHelp}
        closeLabel={m.cancel}
        footer={
          billedAs && (
            <Button
              disabled={busy || !billedAs.who}
              onClick={() =>
                void act("set-billed-as", [billedAs.entry], () => ({ billedAsProfessionalId: billedAs.who!.id })).then(
                  (ok) => ok && setBilledAs(null),
                )
              }
            >
              {m.save}
            </Button>
          )
        }
      >
        {billedAs && (
          <ProfessionalPicker
            label={m.billedAs}
            placeholder={m.billedAs}
            value={billedAs.who}
            onChange={(who) => setBilledAs({ ...billedAs, who })}
          />
        )}
      </Dialog>
      <Dialog
        open={!!transfer}
        onOpenChange={(open) => !open && setTransfer(null)}
        title={m.transfer}
        description={m.transferHelp}
        closeLabel={m.cancel}
        footer={
          transfer && (
            <Button
              disabled={busy || !transfer.to}
              onClick={() =>
                void reviewEdit("/api/time-entries/transfer", {
                  matterId: transfer.to!.id,
                  // The new Matter's e-billing codes when its Profile asks for them (ADR-0037); otherwise each entry keeps its own.
                  ebilling:
                    transfer.codes.phase || transfer.codes.task || transfer.codes.activity ? transfer.codes : null,
                  items: transfer.entries.map((e) => ({ id: e.id, version: e.version })),
                }).then((ok) => ok && setTransfer(null))
              }
            >
              {m.transfer}
            </Button>
          )
        }
      >
        {transfer && (
          <div className="flex flex-col gap-3">
            <Field id="matter-review-transfer" label={m.matter}>
              <MatterPicker
                id="matter-review-transfer"
                value={transfer.to}
                onChange={(to) => setTransfer({ ...transfer, to })}
              />
            </Field>
            <EbillingFields
              matterId={transfer.to?.id ?? null}
              value={transfer.codes}
              onChange={(codes) => setTransfer({ ...transfer, codes })}
              errors={{}}
            />
          </div>
        )}
      </Dialog>
      <Dialog
        open={!!newDay}
        onOpenChange={(open) => !open && setNewDay(null)}
        title={m.editDay}
        closeLabel={m.cancel}
        footer={
          newDay && (
            <Button
              disabled={busy || !ISO_DATE.test(newDay.day)}
              onClick={() =>
                void reviewEdit(`/api/time-entries/${newDay.entry.id}/review-edit`, {
                  version: newDay.entry.version,
                  workedOn: newDay.day,
                }).then((ok) => ok && setNewDay(null))
              }
            >
              {m.save}
            </Button>
          )
        }
      >
        {newDay && (
          <Field id="matter-review-day" label={m.date}>
            <DateInput value={newDay.day} onChange={(e) => setNewDay({ ...newDay, day: e.target.value })} />
          </Field>
        )}
      </Dialog>
      <Dialog
        open={!!recording}
        onOpenChange={(open) => !open && setRecording(null)}
        title={m.recordHere}
        closeLabel={m.cancel}
        footer={
          recording && (
            <Button
              disabled={
                busy ||
                !recording.who ||
                !recording.activityTypeId ||
                !ISO_DATE.test(recording.day) ||
                !parseDuration(recording.time) ||
                !recording.narrative.trim()
              }
              onClick={() => void record()}
            >
              {m.save}
            </Button>
          )
        }
      >
        {recording && (
          <div className="flex flex-col gap-3">
            <ProfessionalPicker
              label={m.professional}
              placeholder={m.professional}
              value={recording.who}
              onChange={(who) => setRecording({ ...recording, who })}
            />
            <Field id="matter-review-record-activity" label={m.activity}>
              <Select
                value={recording.activityTypeId}
                onChange={(e) => setRecording({ ...recording, activityTypeId: e.target.value })}
              >
                <option value="" />
                {(types.status === "ok" ? types.data : []).map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="matter-review-record-day" label={m.date}>
              <DateInput value={recording.day} onChange={(e) => setRecording({ ...recording, day: e.target.value })} />
            </Field>
            <Field id="matter-review-record-time" label={m.worked}>
              <Input
                value={recording.time}
                placeholder="1:30"
                onChange={(e) => setRecording({ ...recording, time: e.target.value })}
              />
            </Field>
            <Field id="matter-review-record-narrative" label={m.narrative}>
              <Textarea
                value={recording.narrative}
                maxLength={4000}
                onChange={(e) => setRecording({ ...recording, narrative: e.target.value })}
              />
            </Field>
            <EbillingFields
              matterId={matterId ?? null}
              value={recording.codes}
              onChange={(codes) => setRecording({ ...recording, codes })}
              errors={{}}
            />
          </div>
        )}
      </Dialog>
    </section>
  );
}
