import type { Locale } from "@/i18n/locale";
import type { PaymentTerms } from "./payment-terms";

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
  | "coverage"
  | "payors"
  | "billing-office"
  | "fee-type"
  | "overall-cap"
  | "invoice-cap"
  | "fixed-fee"
  | "excess-terms"
  | "minimum-terms";

export type FeeTypeRef = Pick<FeeType, "id" | "code" | "name" | "nameEn" | "nameEs" | "method" | "active">;

export type ClientRef = { id: string; code: string; name: string };

/** An Office (Legal's reference list) as an arrangement names it: its billing office. */
export type OfficeRef = {
  id: string;
  code: string | null;
  name: string;
  nameEn: string | null;
  nameEs: string | null;
  active: boolean;
};

export type ArrangementSummary = {
  id: string;
  code: string;
  name: string;
  client: ClientRef;
  feeType: FeeTypeRef | null;
  /** The billing office (spec §1); null while it has none. */
  billingOffice?: OfficeRef | null;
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
  /** With `counts`, on the first page only (null on later keyset pages). */
  total: number | null;
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  pageSize: number;
  counts: { ready: number; incomplete: number; inactive: number; all: number } | null;
};

export type PersonAddress = { id: string; personId: string; label: string; main: boolean };

/** A Person's e-mail, phone or address as one line (archived ones are never offered). */
export type ContactPoint = { id: string; label: string; main: boolean; archived: boolean };

/** A Payor's own values (spec §1.2); null means the arrangement's. */
export type PayorOverrides = {
  currency: string | null;
  invoiceLanguage: string | null;
  coverLetterLanguage: string | null;
  /** The Payor's own discount (%), replacing the arrangement's percentage discounts on its share. */
  discount: number | null;
  /** The Payor's own Payment Terms (docs/specs/invoices.md §3.5); null: the arrangement's. */
  paymentTerms: PaymentTerms | null;
  /** The Payor's own billing office (docs/specs/invoices.md §3.3); null: the arrangement's. */
  billingOfficeId?: string | null;
};

export type EffectiveOrigin = "Arrangement" | "Payor";

export type Effective = { value: string | null; origin: EffectiveOrigin };

/** Who receives a Payor's invoice (ADR-0035 §7). Blank e-mail/phone: the main one; blank address: the Payor's billing address. */
export type InvoiceContact = {
  id: string;
  personId: string;
  personName: string | null;
  emailId: string | null;
  email: string | null;
  addressId: string | null;
  addressLabel: string | null;
  phoneId: string | null;
  phone: string | null;
  primary: boolean;
  /** Choices that pointed at a removed contact point and now show the main one. */
  fallback: ("email" | "phone" | "address")[];
  emails: ContactPoint[];
  phones: ContactPoint[];
  addresses: ContactPoint[];
};

export type Payor = {
  id: string;
  personId: string;
  personName: string | null;
  addressId: string | null;
  addressLabel: string | null;
  share: number;
  poNumber: string | null;
  addresses: PersonAddress[];
  overrides: PayorOverrides;
  effective: {
    currency: Effective;
    invoiceLanguage: Effective;
    coverLetterLanguage: Effective;
    discount: { percent: number | null; origin: EffectiveOrigin };
  };
  contacts: InvoiceContact[];
  /** The Payor's own billing office, named; null: the arrangement's. */
  billingOffice?: OfficeRef | null;
};

export type Coverage = {
  id: string;
  matterId: string;
  matterNumber: string | null;
  matterTitle: string | null;
  itemKind: ItemKind;
  fromMonth: string;
  toMonth: string | null;
  inForce: boolean;
  /** Fees rows: replaces the standard discount for this matter. */
  matterDiscountPercent: number | null;
};

export type DiscountKind = "Percentage" | "FixedAmount";

export type Discount = {
  id: string;
  label: string;
  labelEn: string | null;
  labelEs: string | null;
  kind: DiscountKind;
  value: number;
  appliesTo: ItemKind[];
  matterIds: string[] | null;
  base: "Gross" | "AfterAbove";
  fromMonth: string | null;
  toMonth: string | null;
  itemise: boolean;
  standard: boolean;
};

export type Presentation = {
  mode: "EachMatter" | "AsOneMatter";
  presentedAsMatterId: string | null;
  presentedAsTitle: string | null;
  showLineMatter: boolean;
};

/** Fixed-fee terms (spec §4.1); dates are yyyy-MM-dd. */
export type FixedFeeTerms = {
  currency: string | null;
  baseValue: number | null;
  baseDate: string | null;
  periodicityMonths: number | null;
  referenceStart: string | null;
  referenceEnd: string | null;
  firstDueDate: string | null;
  correction: "None" | "Index" | "ConversionTable";
  correctionIndex: string | null;
  correctionPeriodicityMonths: number | null;
  /** By conversion table: the Exchange Rate pair whose ratio corrects the amount ("1 from = rate to"). */
  correctionRateFrom?: string | null;
  correctionRateTo?: string | null;
  openEnded: boolean;
  billAtMatterEnd: boolean;
  description: string | null;
};

export type InstalmentStatus = "Pending" | "OnPrebill" | "Billed" | "WrittenOff";

