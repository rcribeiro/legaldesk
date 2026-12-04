import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { useCurrentUser } from "@/auth/current-user";
import type { EntryCodes } from "@/features/ebilling/api";
import { loadMyProfessional, type MyProfessionalAnswer } from "@/shell/my-professional";

/** Shapes of the Time Entries API (src/Modules/TimeExpense/Api/TimeEntryEndpoints.cs). Dates are yyyy-MM-dd. */
/** A new Time Entry's billable flag when the User may not choose it (TimeEntryRules.DefaultBillable on the server). */
export const DEFAULT_BILLABLE = true;

export type BillingStatus = "Unbilled" | "Billed" | "WrittenOff";

/** Time Approval (ADR-0042 §5): every new entry is Pending; Approved is frozen; Rejected goes back to the worker. */
export type ApprovalStatus = "Pending" | "Approved" | "Rejected";

/** An entry's approval (TimeEntryService.ApprovalView): who and when, the rejection's reasons and note, the resubmission. */
export type TimeEntryApproval = {
  status: ApprovalStatus;
  approvedBy: string | null;
  approvedAt: string | null;
  rejectedBy: string | null;
  rejectedAt: string | null;
  reasons: { id: string; name: string }[];
  note: string | null;
  resubmittedAt: string | null;
  response: string | null;
  /** A Rejected entry's Grace Window ends at this instant (the start of the day after the last day to fix it). */
  graceUntil: string | null;
};

/** Whether a Rejected entry is still in its Grace Window: it may be fixed even in a closed period. */
export const inGraceWindow = (a: TimeEntryApproval | undefined, now = Date.now()) =>
  a?.status === "Rejected" && !!a.graceUntil && Date.parse(a.graceUntil) > now;

export type TimeEntryMatter = {
  id: string;
  /** The Matter Code in the Tenant's format (ADR-0049), e.g. 1023/7. */
  code?: string;
  number: string;
  title: string;
  clientId: string;
  clientCode: string;
  clientName: string;
  closed: boolean;
  closedOn: string | null;
  timeEntriesBlocked: boolean;
};

export type TimeEntry = {
  id: string;
  version: number;
  professional: { id: string; initials: string; name: string };
  /** How time is billed (billed-as, billing status, reviewed, on a Pre-bill): null without `time-entries.view-billing`. */
  billedAs: { id: string; initials: string; name: string } | null;
  matter: TimeEntryMatter;
  activityType: { id: string; name: string };
  workedOn: string;
  /** Worked Time: what the Professional recorded (ADR-0053 §1). */
  minutes: number;
  /**
   * Billable Time: what billing reads; equals `minutes` while it follows the worked time (`billableMinutesSet` false). Null for
   * Users who don't see it (`time-entries.view-billing`, or `time-entries.view-own-billable-time` on their own entries).
   */
  billableMinutes: number | null;
  billableMinutesSet: boolean | null;
  /**
   * Productive Time: what productivity reports count; equals `minutes` while it follows the worked time (`productiveMinutesSet`
   * false), never above it when set here. Null for Users who don't see Billable Time. Shown only with `showProductiveTime`.
   */
  productiveMinutes?: number | null;
  productiveMinutesSet?: boolean | null;
  /** Held for a later Pre-bill until this day (Pre-bill review "Acumular"); null without `time-entries.view-billing`. */
  deferredUntil?: string | null;
  /** Null only on migrated entries that had none (they carry a Data Issue); saving requires one. */
  narrative: string | null;
  note: string | null;
  billable: boolean;
  billingStatus: BillingStatus | null;
  reviewed: boolean | null;
  onPreBill: boolean | null;
  locked: boolean;
  openIssues: number;
  approval: TimeEntryApproval;
  /** "not-covered": no Billing Arrangement bills this Matter's fees in this month (ADR-0045); the entry is saved anyway. */
  warnings?: string[] | null;
  /** The e-billing codes copied onto the entry (ADR-0037 §4); null when its Matter was not e-billed when saved. */
  ebilling?: EntryCodes | null;
  /** Billing Review (ADR-0053 §2): Pending or Reviewed by the Matter's reviewers. */
  billingReview?: { status: BillingReviewStatus; reviewedBy: string | null; reviewedAt: string | null } | null;
  /** A copy of another entry (copy to a date, repeat, copy last week; docs/specs/timesheet-productivity.md §3.2). */
  copied?: boolean;
};

