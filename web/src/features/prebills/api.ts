/**
 * Pre-bills and Pre-bill Batches as the API sends them (docs/specs/prebill-emission.md §3.11; src/Modules/Billing/Api/PrebillEndpoints.cs).
 * Money fields are null when the User may not see amounts (`billing.view-amounts`); the browser only displays the server's
 * amounts and never adds them up (spec §4, Browser). Pure: `node --test` runs the helpers.
 */

export type PrebillState =
  | "InReview"
  | "Canceled"
  | "Reviewed"
  | "ReviewedWithRestrictions"
  | "ForwardedDraft"
  | "Issuing"
  | "DraftIssued"
  | "Adjusting"
  | "ForwardedInvoice"
  | "Invoiced";

/**
 * Can be canceled (docs/specs/invoices.md §3.4.2, §3.4.4): still in review, released for a draft invoice or an invoice and not issued,
 * or returned for changes.
 */
export function isCancellablePrebill(state: PrebillState): boolean {
  return isOpenPrebill(state) || state === "ForwardedDraft" || state === "ForwardedInvoice" || state === "Adjusting";
}

/** Still under review: generated, not canceled (a rolled-up *Revisada* Pre-bill goes back to review when a section reopens). */
export function isOpenPrebill(state: PrebillState): boolean {
  return state === "InReview" || state === "Reviewed" || state === "ReviewedWithRestrictions";
}

/** A Matter section's review state (docs/specs/prebill-review.md §3.2). */
export type SectionState = "Pending" | "InReview" | "Returned" | "Concluded" | "ConcludedWithRestrictions";

export const SECTION_STATES: readonly SectionState[] = [
  "Pending",
  "InReview",
  "Returned",
  "Concluded",
  "ConcludedWithRestrictions",
];

/** Not concluded: the reviewer still works on it. */
export function isOpenSection(state: SectionState): boolean {
  return state === "Pending" || state === "InReview" || state === "Returned";
}

/** A section's review as the API sends it: its state, its Section Reviewer (null: *Sem revisor*), and where it stands in its flow. */
export type SectionReview = {
  state: SectionState;
  reviewerId: string | null;
  reviewerInitials: string | null;
  reviewerName: string | null;
  restriction: string | null;
  returnInstruction: string | null;
  /** Sent back with an act; a different one answers 409 `stale`. */
  contentVersion: number;
  step: number | null;
  steps: number;
  hasPrevious: boolean;
  hasNext: boolean;
};

export type SectionAction =
  "conclude" | "reopen" | "return" | "delegate" | "next-reviewer" | "previous-reviewer" | "assume" | "second-review";

/** The review Permissions of the Active Profile: `reviewOwn` lets the Section Reviewer act on their sections (owner, 2026-12-04). */
export type ReviewPermissions = { reviewOwn: boolean; reviewEdit: boolean; delegate: boolean; recall: boolean };

/** Why a section act is unavailable, by its real cause (disabled actions say why); null when it is available. */
export type SectionWhyNot =
  | "notInReview"
  | "concluded"
  | "notConcluded"
  | "noNext"
  | "noPrevious"
  | "alreadyYours"
  | "notRecall"
  | "notDelegate"
  | "notReviewer"
  | "noReviewPermission";

/**
 * Why the User may not do `action` on a section (prebill-review §3.2, §3.13), as the server decides it, or null when they may.
 * `me` is the User's Professional (null when none): a section is theirs when they are its reviewer and their Profile grants
 * `prebills.review-own` (or `review-edit`); a reviewer on record without it is told why (`noReviewPermission`). `can` holds the
 * Permissions.
 */
export function sectionWhyNot(
  action: SectionAction,
  review: SectionReview,
  prebillOpen: boolean,
  can: ReviewPermissions,
  me: string | null,
): SectionWhyNot | null {
  if (!prebillOpen) return "notInReview";
  const open = isOpenSection(review.state);
  const named = me !== null && review.reviewerId === me;
  const own = named && (can.reviewOwn || can.reviewEdit);
  // Still the reviewer on record, but the Profile no longer lets them review: say so rather than "not the reviewer".
  const notReviewer = named ? "noReviewPermission" : "notReviewer";
  const notDelegate = named && !own ? "noReviewPermission" : "notDelegate";
  switch (action) {
    case "conclude":
      return !open ? "concluded" : own || can.reviewEdit ? null : notReviewer;
    case "reopen":
      return open ? "notConcluded" : own || can.reviewEdit ? null : notReviewer;
    case "return":
      return open ? "notConcluded" : can.recall ? null : "notRecall";
    case "delegate":
      return !open ? "concluded" : own || can.delegate ? null : notDelegate;
    case "next-reviewer":
      return !open ? "concluded" : !review.hasNext ? "noNext" : own || can.delegate ? null : notDelegate;
    case "previous-reviewer":
      return !open ? "concluded" : !review.hasPrevious ? "noPrevious" : own || can.delegate ? null : notDelegate;
    case "assume":
      return !open ? "concluded" : named ? "alreadyYours" : can.delegate ? null : "notDelegate";
    case "second-review":
      // On an open section or one just concluded (the Pre-bill still in review): owner decision 2026-12-04.
      return own || can.delegate ? null : notDelegate;
  }
}

