import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { EMPTY_TERMS, type PaymentTerms } from "./payment-terms";
import { validTerms } from "./payment-terms";
import { PaymentTermsEditor } from "./payment-terms-editor";
import { usePaymentTermsSummary } from "./payment-terms-summary";
import { paymentTermsMessages } from "./payment-terms-messages";

interface ClientPaymentTerms {
  clientId: string;
  version: number;
  terms: PaymentTerms | null;
  tenantDays: number;
  tenantDaysForeign: number;
  migrated: boolean;
}

/**
 * A Client's default Payment Terms (docs/specs/invoices.md §3.5), on the Client's page: copied to each new billing arrangement of
 * the Client. Shown with the arrangements' read permissions; changed with `billing-arrangements.edit`.
 */
export function ClientPaymentTermsCard({ clientId }: { clientId: string }) {
  const { can } = useAccess();
  if (!can("billing-arrangements.view") && !can("billing-arrangements.edit") && !can("billing-arrangements.fee-types"))
    return null;
  return <Terms clientId={clientId} canEdit={can("billing-arrangements.edit")} />;
}

function Terms({ clientId, canEdit }: { clientId: string; canEdit: boolean }) {
  const api = useApiClient();
  const { m, format } = useI18n(paymentTermsMessages);
  const { m: pm } = useI18n(problemMessages);
  const summary = usePaymentTermsSummary();
  const [refresh, setRefresh] = useState(0);
  const current = useApi<ClientPaymentTerms>(`/api/clients/${clientId}/payment-terms?r=${refresh}`);
  const [editing, setEditing] = useState<PaymentTerms | null>(null);
  const [banner, setBanner] = useState<{ error: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  if (current.status !== "ok") return null;
  const data = current.data;

  async function save(terms: PaymentTerms | null) {
    if (terms && !validTerms(terms)) return setBanner({ error: true, text: m.invalid });
    setBusy(true);
    const result = await api
      .put<ClientPaymentTerms>(`/api/clients/${clientId}/payment-terms`, { version: data.version, terms })
      .finally(() => setBusy(false));
    if (!result.ok) return setBanner({ error: true, text: result.status === 409 ? pm.conflict : m.invalid });
    setEditing(null);
    setBanner({ error: false, text: terms ? m.saved : m.removed });
    setRefresh((r) => r + 1);
  }

  return (
    <section
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      aria-labelledby="client-payment-terms-heading"
      data-tour="client-payment-terms"
    >
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="client-payment-terms-heading" className="mr-auto text-base font-semibold">
          {m.title}
        </h2>
        {canEdit && editing === null && (
          <Button
            variant="outline"
            size="sm"
            onClick={() => setEditing(data.terms ?? { ...EMPTY_TERMS, daysAfterIssue: data.tenantDays })}
          >
            <Icon name="edit" /> {data.terms ? m.edit : m.use}
          </Button>
        )}
      </div>
      <p className="text-xs text-muted-foreground">{m.clientHelp}</p>
      {banner && (
        <p
          role={banner.error ? "alert" : "status"}
          className={banner.error ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {editing === null ? (
        <p className="text-sm">
          {data.terms ? summary(data.terms, data.tenantDays) : format(m.none, { days: data.tenantDays })}
        </p>
      ) : (
        <>
          <PaymentTermsEditor
            id="client-payment-terms"
            value={editing}
            onChange={setEditing}
            firmDays={data.tenantDays}
          />
          <div className="flex flex-wrap gap-2">
            <Button onClick={() => void save(editing)} disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            {data.terms && (
              <Button variant="outline" onClick={() => void save(null)} disabled={busy}>
                <Icon name="delete" /> {m.remove}
              </Button>
            )}
            <Button variant="ghost" onClick={() => setEditing(null)}>
              {m.cancel}
            </Button>
          </div>
        </>
      )}
      {data.migrated && <p className="text-xs text-muted-foreground">{m.migrated}</p>}
    </section>
  );
}