export type BillingReviewStatus = "Pending" | "Reviewed";

/** A Matter's role a reviewer holds (ADR-0053 §3). */
export type MatterReviewRole = "Responsible" | "Reviewer" | "Other";

/** A row of Revisão por caso's Matters list (level 1). */
export type MatterReviewRow = {
  matter: TimeEntryMatter;
  role: MatterReviewRole;
  entries: number;
  workedMinutes: number;
  billableMinutes: number;
  pending: number;
  reviewed: number;
  approvalPending: number;
  rejected: number;
  aboveWorked: boolean;
};

export type MatterReviewPageData = {
  items: MatterReviewRow[];
  /** On the first page only; later pages send null (the screen keeps the first page's counts). */
  counts: { pending: number; reviewed: number } | null;
  next: string | null;
  /** The route is too large for this period without a Client: the screen asks for one or a shorter period. */
  narrowFilter?: boolean;
};

export type MatterEntriesPageData = { items: TimeEntry[]; role: MatterReviewRole | null; next: string | null };

/** One entry's answer to a billing action (ADR-0053 §3.4). */
export type BillingReviewItemResult = {
  id: string;
  ok: boolean;
  code: string | null;
  message: string | null;
  version: number | null;
};

export type TimeEntryPage = {
  items: TimeEntry[];
  /** Counted on the first page only (or with count=true): null on the next ones, which keep the first page's. */
  total: number | null;
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  pageSize: number;
  /** Worked Time of every entry, and Billable Time of the billable ones. */
  totals: { minutes: number; billableMinutes: number | null } | null;
  days?: { date: string; minutes: number }[] | null;
};

/**
 * From the Tenant Settings (ADR-0044): the Billing Increment, the display format, the daily maximum, and the Complementary
 * Time Client (its Matters accept future days) with its Vacation Matter.
 */
export type TimeEntrySettings = {
  incrementMinutes: number;
  display: string;
  maxMinutesPerDay: number;
  complementaryTimeClientId?: string | null;
  vacationMatterId?: string | null;
  /** The Grace Window of Rejected entries, in business days (ADR-0042 §4). */
  rejectedGraceDays?: number;
  /** Productive Time is shown on the Timesheet, Revisão por caso and the Pre-bill (`timeExpense.showProductiveTime`). */
  showProductiveTime?: boolean;
};

/** A Rejection Reason (Administração › Motivos de recusa). */
export type RejectionReason = { id: string; version: number; name: string; active: boolean; legacyId: string | null };

/** A page of the review list (GET /api/time-entries/review): one status, newest day first, by keyset. */
export type ReviewPageData = {
  items: TimeEntry[];
  /** Each status under the filters, and the Pending entries resubmitted with a response ("Com resposta"). */
  counts: { pending: number; rejected: number; approved: number; withResponse: number };
  /** The cursor of the next page; null on the last. */
  next: string | null;
};

/** One entry's answer in a bulk approval. */
export type ApprovalItemResult = {
  id: string;
  ok: boolean;
  status: ApprovalStatus | null;
  code: string | null;
  version: number | null;
};

export type ApprovalChange = {
  /** Quality: approve, reject, undo, resubmit; billing and Pre-bill review actions otherwise (e.g. "set-day", "restore-original"). */
  action: string;
  kind?: "Quality" | "Billing" | "Prebill";
  /** The fields changed, `[{ field, before, after }]`; a Pre-bill review row names the Pre-bill (`field: "prebill"`). */
  changes?: { field: string; before: unknown; after: unknown }[] | null;
  status: ApprovalStatus;
  reasons: string | null;
  text: string | null;
  changedBy: string;
  changedAt: string;
};

