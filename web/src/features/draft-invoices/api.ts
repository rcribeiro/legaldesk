/**
 * Draft Invoices as the API sends them (docs/specs/invoices.md §3.14; src/Modules/Billing/Api/DraftInvoiceEndpoints.cs). Money
 * fields are null without `billing.view-amounts`; the browser only displays the server's amounts and never adds them up.
 */

export type DraftInvoiceState = "AwaitingApproval" | "Approved" | "Invoiced" | "Canceled";

export const DRAFT_TABS = ["awaiting", "approved", "invoiced", "canceled", "all"] as const;
export type DraftTab = (typeof DRAFT_TABS)[number];

export type DraftInvoiceRow = {
  id: string;
  number: number;
  prefix: string | null;
  state: DraftInvoiceState;
  prebillId: string;
  prebillNumber: number;
  client: { id: string; code: string; name: string };
  arrangement: { id: string; code: string; name: string } | null;
  officeId: string;
  payorName: string | null;
  payorPosition: number;
  issueDate: string;
  dueDate: string;
  approvalDue: string | null;
  currency: string;
  net: number | null;
  payorCurrency: string | null;
  netPayorCurrency: number | null;
  approvedAt: string | null;
  version: number;
};

export type DraftInvoicePage = {
  items: DraftInvoiceRow[];
  next: string | null;
  pageSize: number;
  counts: { awaiting: number; approved: number; invoiced: number; canceled: number; all: number } | null;
};

export type DraftInvoice = Omit<DraftInvoiceRow, "net" | "netPayorCurrency" | "approvedAt"> & {
  /** The Invoice issued from it (plan step 4d), once *Faturada*. */
  invoiceId?: string | null;
  /** Why *Emitir fatura* would be refused now: `draft-not-approved` while approval is required and a Draft of the issue awaits it. */
  issueBlockedBy?: "draft-not-approved" | null;
  /**
   * While `issueBlockedBy` is `draft-not-approved`: the Drafts of the issue awaiting approval, which *Emitir mesmo assim* names in its
   * confirmation (invoices.md §3.4.6); more than 100 means it is not offered.
   */
  unapprovedDrafts?: { id: string; number: number; prefix: string | null; payorName: string | null }[] | null;
  payorId: string;
  personId: string;
  billingAttorneyId: string | null;
  gross: number | null;
  discounts: number | null;
  net: number | null;
  payorRate: number | null;
  netPayorCurrency: number | null;
  addressee: Addressee | null;
  approvedBy: string | null;
  approvedAt: string | null;
  approverName: string | null;
  approvalNote: string | null;
  canceledBy: string | null;
  canceledAt: string | null;
  cancelReason: string | null;
  rates: {
    from: string;
    to: string;
    rate: number | null;
    rateDate: string;
    source: string;
    bulletin: string | null;
    updated: boolean;
  }[];
  documents: number;
  matters: number;
  createdBy: string;
  createdAt: string;
};

/** The Payor's data frozen at issue (§3.4.2 "Addressee"): the Person, the chosen address and the invoice contacts. */
export type Addressee = {
  payor?: { poNumber?: string | null } | null;
  person?: { name?: string | null; taxId?: string | null } | null;
  address?: { label?: string | null } | null;
  contacts?: { name?: string | null; email?: string | null }[];
  paymentTerms?: { summary?: string | null; origin?: string | null; defaultDays?: number | null } | null;
};

export type DraftMatterPage = {
  items: {
    matterId: string;
    position: number;
    code: string | null;
    title: string | null;
    itemKind: string;
    gross: number | null;
    discounts: number | null;
    net: number | null;
    discountLines: { label: string; source: string; percent: number | null; amount: number | null }[];
  }[];
  next: number | null;
};

export type DraftEventPage = {
  items: { id: string; kind: string; at: string; by: string; reason: string | null; detail: string | null }[];
  next: string | null;
};

/** A Draft Invoice state's badge tone: waiting on the client is a warning; canceled is neutral. */
export function stateTone(state: DraftInvoiceState): "warning" | "success" | "neutral" {
  return state === "AwaitingApproval" ? "warning" : state === "Canceled" ? "neutral" : "success";
}

/** The document number as the firm prints it: the series prefix, then the number. */
export function documentNumber(row: { prefix: string | null; number: number }): string {
  return row.prefix ? `${row.prefix}${row.number}` : String(row.number);
}

/** The list's query string from its filters (the Export takes the same, without the page). */
export function draftQuery(filters: Record<string, string>, extra: Record<string, string> = {}): string {
  return new URLSearchParams(Object.entries({ ...filters, ...extra }).filter(([, v]) => v)).toString();
}
