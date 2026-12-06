/**
 * Invoices as the API sends them (docs/specs/invoices.md §3.4.5; src/Modules/Billing/Api/InvoiceEndpoints.cs). Money fields are null
 * without `billing.view-amounts`; the browser only displays the server's amounts and totals and never adds them up.
 */
import type { Addressee, DraftEventPage, DraftMatterPage } from "@/features/draft-invoices/api";

export type InvoiceState = "Issued" | "Canceled";
export type SeriesKind = "Standard" | "ForeignCurrency" | "ExpensesOnly" | "FeesOnly";

export const SERIES_KINDS: SeriesKind[] = ["Standard", "ForeignCurrency", "ExpensesOnly", "FeesOnly"];

export const INVOICE_TABS = ["issued", "canceled", "all"] as const;
export type InvoiceTab = (typeof INVOICE_TABS)[number];

export type InvoiceRow = {
  id: string;
  number: number;
  prefix: string | null;
  seriesId: string;
  seriesKind: SeriesKind;
  state: InvoiceState;
  officeId: string;
  officeName: string | null;
  client: { id: string; code: string; name: string };
  arrangement: { id: string; code: string; name: string } | null;
  payorName: string | null;
  payorPosition: number;
  billingAttorneyId: string | null;
  billingAttorneyName: string | null;
  issueDate: string;
  dueDate: string;
  currency: string;
  gross: number | null;
  discounts: number | null;
  net: number | null;
  payorCurrency: string | null;
  netPayorCurrency: number | null;
  prebillId: string;
  prebillNumber: number;
  version: number;
};

/** A tab's totals in one currency; amounts null without `billing.view-amounts`. */
export type InvoiceTotal = {
  currency: string;
  count: number;
  gross: number | null;
  discounts: number | null;
  net: number | null;
};

export type InvoicePage = {
  items: InvoiceRow[];
  next: string | null;
  pageSize: number;
  counts: { issued: number; canceled: number; all: number; atLeast?: boolean } | null;
  /** The tab's totals per currency, on the first page; null on later pages or when `totalsCapped`. */
  totals: InvoiceTotal[] | null;
  /** The tab holds too many invoices to add up in a request: the screen asks for a filter. */
  totalsCapped: boolean;
};

export type InvoiceView = {
  invoice: InvoiceRow;
  payorId: string;
  personId: string;
  payorRate: number | null;
  addressee: Addressee | null;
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
  matters: number;
  createdBy: string;
  createdAt: string;
  /** How it was cancelled (invoices.md §3.7.5); null while issued. */
  cancelWay: InvoiceCancelWay | null;
  /** *Substitui a fatura*: the Invoice this one replaces. */
  replaces: InvoiceLink | null;
  /** *Substituída por*: the Invoice that replaces this one. */
  replacedBy: InvoiceLink | null;
  /** Its Pre-bill's state and version: the cancels apply to an invoiced one, all its Invoices at once. */
  prebillState: string | null;
  prebillVersion: number | null;
  /** Its Pre-bill's entries are still being updated by the last act: every act waits. */
  itemsMarking: boolean;
  /** Its Pre-bill's issued Invoices: what a cancel cancels, named in its dialog and sent back with it. */
  prebillInvoices: InvoiceLink[];
};

export type InvoiceCancelWay = "Reissued" | "Corrected" | "Released";

/** What a reissue would issue now (GET /api/invoices/{id}/reissue-preview, invoices.md §3.7.5 (iii)-(iv)). */
export interface ReissuePreview {
  issueDate: string | null;
  dueDate: string | null;
  originalDueDate: string;
  /** The series kind it would number in today (owner decision B5). */
  seriesKind: string | null;
  nameBefore: string | null;
  nameAfter: string | null;
  taxIdBefore: string | null;
  taxIdAfter: string | null;
  /** A refusal the reissue would already meet (its code); null when it would go through. */
  refusal: string | null;
}

export type InvoiceLink = { id: string; prefix: string | null; number: number };

export type InvoiceMatterPage = Omit<DraftMatterPage, "next"> & { next: string | null };
export type InvoiceEventPage = DraftEventPage;

/** An Invoice state's badge tone. */
export function invoiceTone(state: InvoiceState): "success" | "neutral" {
  return state === "Canceled" ? "neutral" : "success";
}