/** A Cut-off period (GET /api/time-entries/cutoff/status): its kind, days, and when it closes or closed (ISO instant). */
export type CutoffPeriod = {
  kind: "Monthly" | "SemiMonthly" | "DayOfMonth" | "Weekly" | "RollingBusinessDays";
  from: string;
  to: string;
  closesAt: string;
};

/** The Cut-off for the Timesheet (ADR-0042): the last closed day, the next close, and whether the User is exempt. */
export type CutoffStatus = {
  enabled: boolean;
  exempt: boolean;
  closedThrough: string | null;
  lastClosed: CutoffPeriod | null;
  next: CutoffPeriod | null;
  /** Cut-off Unlocks in force (the User's own, or everyone's when they see everyone's time). */
  unlocks: { professionalId: string; from: string; to: string; until: string }[];
  /** A Reclassification Window lets this User reclassify some closed entries (the server checks which). */
  reclassification: boolean;
  /** The Office whose calendar these dates are counted on (the User's own this month); null: whole-firm and national holidays. */
  officeName?: string | null;
};

/**
 * The first day the date field offers for `professionalId`: the day after the last closed one, or none when the User is
 * exempt or an unlock reopens some of that Professional's older days (validation then checks each day).
 */
export function minOpenDay(status: CutoffStatus | null, professionalId: string | null | undefined): string | undefined {
  if (!status || status.exempt || !status.closedThrough) return undefined;
  if (status.unlocks.some((u) => u.professionalId === professionalId)) return undefined;
  const d = new Date(`${status.closedThrough}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + 1);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
  return d.toISOString().slice(0, 10);
}

/** Whether `day` is closed for `professionalId`: on or before the last closed day, and not reopened by an unlock. */
export function isDayClosed(
  status: CutoffStatus | null,
  professionalId: string | null | undefined,
  day: string,
): boolean {
  if (!status || status.exempt || !status.closedThrough || day > status.closedThrough) return false;
  return !status.unlocks.some((u) => u.professionalId === professionalId && u.from <= day && day <= u.to);
}

export type ActivityType = {
  id: string;
  version: number;
  name: string;
  active: boolean;
  legacyId: string | null;
  /** The Default Narrative (docs/specs/timesheet-productivity.md §3.5). */
  defaultNarrative?: string | null;
  /** Time of this type bills nothing once a Pre-bill reviewer gives it to an entry (LegalDesk 12 ZERA_TEMPO_REVISADO). */
  zeroesBillableTime?: boolean;
  /** Lines of this type keep their time when a reviewer edits a total (LegalDesk 12 "Participação do cliente"). */
  protectedFromTotalEdit?: boolean;
};

export type MyProfessional = { id: string; initials: string; displayName: string | null; person: { name: string } };

/** A Professional the User may act for through Work Groups (`GET /api/professionals/managed`, ADR-0043); their own first. */
export type ManagedProfessional = {
  id: string;
  initials: string;
  name: string;
  displayName: string | null;
  status: "Active" | "Inactive";
  own: boolean;
  rights: ("See" | "Record" | "Change" | "Delete")[];
  leadsAsMember: boolean;
  /** Every period in which the User leads them, with what it allows; `to` is the first day no longer covered. */
  periods: { from: string; to: string | null; rights: ("See" | "Record" | "Change" | "Delete")[] }[];
};

/** Whether `p`'s periods give `right` on `day` (ISO dates compare as text). */
export function rightOn(
  p: ManagedProfessional | undefined,
  right: "See" | "Record" | "Change" | "Delete",
  day: string,
): boolean {
  return !!p?.periods.some((x) => x.from <= day && (x.to === null || day < x.to) && x.rights.includes(right));
}

/**
 * The User's team for time entries (`GET /api/professionals/managed`): `total` counts the User's own Professional too, so a
 * total above 1 means a team. Pages ask only for the count and for the rights behind the rows they show, never the whole team.
 */
const MANAGED = "/api/professionals/managed?purpose=TimeEntries";
export const TEAM_COUNT_PATH = `${MANAGED}&right=See&pageSize=1`;
export const TEAM_RECORD_COUNT_PATH = `${MANAGED}&right=Record&pageSize=1`;
/** The Members the User leads with the right to change their time (Cut-off Unlocks); the User's own is not counted. */
export const TEAM_UNLOCK_COUNT_PATH = `${MANAGED}&right=Change&membersOnly=true&pageSize=1`;
export const TEAM_UNLOCK_SEARCH = `${MANAGED}&right=Change&membersOnly=true&pageSize=8`;
/** The rights over these Professionals (the rows a page shows). */
export const teamRightsPath = (ids: string[]) =>
  `${MANAGED}&right=See&pageSize=500&${ids.map((id) => `ids=${encodeURIComponent(id)}`).join("&")}`;

/** The team's Professionals the User may record for, for the pickers (search appended). */
export const TEAM_RECORD_SEARCH = "/api/professionals/managed?purpose=TimeEntries&right=Record&pageSize=8";
export const TEAM_SEE_SEARCH = "/api/professionals/managed?purpose=TimeEntries&right=See&pageSize=8";

export type ProfessionalOption = { id: string; initials: string; name: string; displayName: string | null };

/** A Matter as the picker and the form need it. */
export type PickedMatter = TimeEntryMatter;

/** The Matter Code (ADR-0049); "clientCode/number" for a Matter read before codes existed. */
export const matterCode = (m: Pick<PickedMatter, "clientCode" | "number"> & { code?: string }) =>
  m.code || `${m.clientCode}/${m.number}`;

/** "code · title", the way LegalDesk 12 users identify a Matter. */
export const matterLabel = (m: Pick<PickedMatter, "clientCode" | "number" | "title"> & { code?: string }) =>
  `${matterCode(m)} · ${m.title}`;

type MatterDetail = {
  id: string;
  code: string;
  number: string;
  title: string;
  status: string;
  closedOn: string | null;
  timeEntriesBlocked: boolean;
  client: { id: string; code: string; name: string };
};

/** Loads one Matter (for ?matterId= and for a closed Matter's close date). */
export async function loadMatter(api: ReturnType<typeof useApiClient>, id: string): Promise<PickedMatter | null> {
  const r = await api.get<MatterDetail>(`/api/matters/${id}`);
  if (!r.ok) return null;
  const m = r.data;
  return {
    id: m.id,
    code: m.code,
    number: m.number,
    title: m.title,
    clientId: m.client.id,
    clientCode: m.client.code,
    clientName: m.client.name,
    closed: m.status === "Closed",
    closedOn: m.closedOn,
    timeEntriesBlocked: m.timeEntriesBlocked,
  };
}

/**
 * The signed-in User's Professional: undefined while loading, null when the User has none (404), "failed" when the question
 * failed (network, 5xx), which a page says as a failure, never as "no Professional".
 */
export function useMyProfessional(): MyProfessionalAnswer<MyProfessional> | undefined {
  const api = useApiClient();
  const { user, tenant } = useCurrentUser();
  const { login } = user;
  const [me, setMe] = useState<MyProfessionalAnswer<MyProfessional> | undefined>(undefined);
  useEffect(() => {
    if (!login) return;
    let current = true;
    // Shared with the menu and the other pages: asked once per app load (a 404 means "no Professional").
    void loadMyProfessional<MyProfessional>(api.get, tenant, login).then((found) => {
      if (current) setMe(found);
    });
    return () => {
      current = false;
    };
  }, [api, tenant, login]);
  return me;
}

export const professionalLabel = (p: { initials: string; displayName?: string | null; name: string }) =>
  `${p.initials} · ${p.displayName || p.name}`;
