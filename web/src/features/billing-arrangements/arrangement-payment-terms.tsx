import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { EMPTY_TERMS, type PaymentTerms } from "./payment-terms";
import { PaymentTermsEditor } from "./payment-terms-editor";
import { usePaymentTermsSummary } from "./payment-terms-summary";
import { paymentTermsMessages } from "./payment-terms-messages";

/**
 * The arrangement's Payment Terms (docs/specs/invoices.md §3.5): how its invoices' due dates are computed. A new arrangement left
 * without terms takes the Client's default when saved; without terms at all, the firm's default days apply.
 */
export function ArrangementPaymentTerms({
  clientId,
  isNew,
  value,
  disabled,
  error,
  onChange,
}: {
  clientId: string | null;
  isNew: boolean;
  value: PaymentTerms | null;
  disabled: boolean;
  error?: string;
  onChange: (terms: PaymentTerms | null) => void;
}) {
  const { m, format } = useI18n(paymentTermsMessages);
  const summary = usePaymentTermsSummary();
  const client = useApi<{ terms: PaymentTerms | null; tenantDays: number }>(
    clientId ? `/api/clients/${clientId}/payment-terms` : null,
  );
  const firmDays = client.status === "ok" ? client.data.tenantDays : 30;
  const clientTerms = client.status === "ok" ? client.data.terms : null;

  return (
    <fieldset className="flex flex-col gap-2 rounded-lg border p-3" data-tour="arrangement-payment-terms">
      <legend className="px-1 text-sm font-semibold">{m.title}</legend>
      <p className="text-xs text-muted-foreground">{m.arrangementHelp}</p>
      {value === null ? (
        <div className="flex flex-wrap items-center gap-2">
          <p className="mr-auto text-sm">
            {isNew && clientTerms
              ? format(m.fromClient, { terms: summary(clientTerms, firmDays) })
              : format(m.none, { days: firmDays })}
          </p>
          {!disabled && (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => onChange(clientTerms ?? { ...EMPTY_TERMS, daysAfterIssue: firmDays })}
            >
              <Icon name="edit" /> {m.use}
            </Button>
          )}
        </div>
      ) : (
        <>
          <PaymentTermsEditor id="arrangement-payment-terms" value={value} onChange={onChange} firmDays={firmDays} />
          {!disabled && (
            <div>
              <Button type="button" variant="ghost" size="sm" onClick={() => onChange(null)}>
                <Icon name="delete" /> {m.remove}
              </Button>
            </div>
          )}
        </>
      )}
      {error && (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      )}
    </fieldset>
  );
}
