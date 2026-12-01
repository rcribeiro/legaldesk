import { useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { MonthInput } from "@/components/ui/month-input";
import { firmMonth } from "@/features/billing-arrangements/firm-month";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import {
  HOURLY_TARIFFS,
  monthLabel,
  monthOf,
  parseRate,
  type HourlyTariff,
  type MatterRateTerms,
  type RateTableSummary,
} from "./api";
import { ratesMessages } from "./messages";
import { ExplainRate } from "./explain-rate";
import { RateHistory } from "./rate-history";
import { ScopeRules } from "./scope-rules";

type Row = {
  id?: string;
  version: number;
  month: string;
  rateTableId: string;
  tariff: HourlyTariff;
  amount: string;
  inherit: boolean;
};

/**
 * A Matter's "Honorários" card (docs/specs/rates-and-valuation.md, "Matter Rate Terms"): the Rate Table and the flat or maximum
 * hourly rate by month, read first and edited on request. Shown only to Users with `rates.view`; edited with `rates.edit`.
 */
export function MatterRatesCard({ matterId, code, title }: { matterId: string; code: string; title: string }) {
  const { can } = useAccess();
  if (!can("rates.view") && !can("rates.edit")) return null; // a lawyer never sees what an hour is billed at
  return (
    <MatterRates
      matterId={matterId}
      code={code}
      title={title}
      canEdit={can("rates.edit")}
      canExplain={can("billing.view-amounts")}
    />
  );
}

function MatterRates({
  matterId,
  code,
  title,
  canEdit,
  canExplain,
}: {
  matterId: string;
  code: string;
  title: string;
  canEdit: boolean;
  canExplain: boolean;
}) {
  const api = useApiClient();
  const { m, locale, format, number } = useI18n(ratesMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const terms = useApi<MatterRateTerms>(`/api/matters/${matterId}/rate-terms?r=${refresh}`);
  const [rows, setRows] = useState<Row[] | null>(null);
  const tables = useApi<RateTableSummary[]>(rows ? "/api/rate-tables" : null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  if (terms.status !== "ok") return null;
  const data = terms.data;
  const tariffLabel = (t: HourlyTariff) => m[`tariff.${t}`];
  const message = (p: ApiProblem) =>
    p.code === "duplicate-month"
      ? m.duplicateMonth
      : p.code === "inactive-table"
        ? m.inactiveTable
        : p.code === "invalid-rate"
          ? m.invalidRate
          : p.code in pm
            ? pm[p.code as keyof typeof pm]
            : p.message;

  const startEditing = () =>
    setRows(
      data.terms.map((t) => ({
        id: t.id,
        version: t.version,
        month: monthOf(t.effectiveFrom),
        rateTableId: t.rateTable.id,
        tariff: t.hourlyTariff,
        amount: t.tariffAmount === null ? "" : number(t.tariffAmount),
        inherit: t.inheritParentRules,
      })),
    );

  async function save() {
    if (!rows) return;
    const found: Record<string, string> = {};
    const body = rows.map((r, i) => {
      if (!r.month) found[`terms[${i}].effectiveFrom`] = pm.required;
      if (!r.rateTableId) found[`terms[${i}].rateTableId`] = pm.required;
      let amount: number | null = null;
      if (r.tariff !== "None") {
        amount = parseRate(r.amount, locale);
        if (amount === null) found[`terms[${i}].tariffAmount`] = r.amount.trim() ? m.invalidRate : pm.required;
      }
      return {
        id: r.id ?? null,
        version: r.version,
        effectiveFrom: r.month ? `${r.month}-01` : null,
        rateTableId: r.rateTableId || null,
        hourlyTariff: r.tariff,
        tariffAmount: amount,
        inheritParentRules: data.hasParent ? r.inherit : null, // no parent: keep what is stored
      };
    });
    if (Object.keys(found).length) {
      setErrors(found);
      setBanner({ kind: "error", text: pm.attention });
      return;
    }
    setBusy(true);
    const result = await api.put<MatterRateTerms>(`/api/matters/${matterId}/rate-terms`, {
      terms: body,
      knownIds: data.terms.map((t) => t.id), // a row someone else added meanwhile is a conflict, not a delete
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({
        kind: "error",
        text: result.status === 409 ? pm.conflict : result.problems.length ? pm.attention : result.message,
      });
      return;
    }
    setRows(null);
    setErrors({});
    setBanner({ kind: "ok", text: m.termsSaved });
    setRefresh((r) => r + 1);
  }

  const activeTables = tables.status === "ok" ? tables.data : [];
  const set = (i: number, patch: Partial<Row>) => setRows(rows!.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  return (
    <section
      className="flex flex-col gap-3 rounded-lg border p-4"
      aria-labelledby="matter-rates-heading"
      data-tour="matter-rates"
    >
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="matter-rates-heading" className="mr-auto text-base font-semibold">
          {m.matterRates}
        </h2>
        {canEdit && !rows && (
          <Button variant="outline" size="sm" onClick={startEditing}>
            <Icon name="edit" /> {m.edit}
          </Button>
        )}
      </div>
      <p className="text-xs text-muted-foreground">{m.matterRatesHelp}</p>
      {data.clientDefault && (
        <p className="text-xs text-muted-foreground">
          {format(m.clientDefault, { table: `${data.clientDefault.code} – ${data.clientDefault.name}` })}
        </p>
      )}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}

      {!rows && data.terms.length === 0 && <p className="text-sm">{m.noTerms}</p>}
      {!rows && data.terms.length > 0 && (
        <ul className="flex flex-col gap-1 text-sm">
          {data.terms.map((t) => (
            <li key={t.id}>
              <span className="font-semibold">{monthLabel(t.effectiveFrom)}</span>: {t.rateTable.code} –{" "}
              {t.rateTable.name}
              {t.hourlyTariff !== "None" && t.tariffAmount !== null && (
                <>
                  {" · "}
                  {tariffLabel(t.hourlyTariff)} {number(t.tariffAmount)} {t.rateTable.currency}
                </>
              )}
              {data.hasParent && !t.inheritParentRules && (
                <span className="text-xs text-muted-foreground"> · {m.inheritParentRules}: ✕</span>
              )}
            </li>
          ))}
        </ul>
      )}

      {rows && (
        <form
          className="flex flex-col gap-3"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void save();
          }}
        >
          {rows.map((r, i) => (
            <fieldset
              key={r.id ?? `new-${i}`}
              className="grid gap-3 rounded-sm border p-3 sm:grid-cols-2 lg:grid-cols-4"
            >
              <legend className="sr-only">{r.month ? monthLabel(`${r.month}-01`) : m.addTerms}</legend>
              <Field
                id={`terms-${i}-month`}
                label={m.versionMonth}
                required
                error={errors[`terms[${i}].effectiveFrom`]}
              >
                <MonthInput value={r.month} onChange={(e) => set(i, { month: e.target.value })} />
              </Field>
              <Field id={`terms-${i}-table`} label={m.rateTable} required error={errors[`terms[${i}].rateTableId`]}>
                <Select value={r.rateTableId} onChange={(e) => set(i, { rateTableId: e.target.value })}>
                  <option value="" />
                  {activeTables
                    .filter((t) => t.active || t.id === r.rateTableId)
                    .map((t) => (
                      <option key={t.id} value={t.id}>
                        {t.code} – {t.name} ({t.currency})
                      </option>
                    ))}
                  {!activeTables.some((t) => t.id === r.rateTableId) && r.rateTableId && (
                    <option value={r.rateTableId}>
                      {data.terms.find((t) => t.rateTable.id === r.rateTableId)?.rateTable.code}
                    </option>
                  )}
                </Select>
              </Field>
              <Field id={`terms-${i}-tariff`} label={m.hourlyTariff} help={i === 0 ? m.tariffHelp : undefined}>
                <Select value={r.tariff} onChange={(e) => set(i, { tariff: e.target.value as HourlyTariff })}>
                  {HOURLY_TARIFFS.map((t) => (
                    <option key={t} value={t}>
                      {tariffLabel(t)}
                    </option>
                  ))}
                </Select>
              </Field>
              {r.tariff !== "None" && (
                <Field
                  id={`terms-${i}-amount`}
                  label={m.tariffAmount}
                  required
                  error={errors[`terms[${i}].tariffAmount`]}
                >
                  <Input inputMode="decimal" value={r.amount} onChange={(e) => set(i, { amount: e.target.value })} />
                </Field>
              )}
              {data.hasParent && (
                <label className="flex items-center gap-2 text-sm sm:col-span-2" title={m.inheritParentRulesHelp}>
                  <Checkbox checked={r.inherit} onChange={(e) => set(i, { inherit: e.target.checked })} />
                  {m.inheritParentRules}
                </label>
              )}
              <div className="sm:col-span-2 lg:col-span-4">
                <Button type="button" variant="ghost" size="sm" onClick={() => setRows(rows.filter((_, j) => j !== i))}>
                  <Icon name="delete" /> {m.removeTerms}
                </Button>
              </div>
            </fieldset>
          ))}
          <div className="flex flex-wrap gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={() =>
                setRows([
                  ...rows,
                  {
                    version: 0,
                    month: firmMonth(),
                    rateTableId: rows[rows.length - 1]?.rateTableId ?? data.clientDefault?.id ?? "",
                    tariff: "None",
                    amount: "",
                    inherit: true,
                  },
                ])
              }
            >
              <Icon name="add" /> {m.addTerms}
            </Button>
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button
              type="button"
              variant="ghost"
              onClick={() => {
                setRows(null);
                setErrors({});
              }}
            >
              {m.cancel}
            </Button>
          </div>
        </form>
      )}

      {canExplain && <ExplainRate matterId={matterId} />}

      <ScopeRules kind="Matter" scope={{ id: matterId, code, name: title }} canEdit={canEdit} />

      <RateHistory
        path={`/api/matters/${matterId}/rate-terms/history?r=${refresh}`}
        headingId="matter-rates-history-heading"
      />
    </section>
  );
}
