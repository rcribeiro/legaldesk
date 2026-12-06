import { useId } from "react";
import { Link } from "react-router";

import { useAccess } from "@/auth/access";
import { FieldHelpTip } from "@/components/ui/field-help-tip";
import { Icon } from "@/components/ui/icon";
import type { EntryRef } from "@/features/reference-lists/entry-ref";
import { useI18n } from "@/i18n/i18n";

import { seriesAdminPath, useOfficeLabel, type SeriesDocument } from "./office";
import { officeMessages } from "./office-messages";
import { useGet } from "./use-get";

/**
 * The Pre-bill header's *Escritório faturador* (docs/specs/invoices.md §3.3): the office every document is numbered in unless a Payor has
 * its own. One small read of the office (a Reference List entry).
 */
export function BillingOfficeLabel({ officeId }: { officeId: string | null }) {
  const { m } = useI18n(officeMessages);
  const label = useOfficeLabel();
  const office = useGet<EntryRef>(officeId ? `/api/reference-lists/offices/${officeId}` : null);
  const helpId = useId();
  // The help opens from the info button by keyboard, touch or pointer (FieldHelpTip), and is read with the label: its describedby
  // target is `hidden`, which aria-describedby still reads, so browse mode doesn't read the help a second time.
  return (
    <span
      className="inline-flex items-center gap-1"
      data-testid="prebill-billing-office"
      data-tour="prebill-billing-office"
    >
      <span>
        <span className="text-muted-foreground">{m.billingOffice}: </span>
        <span className="text-foreground">{!officeId ? "—" : office.status === "ok" ? label(office.data) : "…"}</span>
      </span>
      <FieldHelpTip help={m.billingOfficeHelp} helpId={helpId} />
      <span id={helpId} hidden>
        {m.billingOfficeHelp}
      </span>
    </span>
  );
}

/**
 * "The office X has no active series of invoices", and the way out: a link to the series admin filtered by that office (the new series
 * filled in) for a User who may manage series, else whom to ask.
 */
export function SeriesGapNote({
  office,
  officeId,
  document,
  issue = false,
}: {
  office: EntryRef | null;
  officeId: string;
  document: SeriesDocument;
  /** Says the issue can't go on ("Não dá para emitir: …"), rather than only that the series is missing. */
  issue?: boolean;
}) {
  const { m, format } = useI18n(officeMessages);
  const label = useOfficeLabel();
  const { can } = useAccess();
  return (
    <span className="block" data-testid="series-gap">
      {format(issue ? m.noSeriesIssue : m.noSeries, { office: label(office), document: m[`document.${document}`] })}{" "}
      {can("invoice-series.manage") ? (
        <Link
          to={seriesAdminPath(officeId, document)}
          title={m.createSeriesHelp}
          className="inline-flex items-center gap-1 text-[var(--ds-foreground-brand)] hover:underline"
          data-testid="series-gap-link"
        >
          <Icon name="pin" size="sm" /> {m.createSeries}
        </Link>
      ) : (
        <span className="text-muted-foreground">{m.askAdmin}</span>
      )}
    </span>
  );
}