const SECTION_ACTIONS: readonly SectionAction[] = [
  "conclude",
  "reopen",
  "return",
  "delegate",
  "next-reviewer",
  "previous-reviewer",
  "assume",
  "second-review",
];

/** What the User may do on a section: every act with no reason against it (see {@link sectionWhyNot}). */
export function sectionActions(
  review: SectionReview,
  prebillOpen: boolean,
  can: ReviewPermissions,
  me: string | null,
): Record<SectionAction, boolean> {
  return Object.fromEntries(
    SECTION_ACTIONS.map((a) => [a, sectionWhyNot(a, review, prebillOpen, can, me) === null]),
  ) as Record<SectionAction, boolean>;
}

/** One step of a section's reviewer flow. */
export type FlowStep = {
  step: number;
  professionalId: string;
  initials: string | null;
  name: string | null;
  current: boolean;
};

export type PrebillBatchState = "Expanding" | "Running" | "Finished" | "Canceled";

export const UNIT_OUTCOMES = [
  "Queued",
  "Running",
  "Generated",
  "NothingToBill",
  "BillingIssues",
  "Failed",
  "SkippedInOtherBatch",
  "Canceled",
] as const;

export type PrebillUnitOutcome = (typeof UNIT_OUTCOMES)[number];

export type PrebillLineKind =
  | "Time"
  | "Instalment"
  | "TimeInFixedFee"
  | "MinimumAdjustment"
  | "ExcessAllowance"
  | "InvoiceCapExcess"
  | "CarriedBalanceDraw"
  | "OverallCapExcess";

export type Ref = { id: string; code: string; name: string };

export type ArrangementRef = Ref & { active: boolean };

export type PrebillRow = {
  id: string;
  number: number;
  state: PrebillState;
  client: Ref | null;
  arrangement: ArrangementRef | null;
  feesFrom: string | null;
  feesTo: string;
  currency: string;
  matters: number;
  lines: number;
  minutes: number;
  feesNet: number | null;
  total: number | null;
  batchId: string | null;
  generatedAt: string;
  generatedBy: string;
  version: number;
  /** On the Minhas revisões tab only: the User's sections to review now in this Pre-bill. */
  mineOpen?: number | null;
  /** An issue of it still queued (no worker took it yet, since when) or running (invoices.md §3.4.5); null when none waits. */
  issue?: { state: "Queued" | "Running"; queuedAt: string } | null;
};

export type PrebillPage = {
  items: PrebillRow[];
  next: string | null;
  pageSize: number;
  /** With the first page only (no `after`). */
  counts: {
    inReview: number;
    canceled: number;
    all: number;
    reviewed: number;
    mineToReview: number;
    /** *Encaminhadas*: both forwarded states, and each one (invoices.md §3.4.5). */
    forwarded: number;
    forwardedDraft: number;
    forwardedInvoice: number;
    draftIssued: number;
    invoiced: number;
  } | null;
};

export type PrebillTotals = { feesGross: number; discounts: number; feesNet: number; expenses: number; total: number };

export type PrebillDiscount = {
  payorId: string | null;
  /** arrangement, matter, payor or invoice (lower case). */
  source: string;
  label: string;
  percent: number | null;
  base: number | null;
  amount: number | null;
  itemised: boolean;
  position: number;
  /** The month whose fees the line discounts (yyyy-MM-01) when the discounts changed between the months billed; null otherwise. */
  month: string | null;
};

/** One section (a Matter on the Pre-bill), as the paged list sends it (docs/specs/prebill-review.md §3.14). */
export type PrebillSectionRow = {
  matterId: string;
  matterCode: string;
  matterTitle: string;
  position: number;
  lines: number;
  minutes: number;
  feesGross: number | null;
  discounts: number | null;
  feesNet: number | null;
  review: SectionReview | null;
};

export type Page<T> = { items: T[]; next: string | null; pageSize: number };

/** A section's part for one Payor, computed by the server when asked (never stored, never summed in the browser). */
export type PrebillSectionPayor = PrebillPayor & {
  discountLines: PrebillDiscount[];
  /** The office that numbers and dates this Payor's documents, frozen at generation (its own, else the arrangement's). */
  billingOfficeId?: string | null;
};

/** One field a line's history row changed (`GET …/lines/{lineId}/history`); a time null followed the Worked Time. */
export type LineHistoryChange = {
  field: string;
  before: string | number | boolean | null;
  after: string | number | boolean | null;
  /** The names of the ids it holds (billed-as, Activity Type, Matter). */
  beforeLabel: string | null;
  afterLabel: string | null;
};

/** One step of a line's history, newest first (prebill-review-ux-v2 §2.4): who changed what, from what to what, on which Pre-bill. */
export type LineHistoryRow = {
  kind: "Quality" | "Billing" | "Prebill";
  action: string;
  status: string;
  reasons: string | null;
  text: string | null;
  changedBy: string;
  /** Who changed it, when they are a Professional; otherwise show `changedBy` (the sign-in name). */
  changedByName?: string | null;
  changedAt: string;
  prebillNumber: number | null;
  /** The act it came from (`edit-total`, `undo`, `prebill-conclude:N`), when not a plain edit. */
  source: string | null;
  changes: LineHistoryChange[];
};

