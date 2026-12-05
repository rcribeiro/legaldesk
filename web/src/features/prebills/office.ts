import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { entryLabel } from "@/features/reference-lists/reference-lists";
import { useI18n } from "@/i18n/i18n";

import { officeMessages } from "./office-messages";

export type SeriesDocument = "Draft" | "Invoice";

/** A billing office of a Pre-bill and whether it has an active series for each document (GET /api/prebills/{id}/issue). */
export type IssueOffice = {
  officeId: string;
  office: EntryRef | null;
  payors: number;
  draftSeries: boolean;
  invoiceSeries: boolean;
};

/** Administração › Séries de faturas filtered by the office, its new series filled in for the document. */
export function seriesAdminPath(officeId: string, document: SeriesDocument) {
  return `/invoice-series?office=${encodeURIComponent(officeId)}&document=${document}`;
}

/** The office as the app names it everywhere: "SP · São Paulo", in the User's language; "—" when unknown. */
export function useOfficeLabel() {
  const { locale } = useI18n(officeMessages);
  return (office: EntryRef | null | undefined) => (office ? entryLabel(office, locale) : "—");
}
