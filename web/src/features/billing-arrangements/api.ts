import type { Locale } from "@/i18n/locale";

/** Shapes of the Fee Types API (src/Modules/Billing/Api/FeeTypeEndpoints.cs). */
export type BillingMethod =
  "Hourly" | "HourlyOverallCap" | "HourlyInvoiceCap" | "FixedInstalments" | "Mixed" | "MinimumValue" | "NoCharge";

/** The platform's billing methods, in the order the platform declares them (ADR-0045 §8). */
export const BILLING_METHODS: BillingMethod[] = [
  "Hourly",
  "HourlyOverallCap",
  "HourlyInvoiceCap",
  "FixedInstalments",
  "Mixed",
  "MinimumValue",
  "NoCharge",
];

export type FeeType = {
  id: string;
  version: number;
  code: string;
  /** In Portuguese; shown when there is no name for the User's language. */
  name: string;
  nameEn: string | null;
  nameEs: string | null;
  method: BillingMethod;
  active: boolean;
  legacyId: string | null;
};

/** A Fee Type's name in the User's language, falling back to the Portuguese name. */
export function feeTypeName(type: Pick<FeeType, "name" | "nameEn" | "nameEs">, locale: Locale): string {
  if (locale === "en") return type.nameEn ?? type.name;
  if (locale === "es") return type.nameEs ?? type.name;
  return type.name;
}

/** Shapes of the Billing Arrangements API (src/Modules/Billing/Api/BillingArrangementEndpoints.cs). Months are yyyy-MM-01. */
export type ItemKind = "Fees" | "Services" | "Expenses" | "SuccessFees";

export const ITEM_KINDS: ItemKind[] = ["Fees", "Services", "Expenses", "SuccessFees"];

export type ArrangementStatus = "Ready" | "Incomplete" | "Inactive";

/** What keeps an arrangement from billing (spec §2 rule 7). */
export type MissingCode =
  "coverage" | "payors" | "fee-type" | "overall-cap" | "invoice-cap" | "fixed-fee" | "excess-terms";

export type FeeTypeRef = Pick<FeeType, "id" | "code" | "name" | "nameEn" | "nameEs" | "method" | "active">;

export type ClientRef = { id: string; code: string; name: string };

export type ArrangementSummary = {
  id: string;
  code: string;
  name: string;
  client: ClientRef;
  feeType: FeeTypeRef | null;
  currency: string;
  active: boolean;
  status: ArrangementStatus;
  missing: MissingCode[];
  matters: number;
  version: number;
  updatedAt: string;
};

export type ArrangementPage = {
  items: ArrangementSummary[];
  total: number;
  page: number;
  pageSize: number;
  counts: { ready: number; incomplete: number; inactive: number; all: number };
};

export type PersonAddress = { id: string; personId: string; label: string; main: boolean };

export type Payor = {
  id: string;
  personId: string;
  personName: string | null;
  addressId: string | null;
  addressLabel: string | null;
  share: number;
  poNumber: string | null;
  addresses: PersonAddress[];
};

export type Coverage = {
  id: string;
  matterId: string;
  matterNumber: string | null;
  /** The Matter Code (63/2), how screens write the Matter. */
  matterCode: string | null;
  matterTitle: string | null;
  itemKind: ItemKind;
  fromMonth: string;
  toMonth: string | null;
  inForce: boolean;
};

export type Arrangement = {
  id: string;
  version: number;
  code: string;
  name: string;
  client: ClientRef;
  clientPersonId: string | null;
  feeType: FeeTypeRef | null;
  currency: string;
  invoiceLanguage: string;
  coverLetterLanguage: string | null;
  narrative: string | null;
  notes: string | null;
  active: boolean;
  inactiveReason: string | null;
  status: ArrangementStatus;
  missing: MissingCode[];
  payors: Payor[];
  coverage: Coverage[];
  legacyId: string | null;
  updatedAt: string;
  updatedBy: string;
};

export type ArrangementChange = {
  id: string;
  kind:
    | "Created"
    | "Updated"
    | "CoverageChanged"
    | "CoverageMovedIn"
    | "CoverageMovedOut"
    | "Deactivated"
    | "Activated"
    | "PayorsMerged";
  reason: string | null;
  detail: string | null;
  changedBy: string;
  changedAt: string;
};

export type ArrangementRef = { id: string; code: string; name: string; active: boolean };

export type MatterCoverage = {
  matterId: string;
  month: string;
  kinds: { itemKind: ItemKind; arrangement: ArrangementRef | null }[];
  rows: { id: string; itemKind: ItemKind; arrangement: ArrangementRef; fromMonth: string; toMonth: string | null }[];
  /** Open "not covered" Billing Issues: unbilled items of a kind in a month that no arrangement bills. */
  uncovered: { itemKind: ItemKind; month: string; items: number }[];
};

export type PayorCandidate = {
  id: string;
  name: string;
  kind: string;
  taxId: string | null;
  addresses: PersonAddress[];
};

/** "2027-01-01" → "2027-01", for <input type="month">. */
export const toMonthInput = (iso: string | null) => (iso ? iso.slice(0, 7) : "");

/** "2027-01" → "2027-01-01". */
export const fromMonthInput = (value: string) => (value ? `${value}-01` : null);