export type PrebillSectionDetail = {
  section: PrebillSectionRow;
  /** The Matter-wide discount lines; a Payor's own discount lines come with its row. */
  discountLines: PrebillDiscount[];
  payors: Page<PrebillSectionPayor>;
  /** The reviewer flow, in order (LegalDesk 12's *Fluxo de revisão*). */
  flow: FlowStep[];
  concludedBy: string | null;
  concludedAt: string | null;
  returnedBy: string | null;
  returnedAt: string | null;
  /** Every line of the section, non-billable ones included: the lines grid's length. */
  lineRows: number;
  /** Where the flow came from at generation (ADR-0060): the first source that gave someone who may review. */
  reviewerOrigin?: ReviewerOrigin;
};

/** Where a section's reviewer flow came from (glossary: Reviewer Origin; ADR-0060). */
export type ReviewerOrigin = "Matter" | "ParentMatter" | "Arrangement" | "Client" | "FirmDefault" | "None";

/** The sections per state on the summary (prebill-review §3.15 cards). */
export type SectionCounts = {
  pending: number;
  inReview: number;
  returned: number;
  concluded: number;
  concludedWithRestrictions: number;
  withoutReviewer: number;
  mineOpen: number;
  mine: number;
};

/** One Payor's part of one Matter (the Pagadores tab, a Payor opened). */
export type PrebillPayorMatter = {
  matterId: string;
  matterCode: string;
  matterTitle: string;
  position: number;
  gross: number | null;
  discounts: number | null;
  net: number | null;
};

/** One Payor opened: its terms as the snapshot keeps them, and its Invoice Contacts named. */
export type PrebillPayorDetail = {
  payor: PrebillPayor;
  terms: SnapshotPayor | null;
  contacts: { contactId: string; personId: string; name: string | null; primary: boolean }[];
};

/**
 * A row of the per-Professional summary (prebill-review-ux-v2 §3.1): `minutes` is the Billable Time ("Revisado"), `workedMinutes` the
 * Worked Time; `value` and `workedValue` are at the row's rate in the Pre-bill's currency; `share` the percent of the total (of the value
 * with amounts, of the Billable Time without). Rate and amounts null without `billing.view-amounts`.
 */
export type PrebillProfessional = {
  professionalId: string;
  initials: string | null;
  name: string | null;
  categoryId: string | null;
  categoryName: string | null;
  rate: number | null;
  rateCurrency: string | null;
  lines: number;
  minutes: number;
  workedMinutes: number;
  value: number | null;
  workedValue: number | null;
  share: number | null;
};

/** The summary's totals over every row of the Pre-bill, sent with each page; `rows`: how many rows (the Export's). */
export type PrebillProfessionalTotals = {
  rows: number;
  lines: number;
  minutes: number;
  workedMinutes: number;
  value: number | null;
  workedValue: number | null;
  /** Under a filter only: the kept rows' shares summed (absent: 100 %). */
  share?: number | null;
};

/** A Payor's totals on the Pre-bill (`prebill_payor_total`): share and own discount are terms; amounts null without the Permission. */
export type PrebillPayor = {
  position: number;
  payorId: string;
  personId: string | null;
  name: string | null;
  share: number | null;
  ownDiscountPercent: number | null;
  gross: number | null;
  discounts: number | null;
  net: number | null;
  /** The currency of this Payor's invoices when it isn't the Pre-bill's (its override), with the net in it at the frozen rate. */
  currency?: string | null;
  netInCurrency?: number | null;
  rate?: number | null;
};

/**
 * An Exchange Rate the Pre-bill used, frozen on it ("Câmbio da pré-fatura", billing-methods-m3b.md §3.4): "1 from = rate to", the day of
 * the rate (the day before the Pre-bill was generated, or the last Business Day before it with a rate) and where it came from.
 */
export type PrebillExchangeRate = {
  from: string;
  to: string;
  rate: number;
  referenceDate: string;
  rateDate: string;
  source: "Ptax" | "Tenant" | "Legacy";
  bulletin: string | null;
  inverted: boolean;
  lookbackDays: number;
};

