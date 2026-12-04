import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/form";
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
  daysNational: number | null;
  daysForeign: number | null;
  tenantDays: number;
  tenantDaysForeign: number;
  migrated: boolean;
}

/**
 * A Client's default Payment Terms (docs/specs/invoices.md §3.5), on the Client's page: copied to each new billing arrangement of
 * the Client; and its own days until due for invoices without terms, in reais and in a foreign currency (§7 D5). Shown with the
 * arrangements' read permissions; changed with `billing-arrangements.edit`.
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
  const [days, setDays] = useState<{ national: string; foreign: string } | null>(null);
  const { confirm, dialog } = useConfirm();
  if (current.status !== "ok") return null;
  const data = current.data;
  const shownDays = days ?? {
    national: data.daysNational === null ? "" : String(data.daysNational),
    foreign: data.daysForeign === null ? "" : String(data.daysForeign),
  };
  const dayValue = (text: string) =>
    text.trim() === "" ? null : /^\d{1,3}$/.test(text.trim()) ? Number(text.trim()) : NaN;

  async function put(
    body: { terms: PaymentTerms | null; daysNational: number | null; daysForeign: number | null },
    done: string,
  ) {
    setBusy(true);
    const result = await api
      .put<ClientPaymentTerms>(`/api/clients/${clientId}/payment-terms`, { version: data.version, ...body })
      .finally(() => setBusy(false));
    if (!result.ok) return setBanner({ error: true, text: result.status === 409 ? pm.conflict : m.invalid });
    setEditing(null);
    setDays(null);
    setBanner({ error: false, text: done });
    setRefresh((r) => r + 1);
  }

  async function save(terms: PaymentTerms | null) {
    if (terms && !validTerms(terms)) return setBanner({ error: true, text: m.invalid });
    if (
      !terms &&
      !(await confirm({ title: m.removeTitle, description: m.removeBody, confirmLabel: m.remove, destructive: true }))
    )
      return;
    await put({ terms, daysNational: data.daysNational, daysForeign: data.daysForeign }, terms ? m.saved : m.removed);
  }

  async function saveDays() {
    const [national, foreign] = [dayValue(shownDays.national), dayValue(shownDays.foreign)];
    if (Number.isNaN(national) || Number.isNaN(foreign) || (national ?? 0) > 365 || (foreign ?? 0) > 365)
      return setBanner({ error: true, text: m.invalid });
    await put({ terms: data.terms, daysNational: national, daysForeign: foreign }, m.daysSaved);
  }

  const firm = { days: data.tenantDays, foreign: data.tenantDaysForeign };
  const national = data.daysNational ?? data.tenantDays;
  const foreign = data.daysForeign ?? data.tenantDaysForeign;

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
          {data.terms ? summary(data.terms, national) : format(m.none, { days: national, foreign })}
        </p>
      ) : (
        <>
          <PaymentTermsEditor id="client-payment-terms" value={editing} onChange={setEditing} />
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
      <form
        noValidate
        className="flex flex-col gap-2 border-t pt-3"
        data-tour="client-due-days"
        onSubmit={(e) => {
          e.preventDefault();
          void saveDays();
        }}
      >
        <h3 className="text-sm font-semibold">{m.clientDays}</h3>
        <p id="client-due-days-help" className="text-xs text-muted-foreground">
          {format(m.clientDaysHelp, firm)}
        </p>
        <div className="flex flex-wrap items-end gap-3">
          <Field id="client-days-national" label={m.daysNational} className="w-40">
            <Input
              inputMode="numeric"
              placeholder={String(data.tenantDays)}
              disabled={!canEdit || busy}
              value={shownDays.national}
              onChange={(e) => setDays({ ...shownDays, national: e.target.value })}
            />
          </Field>
          <Field id="client-days-foreign" label={m.daysForeign} className="w-48">
            <Input
              inputMode="numeric"
              placeholder={String(data.tenantDaysForeign)}
              disabled={!canEdit || busy}
              value={shownDays.foreign}
              onChange={(e) => setDays({ ...shownDays, foreign: e.target.value })}
            />
          </Field>
          {/* Shown once a day is changed, like an inline edit: the Client page keeps a single Salvar until then. */}
          {canEdit && days !== null && (
            <Button type="submit" variant="outline" size="sm" disabled={busy}>
              <Icon name="save" /> {m.saveDays}
            </Button>
          )}
        </div>
      </form>
      {data.migrated && <p className="text-xs text-muted-foreground">{m.migrated}</p>}
      {dialog}
    </section>
  );
}
