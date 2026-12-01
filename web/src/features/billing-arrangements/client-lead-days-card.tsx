import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { billingMessages } from "./messages";

interface ClientLeadDays {
  clientId: string;
  version: number;
  leadDays: number | null;
  leadDaysForeign: number | null;
  tenantLeadDays: number;
  tenantLeadDaysForeign: number;
  migrated: boolean;
}

/**
 * A Client's own flat-fee installment lead days (docs/specs/prebill-emission.md §3.4 step 5): how many days before its due date an
 * installment of this Client's arrangements is billed, in reais and in a foreign currency; blank uses the firm's Tenant Setting.
 * Shown with the billing arrangements' read permissions; changed with `billing-arrangements.edit`.
 */
export function ClientLeadDaysCard({ clientId }: { clientId: string }) {
  const { can } = useAccess();
  if (!can("billing-arrangements.view") && !can("billing-arrangements.edit") && !can("billing-arrangements.fee-types"))
    return null;
  return <LeadDays clientId={clientId} canEdit={can("billing-arrangements.edit")} />;
}

function LeadDays({ clientId, canEdit }: { clientId: string; canEdit: boolean }) {
  const api = useApiClient();
  const { m, format } = useI18n(billingMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const current = useApi<ClientLeadDays>(`/api/clients/${clientId}/instalment-lead-days?r=${refresh}`);
  const [editing, setEditing] = useState<{ national: string; foreign: string } | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  if (current.status !== "ok") return null;
  const data = current.data;
  const shown = (days: number | null, firm: number) =>
    days === null ? format(m.leadDaysFirm, { days: firm }) : String(days);

  async function save() {
    if (!editing) return;
    const parse = (text: string) =>
      text.trim() === "" ? null : /^\d{1,3}$/.test(text.trim()) ? Number(text.trim()) : NaN;
    const national = parse(editing.national);
    const foreign = parse(editing.foreign);
    if ([national, foreign].some((d) => d !== null && (Number.isNaN(d) || d > 365))) {
      setBanner({ kind: "error", text: m.leadDaysInvalid });
      return;
    }
    setBusy(true);
    const result = await api
      .put<ClientLeadDays>(`/api/clients/${clientId}/instalment-lead-days`, {
        version: data.version,
        leadDays: national,
        leadDaysForeign: foreign,
      })
      .finally(() => setBusy(false));
    if (!result.ok) {
      setBanner({ kind: "error", text: result.status === 409 ? pm.conflict : m.leadDaysInvalid });
      return;
    }
    setEditing(null);
    setBanner({ kind: "ok", text: m.leadDaysSaved });
    setRefresh((r) => r + 1);
  }

  return (
    <section
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      aria-labelledby="client-lead-days-heading"
      data-tour="client-lead-days"
    >
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="client-lead-days-heading" className="mr-auto text-base font-semibold">
          {m.clientLeadDays}
        </h2>
        {canEdit && editing === null && (
          <Button
            variant="outline"
            size="sm"
            onClick={() =>
              setEditing({
                national: data.leadDays === null ? "" : String(data.leadDays),
                foreign: data.leadDaysForeign === null ? "" : String(data.leadDaysForeign),
              })
            }
          >
            <Icon name="edit" /> {m.edit}
          </Button>
        )}
      </div>
      <p className="text-xs text-muted-foreground">{m.clientLeadDaysHelp}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {editing === null ? (
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          <dt className="text-muted-foreground">{m.leadDaysNational}</dt>
          <dd>{shown(data.leadDays, data.tenantLeadDays)}</dd>
          <dt className="text-muted-foreground">{m.leadDaysForeign}</dt>
          <dd>{shown(data.leadDaysForeign, data.tenantLeadDaysForeign)}</dd>
        </dl>
      ) : (
        <div className="flex flex-wrap items-end gap-2">
          <Field id="client-lead-days" label={m.leadDaysNational}>
            <Input
              inputMode="numeric"
              value={editing.national}
              placeholder={String(data.tenantLeadDays)}
              onChange={(e) => setEditing({ ...editing, national: e.target.value })}
            />
          </Field>
          <Field id="client-lead-days-foreign" label={m.leadDaysForeign}>
            <Input
              inputMode="numeric"
              value={editing.foreign}
              placeholder={String(data.tenantLeadDaysForeign)}
              onChange={(e) => setEditing({ ...editing, foreign: e.target.value })}
            />
          </Field>
          <Button onClick={() => void save()} disabled={busy}>
            <Icon name="save" /> {m.save}
          </Button>
          <Button variant="ghost" onClick={() => setEditing(null)}>
            {m.cancel}
          </Button>
        </div>
      )}
      {data.migrated && <p className="text-xs text-muted-foreground">{m.leadDaysMigrated}</p>}
    </section>
  );
}