/** A Fixed-fee Instalment (glossary). */
export type Instalment = {
  id: string;
  version: number;
  number: number;
  matterId: string;
  matterNumber: string | null;
  /** The Matter Code (ADR-0049), how screens write the Matter ("67/3"). */
  matterCode: string | null;
  matterTitle: string | null;
  referenceStart: string;
  referenceEnd: string;
  dueDate: string;
  /** Null without billing.view-amounts. */
  baseValue: number | null;
  correctedValue: number | null;
  currency: string;
  description: string | null;
  reviewNote: string | null;
  status: InstalmentStatus;
  approved: boolean;
  approvedBy: string | null;
  approvedAt: string | null;
  locked: boolean;
  legacyId: string | null;
};

export type InstalmentPage = {
  items: Instalment[];
  next: { dueDate: string; number: number } | null;
  counts: Record<InstalmentStatus, number>;
};

/** What "Generate installments" would create (GET …/instalments/preview), shown before it does. */
export type InstalmentPreview = {
  matterId: string;
  matterCode: string | null;
  currency: string;
  referenceEnd: string;
  /** Each value is null without billing.view-amounts. */
  items: { number: number; referenceStart: string; referenceEnd: string; dueDate: string; value: number | null }[];
};

export type BillingStop = {
  fees: string | null;
  services: string | null;
  expenses: string | null;
  successFees: string | null;
};

export type Arrangement = {
  id: string;
  version: number;
  code: string;
  name: string;
  client: ClientRef;
  clientPersonId: string | null;
  feeType: FeeTypeRef | null;
  /** The billing office: numbers and dates its Invoices; every Pre-bill freezes it. Null: it can't bill until one is set. */
  billingOffice?: OfficeRef | null;
  currency: string;
  /** Unconfirmed: the pre-load kept a placeholder currency; not billed until a User picks or confirms it. */
  currencyCheck?: "None" | "Unconfirmed" | "Confirmed";
  /** The same for the caps' currency (confirmed on its own). */
  capCurrencyCheck?: "None" | "Unconfirmed" | "Confirmed";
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
  /** Things the save fixed by itself, e.g. a removed contact point replaced by the main one. */
  warnings: { path: string; code: string; message: string }[];
  fixedFee: FixedFeeTerms;
  instalmentsNeedApproval: boolean;
  /** "Data do câmbio" (prebill-review §3.10): the date whose exchange rate the invoice issue proposes. */
  exchangeRateDate?: "IssueDate" | "PrebillDate";
  /** The arrangement's Payment Terms; null: the firm's default days. */
  paymentTerms: PaymentTerms | null;
  discounts: Discount[];
  presentation: Presentation;
  excess: ExcessTerms;
  minimum: MinimumTerms;
  caps: CapTerms;
  /** Null without billing.view-amounts. */
  capState: CapState | null;
  /** Billing Stopped per Item Kind (spec §4.4): each kind's reason, null when it is billed. */
  billingStopped: BillingStop | null;
  billingStoppedFromPreload: boolean;
  /** True when the amounts were left out (no billing.view-amounts): saving keeps them. */
  amountsHidden?: boolean;
  /** A minimum-value arrangement's ended periods not billed yet; null for another method. */
  minimumPending?: MinimumPending | null;
};

/** More than three ended periods bill in one batch only once confirmed through the last one (billing-methods-m3.md §3.3). */
export type MinimumPending = {
  count: number;
  firstFrom: string | null;
  lastFrom: string | null;
  lastTo: string | null;
  confirmedThrough: string | null;
};

/** Misto excess terms (billing-methods-m3.md §3.2). */
export type ExcessTerms = {
  frequencyMonths: number | null;
  allowanceKind: "Value" | "Hours" | null;
  allowanceValue: number | null;
  allowanceHours: number | null;
};

/** Valor mínimo variant (§3.3); the minimum is the flat fee's base value. */
export type MinimumTerms = {
  variant: "Plain" | "MinimumDiscount" | "HourAllowance" | null;
  discountPercent: number | null;
  allowanceHours: number | null;
};

/** Caps (§3.4-3.5). */
export type CapTerms = {
  currency: string | null;
  overallAmount: number | null;
  openingConsumed: number | null;
  invoiceAmount: number | null;
};

/** The running cap amounts, written by pre-bills (read-only). */
export type CapState = {
  reserved: number;
  remaining: number | null;
  remainingUnknown: boolean;
  carriedBalance: number;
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
    | "PayorsMerged"
    | "InstalmentsGenerated"
    | "InstalmentAdded"
    | "InstalmentChanged"
    | "InstalmentApproved"
    | "InstalmentUnapproved"
    | "InstalmentDeleted"
    | "MinimumPeriodsConfirmed";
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
  emails: ContactPoint[];
  phones: ContactPoint[];
};

/** "2027-01-01" → "2027-01", for <input type="month">. */
export const toMonthInput = (iso: string | null) => (iso ? iso.slice(0, 7) : "");

/** "2027-01" → "2027-01-01". */
export const fromMonthInput = (value: string) => (value ? `${value}-01` : null);
