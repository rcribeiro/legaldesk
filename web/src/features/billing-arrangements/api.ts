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