/** The day before an ISO date: the day whose rate a Pre-bill asks for first. */
export function previousDay(iso: string): string {
  const d = new Date(`${iso.slice(0, 10)}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() - 1);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, in UTC on both ends
  return d.toISOString().slice(0, 10);
}

/** A line's amount in the Pre-bill's currency: a line in another currency carries the rate as its factor (time is rounded per group). */
export function convertedValue(value: number, factor: number): number {
  return Math.round((value * factor + Number.EPSILON) * 100) / 100;
}

/** A Payor's name, or `unnamed(position)` ("Pagador 3") when its Person is unknown. */
export function payorLabel(
  payor: Pick<PrebillPayor, "name" | "position">,
  unnamed: (position: number) => string,
): string {
  return payor.name || unnamed(payor.position);
}

export type SnapshotOrigin = { origin: string };

/** One Payor as the snapshot keeps it (spec §3.3): terms resolved to effective values, each with its origin. */
export type SnapshotPayor = {
  payorId: string;
  personId: string;
  position: number;
  share: number;
  poNumber?: string | null;
  overrides?: {
    currency?: SnapshotOrigin & { currencyCode?: string | null };
    invoiceLanguage?: SnapshotOrigin & { language?: string | null };
    coverLetterLanguage?: SnapshotOrigin & { language?: string | null };
    discount?: SnapshotOrigin & { percent?: number | null };
  };
  invoiceContacts?: { contactId: string; primary: boolean; personId: string }[];
};

export type PrebillSnapshot = {
  code?: string;
  name?: string;
  method?: string | null;
  currency?: string;
  payors?: SnapshotPayor[];
};

export type Prebill = {
  id: string;
  number: number;
  state: PrebillState;
  client: Ref | null;
  arrangement: ArrangementRef | null;
  feesFrom: string | null;
  feesTo: string;
  itemKinds: string[];
  currency: string;
  billingAttorneyId: string | null;
  billingOfficeId: string | null;
  totals: PrebillTotals | null;
  matters: number;
  lines: number;
  minutes: number;
  valuesChanged: boolean;
  valuesChangedBy: number | null;
  snapshot: PrebillSnapshot | null;
  engineVersion: string;
  /** Payors in the snapshot. */
  payors: number;
  /** The first 10 Payors by net (by position without amounts). */
  topPayors: PrebillPayor[];
  billingIssueIds: string[];
  batchId: string | null;
  generatedBy: string;
  generatedAt: string;
  canceledBy: string | null;
  canceledAt: string | null;
  cancelReason: string | null;
  version: number;
  sectionStates: SectionCounts | null;
  /** docs/specs/invoices.md §3.4.1: the entries' status after an act; `progress` (0-99) while `done` < `generation`. */
  itemStatus?: { generation: number; done: number; progress: number | null } | null;
  /** Its lines carry the Time Entry's facts the entries' filter reads (step 8b2a); false on Pre-bills generated before. */
  lineFacts?: boolean;
  /** Its sections carry the names the navigator sorts by on the server (step 8b2c); false on older Pre-bills. */
  sectionNames?: boolean;
};

export type PrebillLine = {
  id: string;
  kind: PrebillLineKind;
  sourceId: string;
  matterId: string;
  /** The section's position: the lines of a section are read by it (prebill-review §4). */
  matterPosition: number;
  day: string;
  billedAsId: string | null;
  /** The billed-as Professional, "initials · name"; null when unknown. */
  billedAs: string | null;
  /** Read from the Time Entry (locked while on the Pre-bill); null on instalment lines. */
  narrative: string | null;
  activityType: string | null;
  categoryId: string | null;
  invoiceCategoryId: string | null;
  minutes: number | null;
  rate: number | null;
  rateCurrency: string | null;
  value: number | null;
  factor: number;
  /** "Approval/BillingReview", e.g. "Approved/Reviewed". */
  reviewState: string | null;
  /**
   * JSON. Instalment lines: number, reference ("yyyy-MM-dd/yyyy-MM-dd"), baseValue, description, and correctedValue: the corrected value
   * the instalment held before this Pre-bill (a migrated one, or none), given back if it is cancelled. A corrected line (instalment,
   * minimum or allowance) also has `correction`, the trace ({@link correctionOf}). Minimum, allowance and cap lines: their period and terms.
   */
  instalment: string | null;
  /** In the totals, or kept visible out of them (non-billable on this Pre-bill, struck through). */
  state: "Billable" | "NonBillable";
  /** Differs from its originals now (prebill-review-ux-v2 §8): `changedFields` names what, and the originals are set. */
  edited: boolean;
  /** Which fields differ from the originals now, a bitmask of {@link CHANGED} (left out when not edited). */
  changedFields?: number;
  /** The Billable Time stored on the entry when the line joined (null: it followed the Worked Time); only when edited. */
  originalMinutes: number | null;
  /** The line's value when it joined; only when edited, with amounts. */
  originalValue: number | null;
  /** The other originals of an edited line (left out otherwise, to keep pages small), for the "era …" hints. */
  originalBillable?: boolean | null;
  originalBilledAsId?: string | null;
  /** The original billed-as Professional, "initials · name". */
  originalBilledAs?: string | null;
  originalDay?: string | null;
  originalActivityTypeId?: string | null;
  /** The Productive Time stored when the line joined (absent: it followed the Worked Time). */
  originalProductiveMinutes?: number | null;
  workedMinutes: number | null;
  productiveMinutes: number | null;
  billable: boolean | null;
  activityTypeId: string | null;
  /** Who did the work (the billed-as Professional may differ). */
  professionalId: string | null;
  /** Who did the work, "initials · name" (the grid shows "por …" when it isn't the billed-as Professional). */
  workedBy: string | null;
  /** The entry's version, sent back with an edit. */
  entryVersion: number | null;
  /** The entry's Activity Type bills no time: time edits are refused. */
  activityZeroesTime: boolean;
};

/**
 * The review grid's combobox choices for a Pre-bill (`GET /api/prebills/{id}/edit-choices`, prebill-review-ux-v2 §4.1): the active
 * Activity Types and the active Professionals a line may be billed as, with their Category in the month the fees end. Read once per
 * Pre-bill; the edit checks each choice again.
 */
export type EditChoices = {
  activityTypes: { id: string; name: string; zeroesBillableTime: boolean }[];
  professionals: { id: string; initials: string; name: string; categoryId: string | null }[];
};

/**
 * One page of lines. `partial` (Descrição, step 8b2b): the server stopped at its 5 s budget before the page was full, and `next` goes
 * on filling it. `previous` (a page read from the end, `last=` or `before=`): the cursor of the page before it, absent at the start.
 */
export type PrebillLinePage = {
  items: PrebillLine[];
  next: string | null;
  pageSize: number;
  partial?: boolean;
  previous?: string;
};

/**
 * The lines grid's totals row with no filter (prebill-review-ux-v2 §2.5): `rows` counts every line shown (non-billable ones too);
 * `lines`, `minutes` and `value` (null without amounts) are the stored totals of the lines in the totals; `sections` gives each
 * section's rows, so Todos os casos places its header rows.
 */
export type LinesSummary = {
  rows: number;
  lines: number;
  minutes: number;
  value: number | null;
  sections: { position: number; rows: number }[];
  /** Under a filter: the sum took longer than its 5 s timeout; refine the filter. */
  unavailable?: boolean;
  /**
   * Descrição (step 8b2b, one section): this answer counts the section up to `after` (null when it read it all). Its counts are this
   * part's; its `value` is the whole walk's so far, rounded once by the server.
   */
  walk?: { after: string | null };
};

/** The summary of these sections ("1,2,3"), or of every section with none. */
export function summaryPath(prebillId: string, positions: readonly number[] | null): string {
  const base = `/api/prebills/${prebillId}/lines/summary`;
  return positions === null ? base : `${base}?positions=${positions.join(",")}`;
}

/** Every kind of Pre-bill event the server writes (`PrebillEventKind`), in its order: the Histórico filter offers them all. */
export const PREBILL_EVENT_KINDS = [
  "Generated",
  "ValuesChanged",
  "Canceled",
  "Instruction",
  "SectionConcluded",
  "SectionReopened",
  "SectionReturned",
  "ReviewerChanged",
  "RolledUp",
  "Edited",
  "Forwarded",
  "Recalled",
  "ReturnedToReview",
  "Issuing",
  "DraftsIssued",
  "IssueFailed",
  "DraftsCanceled",
  "SecondReviewRequested",
  "InvoicesIssued",
  "ApprovalSkipped",
] as const;

export type PrebillEvent = {
  kind: (typeof PREBILL_EVENT_KINDS)[number];
  at: string;
  by: string;
  version: number;
  reason: string | null;
  detail: string | null;
  /** The event's id: a stable key for the list. */
  id: string;
};

/** The history, newest first, by keyset (prebill-review §3.14). */
export type PrebillEventPage = { items: PrebillEvent[]; next: string | null; pageSize: number };

export type PrebillBatch = {
  id: string;
  number: number;
  state: PrebillBatchState;
  criterion: "Arrangements" | "Clients" | "All";
  selection: string[];
  feesFrom: string | null;
  feesTo: string;
  itemKinds: string[];
  parentId: string | null;
  requestedBy: string;
  requestedAt: string;
  finishedAt: string | null;
  canceledBy: string | null;
  outcomes: Partial<Record<PrebillUnitOutcome, number>>;
  units: number;
  weight: number;
  weightDone: number;
  notCoveredIssues: number;
  /** Sections of this batch's Pre-bills that reached nobody who may review (ADR-0060 §3). */
  sectionsWithoutReviewer?: number;
};

export type PrebillBatchRow = Pick<
  PrebillBatch,
  | "id"
  | "number"
  | "state"
  | "criterion"
  | "feesFrom"
  | "feesTo"
  | "parentId"
  | "requestedBy"
  | "requestedAt"
  | "finishedAt"
  | "outcomes"
  | "units"
  | "weight"
  | "weightDone"
>;

export type PrebillBatchPage = {
  items: PrebillBatchRow[];
  next: string | null;
  pageSize: number;
  /** With the first page only. */
  counts: { running: number; finished: number; canceled: number; all: number } | null;
};

export type PrebillUnit = {
  id: string;
  arrangement: ArrangementRef | null;
  clientId: string;
  outcome: PrebillUnitOutcome;
  weight: number;
  attempts: number;
  prebillId: string | null;
  prebillNumber: number | null;
  otherBatchId: string | null;
  errorCode: string | null;
  note: string | null;
  issues: number;
  /** Sections of this unit's Pre-bill that reached nobody who may review (ADR-0060 §3). */
  sectionsWithoutReviewer?: number;
  finishedAt: string | null;
};

export type PrebillUnitPage = { items: PrebillUnit[]; next: string | null; pageSize: number };

/** What `POST /api/prebill-batches` takes in milestone 2: one criterion, the fees period ("up to" required), fees only. */
export type StartBatch = {
  arrangementIds?: string[];
  clientIds?: string[];
  all?: boolean;
  feesFrom?: string | null;
  feesTo: string;
  itemKinds: ["Fees"];
};

/** A batch still working: the page polls it (spec §3.10, every 5 s). */
export function isBatchActive(state: PrebillBatchState): boolean {
  return state === "Expanding" || state === "Running";
}

/**
 * How a batch ended, in the words of docs/specs/prebill-batches.md §5: done, done with Billing Issues, done with failures, or
 * canceled; still working while active.
 */
export function batchSummary(
  batch: Pick<PrebillBatch, "state" | "outcomes">,
): "preparing" | "running" | "done" | "done-with-issues" | "done-with-failures" | "canceled" {
  if (batch.state === "Expanding") return "preparing";
  if (batch.state === "Running") return "running";
  if (batch.state === "Canceled") return "canceled";
  if ((batch.outcomes.Failed ?? 0) > 0) return "done-with-failures";
  if ((batch.outcomes.BillingIssues ?? 0) > 0) return "done-with-issues";
  return "done";
}

/** Percent done by weight (items counted at expansion), 0–100, whole; a batch without weight is done when it ended. */
export function batchProgress(batch: Pick<PrebillBatch, "state" | "weight" | "weightDone">): number {
  if (batch.weight <= 0) return isBatchActive(batch.state) ? 0 : 100;
  return Math.min(100, Math.floor((batch.weightDone * 100) / batch.weight));
}

/** "Reprocessar falhas" has something to take: units that failed or ended with Billing Issues (ADR-0047 §12). */
export function canRerun(batch: Pick<PrebillBatch, "state" | "outcomes">): boolean {
  return !isBatchActive(batch.state) && (batch.outcomes.Failed ?? 0) + (batch.outcomes.BillingIssues ?? 0) > 0;
}

/**
 * Keyset pages kept as a stack of cursors (spec §4, Browser): the current page's cursor is the last; "Próximas" pushes the
 * page's `next`, "Anteriores" pops. Only one page is ever held.
 */
export type CursorStack = readonly string[];

export const cursorStack = {
  current: (stack: CursorStack): string | undefined => stack.at(-1),
  next: (stack: CursorStack, next: string | null): CursorStack => (next ? [...stack, next] : stack),
  previous: (stack: CursorStack): CursorStack => stack.slice(0, -1),
  hasPrevious: (stack: CursorStack): boolean => stack.length > 0,
};

/** The two review badges of a time line: "Approved/Reviewed" → approval and Billing Review states. */
export function reviewStates(value: string | null): { approval: string | null; billingReview: string | null } {
  if (!value) return { approval: null, billingReview: null };
  const [approval = "", billingReview = ""] = value.split("/");
  return { approval: approval || null, billingReview: billingReview || null };
}

/** A minimum-fee adjustment line's period (yyyy-MM-dd/yyyy-MM-dd) and calculation from its JSON, or null when unreadable. */
export function minimumOf(
  value: string | null,
): { period: string | null; variant: string | null; late: boolean } | null {
  if (!value) return null;
  try {
    const parsed = JSON.parse(value) as { period?: unknown; variant?: unknown; late?: unknown };
    return {
      period: typeof parsed.period === "string" ? parsed.period : null,
      variant: typeof parsed.variant === "string" ? parsed.variant : null,
      late: parsed.late === true,
    };
  } catch {
    return null;
  }
}

/** An instalment line's description from its JSON, or null when absent or unreadable. */
export function instalmentOf(
  value: string | null,
): { number: number | null; reference: string | null; description: string | null } | null {
  if (!value) return null;
  try {
    const parsed = JSON.parse(value) as {
      number?: unknown;
      reference?: unknown;
      description?: unknown;
      Description?: unknown;
    };
    const description = parsed.description ?? parsed.Description;
    return {
      number: typeof parsed.number === "number" ? parsed.number : null,
      reference: typeof parsed.reference === "string" ? parsed.reference : null,
      description: typeof description === "string" && description ? description : null,
    };
  } catch {
    return null;
  }
}

/**
 * How a fixed amount was corrected ("Memória da correção", billing-methods-m3b.md §3.3), from an instalment's or a minimum/allowance
 * line's JSON: the index (or rate pair), the base, the factor, the corrected amount and the months used with their values.
 */
export type CorrectionTrace = {
  kind: "index" | "conversionTable";
  index: string | null;
  base: number;
  factor: number;
  corrected: number;
  months: { month: string; rate: number }[];
  rateAtBase: number | null;
  rateAtTarget: number | null;
  /** The fixed fee's currency, which base and corrected are in. */
  currency: string | null;
};

export function correctionOf(value: string | null): CorrectionTrace | null {
  if (!value) return null;
  try {
    const c = (JSON.parse(value) as { correction?: Partial<CorrectionTrace> | null }).correction;
    if (!c || typeof c.base !== "number" || typeof c.factor !== "number" || typeof c.corrected !== "number")
      return null;
    return {
      kind: c.kind === "conversionTable" ? "conversionTable" : "index",
      index: typeof c.index === "string" ? c.index : null,
      base: c.base,
      factor: c.factor,
      corrected: c.corrected,
      months: Array.isArray(c.months) ? c.months : [],
      rateAtBase: typeof c.rateAtBase === "number" ? c.rateAtBase : null,
      rateAtTarget: typeof c.rateAtTarget === "number" ? c.rateAtTarget : null,
      currency: typeof c.currency === "string" ? c.currency : null,
    };
  } catch {
    return null;
  }
}

/** The lines grid asks pages of 100 and keeps at most 5 in memory (docs/specs/prebill-review.md §3.15, §4 Browser). */
export const LINES_PAGE = 100;

export const LINES_PAGES_KEPT = 5;

/** The pages to keep: the loaded ones nearest the page in view, at most `max`, in order. */
export function pagesToKeep(loaded: readonly number[], visible: number, max = LINES_PAGES_KEPT): number[] {
  return [...loaded]
    .sort((a, b) => Math.abs(a - visible) - Math.abs(b - visible) || a - b)
    .slice(0, max)
    .sort((a, b) => a - b);
}

/**
 * How to ask for line page `page`: by the cursor the page before it gave, when it was read; else by its place in the section
 * (`at`, a scrollbar jump), never walking the pages in between. Page 0 needs neither.
 */
export function pageQuery(page: number, cursors: ReadonlyMap<number, string>): string {
  if (page === 0) return "";
  const after = cursors.get(page);
  return after ? `&after=${encodeURIComponent(after)}` : `&at=${page * LINES_PAGE}`;
}

/** The first day of the month before `today` and its last day (yyyy-MM-dd): the default fees period of a new batch. */
export function previousMonth(today: string): { from: string; to: string } {
  const year = Number(today.slice(0, 4));
  const month = Number(today.slice(5, 7)); // 1–12, this month
  const prevYear = month === 1 ? year - 1 : year;
  const prevMonth = month === 1 ? 12 : month - 1;
  const lastDay = new Date(Date.UTC(prevYear, prevMonth, 0)).getUTCDate();
  const mm = String(prevMonth).padStart(2, "0");
  return { from: `${prevYear}-${mm}-01`, to: `${prevYear}-${mm}-${String(lastDay).padStart(2, "0")}` };
}

/** "2026-09-01" → "09/2026": the month a per-month discount line is about (the same in the three languages). */
export function monthText(isoMonth: string): string {
  const [year, month] = isoMonth.split("-");
  return `${month}/${year}`;
}

/** The User's part in a section (docs/specs/prebill-review-ux-v2.md §2.1): theirs now, done by them, theirs later, or none. */
export type NavPart = "current" | "done" | "later";

/** One section in the review workspace's navigator, in position order (pages of ≤ 400, `NAV_PAGE`). */
/**
 * The bits of a line's `changedFields` (prebill-review-ux-v2 §8, as the API sends them). `value` is only in the grid's answer: the
 * value differs from the original value, revaluations after an edit included.
 */
export const CHANGED = {
  billableMinutes: 1,
  productiveMinutes: 2,
  billable: 4,
  billedAs: 8,
  day: 16,
  activityType: 32,
  narrative: 64,
  value: 128,
} as const;

export type ChangedField = keyof typeof CHANGED;

/** Whether a line's field differs from its original now. */
export function changed(line: { changedFields?: number }, field: ChangedField): boolean {
  return ((line.changedFields ?? 0) & CHANGED[field]) !== 0;
}

export type NavRow = {
  matterId: string;
  code: string;
  title: string;
  clientCode: string;
  position: number;
  state: SectionState;
  reviewerId: string | null;
  lines: number;
  minutes: number;
  /** Null without `billing.view-amounts`. */
  net: number | null;
  mine: NavPart | null;
  /** How many of its lines differ from their originals now ("47 ed.", ux-v2 §8). */
  editedLines: number;
  /** The Matter's Client and Responsible Partner (the filter's Cliente and Sócio responsável); absent when unknown. */
  clientId?: string;
  responsiblePartnerId?: string;
};

export type SectionNav = {
  items: NavRow[];
  reviewers: { id: string; initials: string | null; name: string | null }[];
  /** The User's Professional (null: none). */
  me: string | null;
  /** The position to ask after (`?after=`) when more sections follow; null on the last page. */
  next?: number | null;
  /** The whole Pre-bill's counts, on the first page of a list (no `after`, no search). */
  counts?: NavCounts | null;
  /** On a sorted or filtered page of a large Pre-bill, where to go on (`?cursor=`); null on the last. */
  cursor?: string | null;
  /** The Clients the rows name, once each. */
  clients?: { id: string; code: string; name: string }[];
};

/** The navigator's counts over the whole Pre-bill (the server's, for a Pre-bill larger than one page). */
export type NavCounts = { all: number; mine: number; open: number; done: number; myDone: number; myTotal: number };

/** The most sections in one answer of `GET …/sections/nav`; a larger Pre-bill is listed page by page, filtered on the server. */
export const NAV_PAGE = 400;

export type NavSegment = "mine" | "open" | "done" | "all";

export const SEGMENTS: readonly NavSegment[] = ["mine", "open", "done", "all"];

/** The navigator's segments (§2.1): mine = theirs now; open = not concluded; done = concluded; all. */
export function inSegment(row: NavRow, segment: NavSegment): boolean {
  switch (segment) {
    case "mine":
      return row.mine === "current";
    case "open":
      return isOpenSection(row.state);
    case "done":
      return !isOpenSection(row.state);
    case "all":
      return true;
  }
}

/** Accent- and case-insensitive text for the navigator's search. */
export function plain(text: string): string {
  return text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();
}

/**
 * The navigator's list: the segment, then the search (code, title or Client code), then `arrange`, the filter and sort of its
 * columns (nav-query.ts); without it, the section order.
 */
export function navList(
  items: readonly NavRow[],
  segment: NavSegment,
  search: string,
  arrange: (rows: NavRow[]) => NavRow[] = (rows) => rows,
): NavRow[] {
  const q = plain(search.trim());
  return arrange(
    items.filter(
      (r) => inSegment(r, segment) && (q === "" || plain(`${r.code} ${r.title} ${r.clientCode}`).includes(q)),
    ),
  );
}

/** The User's progress in a Pre-bill (§2.1 "3 de 7 feitas"): sections they concluded or passed on, of every section they have a part in. */
export function navProgress(items: readonly NavRow[]): { done: number; total: number; open: number } {
  let done = 0;
  let total = 0;
  let open = 0;
  for (const r of items) {
    if (r.mine === null) continue;
    total++;
    if (r.mine === "done") done++;
    if (r.mine === "current") open++;
  }
  return { done, total, open };
}

/**
 * The section the workspace opens next (§5): the first of the User's own open sections after `from` in the navigator's order,
 * wrapping round; null when none is left (then "você terminou").
 */
export function nextOwn(list: readonly NavRow[], all: readonly NavRow[], from: string): NavRow | null {
  const own = (r: NavRow) => r.mine === "current" && r.matterId !== from;
  const at = list.findIndex((r) => r.matterId === from);
  const ordered = at < 0 ? list : [...list.slice(at + 1), ...list.slice(0, at)];
  return ordered.find(own) ?? all.find(own) ?? null;
}

/** The section before or after `from` in the navigator's order (Alt+↑ / Alt+↓); null at either end. */
export function stepInList(list: readonly NavRow[], from: string | null, by: 1 | -1): NavRow | null {
  if (list.length === 0) return null;
  const at = from === null ? -1 : list.findIndex((r) => r.matterId === from);
  if (at < 0) return by === 1 ? list[0]! : list[list.length - 1]!;
  return list[at + by] ?? null;
}

/** Segment counts and progress computed over a complete list (a Pre-bill of one page). */
export function navCounts(items: readonly NavRow[]): NavCounts {
  const p = navProgress(items);
  let open = 0;
  for (const r of items) if (isOpenSection(r.state)) open++;
  return { all: items.length, mine: p.open, open, done: items.length - open, myDone: p.done, myTotal: p.total };
}

/**
 * A line edit's answer applied to the navigator (§11): each touched section's state, lines, time and net change in place, so the
 * list is never read again for an edit. The net only where the row shows amounts.
 */
export function patchNavTotals(
  nav: SectionNav,
  sections: readonly {
    matterId: string;
    state: string;
    lines: number;
    minutes: number;
    feesNet: number | null;
    editedLines?: number | null;
  }[],
): SectionNav {
  if (sections.length === 0) return nav;
  const byMatter = new Map(sections.map((s) => [s.matterId, s]));
  return {
    ...nav,
    items: nav.items.map((r) => {
      const s = byMatter.get(r.matterId);
      if (!s) return r;
      return {
        ...r,
        state: s.state as SectionState,
        lines: s.lines,
        minutes: s.minutes,
        net: r.net !== null && s.feesNet !== null ? s.feesNet : r.net,
        editedLines: s.editedLines ?? r.editedLines,
      };
    }),
  };
}

/** A section act's answer applied to the navigator's row, so its segment and counts change at once (§11 "patches those rows"). */
export function patchNav(nav: SectionNav, matterId: string, review: SectionReview, action?: SectionAction): SectionNav {
  return {
    ...nav,
    items: nav.items.map((r) => {
      if (r.matterId !== matterId) return r;
      const mine =
        nav.me !== null && review.reviewerId === nav.me && isOpenSection(review.state)
          ? "current"
          : action === "previous-reviewer" && r.mine === "current"
            ? "later" // sent back to an earlier step: it comes to the User again
            : r.mine === "current" || r.mine === "done"
              ? "done"
              : r.mine;
      return { ...r, state: review.state, reviewerId: review.reviewerId, mine };
    }),
  };
}

/** Why a Pre-bill Batch would be refused now (ADR-0060 §3), the rule POST /api/prebill-batches applies; null when it may start. */
export type BatchReadiness = {
  refusal: { code: "default-reviewer-required" | "default-reviewer-ineligible" | string; message: string } | null;
};

/**
 * The Pre-bill on Casos filtered by Sem revisor (ADR-0060 §3), from a batch's unit. `view=all` keeps a User who reviews a section of
 * that Pre-bill on the list instead of landing on their own section.
 */
export function withoutReviewerPath(prebillId: string): string {
  return `/prebills/${prebillId}?view=all&show=matters&reviewer=none`;
}
