import { useState } from "react";
import { Link, useNavigate } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import {
  EmptyState,
  FilterBar,
  ListError,
  ResultCount,
  RowActionsTrigger,
  SkeletonRows,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { firmMonth } from "@/features/billing-arrangements/firm-month";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { monthLabel, type RateTable, type RateTableSummary } from "./api";
import { ratesMessages } from "./messages";

type Draft = { code: string; name: string; currency: string; month: string };

/**
 * Faturamento › Tabelas de honorários (docs/specs/rates-and-valuation.md, "Rate Table"): the Tenant's Rate Tables, a short list
 * read whole, with sort, filters and export. A new table is created with its code, name, currency and first month; its rates
 * are entered on the table's page.
 */
export function RateTablesPage() {
  const api = useApiClient();
  const navigate = useNavigate();
  const { can } = useAccess();
  const { m } = useI18n(ratesMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const canEdit = can("rates.edit");
  const [refresh, setRefresh] = useState(0);
  const { sort, conditions, go, setSort, isDefaultSort, clearAll, api: listParams } = useListUrl("code");
  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "name", label: m.name, type: "text" },
    { key: "currency", label: m.currency, type: "code" },
    { key: "active", label: m.active, type: "boolean" },
    { key: "latestVersion", label: m.latestVersion, type: "date" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const list = useApi<RateTableSummary[]>(`/api/rate-tables?r=${refresh}${listParams}`);
  const [creating, setCreating] = useState<Draft | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) =>
    p.code === "duplicate-code" ? m.duplicateCode : p.code in pm ? pm[p.code as keyof typeof pm] : p.message;

  async function create(draft: Draft) {
    const missing: Record<string, string> = {};
    if (!draft.code.trim()) missing.code = pm.required;
    if (!draft.name.trim()) missing.name = pm.required;
    if (!/^[A-Za-z]{3}$/.test(draft.currency.trim())) missing.currency = m.currencyHelp;
    if (!draft.month) missing.effectiveFrom = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    setBusy(true);
    setBanner(null);
    const result = await api.post<RateTable>("/api/rate-tables", {
      code: draft.code.trim(),
      name: draft.name.trim(),
      currency: draft.currency.trim().toUpperCase(),
      effectiveFrom: `${draft.month}-01`,
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({ kind: "error", text: result.problems.length ? pm.attention : result.message });
      return;
    }
    navigate(`/rates/tables/${result.data.id}`, { state: { banner: m.rateTableCreated } });
  }

  async function toggle(t: RateTableSummary) {
    setBanner(null);
    const result = await api.put<RateTable>(`/api/rate-tables/${t.id}`, {
      version: t.version,
      code: t.code,
      name: t.name,
      active: !t.active,
    });
    if (!result.ok) {
      setBanner({ kind: "error", text: result.status === 409 ? pm.conflict : result.message });
      return;
    }
    setBanner({ kind: "ok", text: t.active ? m.rateTableDeactivated : m.rateTableActivated });
    setRefresh((r) => r + 1);
  }

  const form = creating && (
    <form
      className="grid gap-3 rounded-lg border p-4 sm:grid-cols-2 lg:grid-cols-4"
      noValidate
      data-tour="rate-table-form"
      onSubmit={(e) => {
        e.preventDefault();
        void create(creating);
      }}
    >
      <Field id="rate-table-code" label={m.code} required error={errors.code}>
        <Input
          value={creating.code}
          maxLength={10}
          autoFocus
          onChange={(e) => setCreating({ ...creating, code: e.target.value.toUpperCase() })}
        />
      </Field>
      <Field id="rate-table-name" label={m.name} required error={errors.name}>
        <Input
          value={creating.name}
          maxLength={100}
          onChange={(e) => setCreating({ ...creating, name: e.target.value })}
        />
      </Field>
      <Field id="rate-table-currency" label={m.currency} required error={errors.currency} help={m.currencyHelp}>
        <Input
          value={creating.currency}
          maxLength={3}
          onChange={(e) => setCreating({ ...creating, currency: e.target.value.toUpperCase() })}
        />
      </Field>
      <Field id="rate-table-month" label={m.firstMonth} required error={errors.effectiveFrom}>
        <Input
          type="month"
          value={creating.month}
          onChange={(e) => setCreating({ ...creating, month: e.target.value })}
        />
      </Field>
      <div className="flex gap-2 sm:col-span-2 lg:col-span-4">
        <Button type="submit" disabled={busy}>
          <Icon name="save" /> {m.save}
        </Button>
        <Button
          type="button"
          variant="ghost"
          onClick={() => {
            setCreating(null);
            setErrors({});
          }}
        >
          {m.cancel}
        </Button>
      </div>
    </form>
  );

  const startCreating = () => setCreating({ code: "", name: "", currency: "BRL", month: firmMonth() });

  return (
    <section className="flex flex-col gap-4" aria-labelledby="rate-tables-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="rate-tables-heading" className="mr-auto text-xl font-semibold">
          {m.rateTables}
        </h1>
        <ExportButton
          list="rate-tables"
          query={listParams.replace(/^&/, "")}
          count={list.status === "ok" ? list.data.length : null}
        />
        {canEdit && (
          <Button onClick={startCreating} data-tour="new-rate-table">
            <Icon name="add" /> {m.newRateTable}
          </Button>
        )}
      </div>
      <p className="text-sm text-muted-foreground">{m.rateTablesIntro}</p>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {form}

      <FilterBar filters={[]} values={{}} onChange={go} advanced={{ fields: advanced, conditions }} />

      {list.status === "error" && <ListError message={list.message} onClear={clearAll} />}
      <ResultCount count={list.status === "ok" ? list.data.length : null} />
      {list.status === "ok" && list.data.length === 0 && !creating && conditions.length === 0 ? (
        <EmptyState
          icon="table_chart"
          title={m.emptyTitle}
          body={m.emptyBody}
          action={
            canEdit ? (
              <Button onClick={startCreating}>
                <Icon name="add" /> {m.newRateTable}
              </Button>
            ) : undefined
          }
        />
      ) : list.status === "ok" && list.data.length === 0 && conditions.length > 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <Table data-tour="rate-tables-list">
          <thead>
            <tr>
              {th("code", m.code)}
              {th("name", m.name)}
              {th("currency", m.currency)}
              {th("latestVersion", m.latestVersion)}
              {th("active", m.status)}
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok" ? (
              <SkeletonRows columns={6} />
            ) : (
              list.data.map((t) => (
                <tr key={t.id} className={t.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                  <Td className="font-mono">{t.code}</Td>
                  <Td className="font-semibold">
                    <Link to={`/rates/tables/${t.id}`} className="underline-offset-2 hover:underline">
                      {t.name}
                    </Link>
                  </Td>
                  <Td className="font-mono">{t.currency}</Td>
                  <Td>{monthLabel(t.latestVersion)}</Td>
                  <Td>
                    <Badge tone={t.active ? "success" : "neutral"}>{t.active ? m.active : m.inactive}</Badge>
                  </Td>
                  <Td className="text-right">
                    <DropdownMenu>
                      <RowActionsTrigger />
                      <DropdownMenuContent>
                        <DropdownMenuItem onSelect={() => navigate(`/rates/tables/${t.id}`)}>
                          <Icon name="open_in_new" size="sm" /> {m.open}
                        </DropdownMenuItem>
                        {canEdit && (
                          <DropdownMenuItem onSelect={() => void toggle(t)}>
                            <Icon name={t.active ? "block" : "check_circle"} size="sm" />{" "}
                            {t.active ? m.deactivate : m.activate}
                          </DropdownMenuItem>
                        )}
                      </DropdownMenuContent>
                    </DropdownMenu>
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}
    </section>
  );
}
