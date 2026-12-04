import type { PickerOption } from "@/components/record-picker";

import type { ContactPoint, PayorCandidate } from "./api";
import type { PaymentTerms } from "./payment-terms";

/** An Invoice Contact as the screen edits it ("" = blank: the main e-mail/phone, the Payor's billing address). */
export type ContactRow = {
  personId: string;
  personName: string;
  emailId: string;
  addressId: string;
  phoneId: string;
  primary: boolean;
  emails: ContactPoint[];
  phones: ContactPoint[];
  addresses: ContactPoint[];
  fallback: string[];
};

/** A Payor's own values as typed ("" = the arrangement's). */
export type OverrideRow = {
  currency: string;
  invoiceLanguage: string;
  coverLetterLanguage: string;
  discount: string;
  /** The Payor's own Payment Terms; null: the arrangement's. */
  paymentTerms: PaymentTerms | null;
  /** The Payor's own billing office; null: the arrangement's. */
  billingOffice: PickerOption | null;
};

/** The arrangement's values the overrides fall back to. */
export type ArrangementTerms = {
  currency: string;
  invoiceLanguage: string;
  coverLetterLanguage: string;
  /** The standard discount (%) in force this month, as the form has it; null when there is none. */
  standardDiscount: number | null;
  /** Whether other percentage discounts (a Matter subset, a Matter discount) also apply on fees this month. */
  otherPercentageDiscounts: boolean;
  /** The arrangement's billing office as the form has it ("" while none is chosen). */
  billingOffice: string;
};

export const hasOverrides = (o: OverrideRow) =>
  !!(
    o.currency.trim() ||
    o.invoiceLanguage ||
    o.coverLetterLanguage ||
    o.discount.trim() ||
    o.paymentTerms ||
    o.billingOffice
  );

export function contactFrom(person: PayorCandidate, primary: boolean): ContactRow {
  return {
    personId: person.id,
    personName: person.name,
    emailId: "",
    addressId: "",
    phoneId: "",
    primary,
    emails: person.emails,
    phones: person.phones,
    addresses: person.addresses.map((a) => ({ id: a.id, label: a.label, main: a.main, archived: false })),
    fallback: [],
  };
}
