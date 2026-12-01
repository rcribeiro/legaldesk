import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Field, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { ClientRateDefault, RateTableSummary } from "./api";
import { ratesMessages } from "./messages";
import { ScopeRules } from "./scope-rules";

/**
 * A Client's default Rate Table (docs/specs/rates-and-valuation.md, "Matter Rate Terms"): copied into its new Matters' terms,
 * never inherited live. Shown only with `rates.view`; changed with `rates.edit`.
 */
export function ClientRatesCard({ clientId, code, name }: { clientId: string; code: string; name: string }) {
  const { can } = useAccess();
  if (!can("rates.view") && !can("rates.edit")) return null;
  return <ClientRates clientId={clientId} code={code} name={name} canEdit={can("rates.edit")} />;
}

function ClientRates({
  clientId,
  code,
  name,
  canEdit,
}: {
  clientId: string;
  code: string;
  name: string;
  canEdit: boolean;
}) {
  const api = useApiClient();
  const { m } = useI18n(ratesMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const current = useApi<ClientRateDefault>(`/api/clients/${clientId}/rate-default?r=${refresh}`);
  const [editing, setEditing] = useState<string | null>(null);
  const tables = useApi<RateTableSummary[]>(editing !== null ? "/api/rate-tables?f=active:eq:true" : null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  if (current.status !== "ok") return null;
  const data = current.data;

  async function save() {
    setBusy(true);
    const result = await api.put<ClientRateDefault>(`/api/clients/${clientId}/rate-default`, {
      version: data.version,
      rateTableId: editing || null,
    });
    setBusy(false);
    if (!result.ok) {
      setBanner({
        kind: "error",
        text:
          result.status === 409
            ? pm.conflict
            : result.problems.some((p) => p.code === "inactive-table")
              ? m.inactiveTable
              : result.message,
      });
      return;
    }
    setEditing(null);
    setBanner({ kind: "ok", text: m.defaultSaved });
    setRefresh((r) => r + 1);
  }

  return (
    <section
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      aria-labelledby="client-rates-heading"
      data-tour="client-rates"
    >
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="client-rates-heading" className="mr-auto text-base font-semibold">
          {m.clientRates}
        </h2>
        {canEdit && editing === null && (
          <Button variant="outline" size="sm" onClick={() => setEditing(data.rateTable?.id ?? "")}>
            <Icon name="edit" /> {m.edit}
          </Button>
        )}
      </div>
      <p className="text-xs text-muted-foreground">{m.clientRatesHelp}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {editing === null ? (
        <p className="text-sm">
          {data.rateTable
            ? `${data.rateTable.code} – ${data.rateTable.name} (${data.rateTable.currency})`
            : m.noDefault}
        </p>
      ) : (
        <div className="flex flex-wrap items-end gap-2">
          <Field id="client-rate-default" label={m.rateTable}>
            <Select value={editing} onChange={(e) => setEditing(e.target.value)}>
              <option value="">{m.noDefault}</option>
              {(tables.status === "ok" ? tables.data : []).map((t) => (
                <option key={t.id} value={t.id}>
                  {t.code} – {t.name} ({t.currency})
                </option>
              ))}
              {data.rateTable && !data.rateTable.active && (
                <option value={data.rateTable.id}>{data.rateTable.code}</option>
              )}
            </Select>
          </Field>
          <Button onClick={() => void save()} disabled={busy}>
            <Icon name="save" /> {m.save}
          </Button>
          <Button variant="ghost" onClick={() => setEditing(null)}>
            {m.cancel}
          </Button>
        </div>
      )}
      <ScopeRules kind="Client" scope={{ id: clientId, code, name }} canEdit={canEdit} />
    </section>
  );
}
