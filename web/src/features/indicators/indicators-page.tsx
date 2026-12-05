import { useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { DataFooter, DataPage, DataRegion } from "@/components/list/data-page";
import { EmptyState, ListError, RowActionsTrigger, SkeletonRows, StatusTabs } from "@/components/list/list-controls";
import { listMessages } from "@/components/list/messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { capitalizeFirst } from "@/components/ui/date-text";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { firmToday } from "@/features/billing-arrangements/firm-month";
import {
  editableDecimal,
  importSources,
  INDEX_KINDS,
  parseDecimal,
  ratesQuery,
  type CorrectionIndex,
  type Currency,
  type ExchangeRate,
  type IndexKind,
  type IndexValue,
  type RateSource,
} from "./indicators";
import { indicatorMessages } from "./messages";

type Tab = "rates" | "indexes" | "currencies";
type Banner = { kind: "ok" | "error"; text: string } | null;

/**
 * Cotações e índices (Administração; docs/specs/billing-methods-m3b.md §3.5): Exchange Rates, Correction Indexes and the
 * Tenant's currencies. Everyone signed in reads them; `indicators.manage` types rates, index values and currencies, and imports
 * from the Banco Central now.
 */
export function IndicatorsPage() {
  const { can } = useAccess();
  const canEdit = can("indicators.manage");
  const { m, format } = useI18n(indicatorMessages);
  // ?tab=indexes&year=2027 opens a tab and a year directly (links, and the e2e spec's far years).
  const [tab, setTab] = useState<Tab>(() => {
    const asked = new URLSearchParams(window.location.search).get("tab");
    return asked === "indexes" || asked === "currencies" ? asked : "rates";
  });
  const [banner, setBanner] = useState<Banner>(null);
  const [refresh, setRefresh] = useState(0);
  const currencies = useApi<Currency[]>(`/api/currencies?r=${refresh}`);
  const api = useApiClient();
  const [importing, setImporting] = useState(false);

  async function importNow() {
    setImporting(true);
    setBanner(null);
    const r = await api.post<{ ratesAdded: number; valuesAdded: number; valuesChanged: number; failed: string[] }>(
      "/api/indicators/import",
    );
    setImporting(false);
    if (!r.ok) return setBanner({ kind: "error", text: r.message });
    const text = format(m.importDone, {
      rates: String(r.data.ratesAdded),
      values: String(r.data.valuesAdded),
      changed: String(r.data.valuesChanged),
    });
    const lines = importSources(r.data.failed).map((s) =>
      format(
        s.skipped ? (s.kind === "ptax" ? m.skippedPtax : m.skippedSgs) : s.kind === "ptax" ? m.failedPtax : m.failedSgs,
        {
          code: s.code,
        },
      ),
    );
    setBanner({ kind: lines.length ? "error" : "ok", text: [text, ...lines].join(" ") });
    setRefresh((x) => x + 1);
  }

  return (
    <DataPage aria-labelledby="indicators-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="indicators-heading" className="mr-auto text-xl font-semibold">
          {m.title}
        </h1>
        <Button
          variant="outline"
          onClick={() => void importNow()}
          disabled={!canEdit || importing}
          title={canEdit ? undefined : m.readOnly}
          data-tour="indicators-import"
        >
          <Icon name="cloud_download" /> {m.importNow}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {!canEdit && <p className="text-sm text-muted-foreground">{m.readOnly}</p>}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
          {banner.text}
        </p>
      )}
      <div data-tour="indicators-tabs">
        <StatusTabs
          value={tab}
          onChange={(v) => {
            setBanner(null);
            setTab(v as Tab);
          }}
          tabs={[
            { value: "rates", label: m.tabRates },
            { value: "indexes", label: m.tabIndexes },
            { value: "currencies", label: m.tabCurrencies },
          ]}
        />
      </div>
      {/* The tab's filters and list scroll as one; the title and tabs stay (one scroll level). */}
      <DataRegion className="flex flex-col gap-4">
        {tab === "rates" && (
          <RatesTab
            canEdit={canEdit}
            currencies={currencies.status === "ok" ? currencies.data : []}
            refresh={refresh}
            onBanner={setBanner}
          />
        )}
        {tab === "indexes" && <IndexesTab canEdit={canEdit} refresh={refresh} onBanner={setBanner} />}
        {tab === "currencies" && (
          <CurrenciesTab
            canEdit={canEdit}
            currencies={currencies}
            onBanner={setBanner}
            onChanged={() => setRefresh((x) => x + 1)}
          />
        )}
      </DataRegion>
    </DataPage>
  );
}

function useProblemText() {
  const { m: pm } = useI18n(problemMessages);
  const { date } = useI18n(indicatorMessages);
  return { pm, text: (p: ApiProblem, own: Record<string, string>) => own[p.code] ?? problemText(p, pm, date) };
}

function RatesTab({
  canEdit,
  currencies,
  refresh,
  onBanner,
}: {
  canEdit: boolean;
  currencies: Currency[];
  refresh: number;
  onBanner: (b: Banner) => void;
}) {
  const api = useApiClient();
  const { m, date, format, locale } = useI18n(indicatorMessages);
  const { m: lm, count } = useI18n(listMessages);
  const { pm, text } = useProblemText();
  const { confirm, dialog } = useConfirm();
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [until, setUntil] = useState("");
  const [after, setAfter] = useState<string[]>([]);
  const [own, setOwn] = useState(0);
  // Only the filters set: "Para" only with "De" (the API filters a pair, or one currency on either side).
  const query = ratesQuery({ from, to, until, version: `${refresh}-${own}` });
  const first = useApi<{ items: ExchangeRate[]; next: string | null }>(`/api/exchange-rates?${query}`);
  const [more, setMore] = useState<{ key: string; items: ExchangeRate[]; next: string | null }>({
    key: "",
    items: [],
    next: null,
  });
  const extra = more.key === query ? more.items : [];
  const next = more.key === query && after.length ? more.next : first.status === "ok" ? first.data.next : null;
  const rows = first.status === "ok" ? [...first.data.items, ...extra] : [];
  const [editing, setEditing] = useState<{ from: string; to: string; date: string; rate: string; note: string } | null>(
    null,
  );
  const [errors, setErrors] = useState<Record<string, string>>({});
  const source: Record<RateSource, string> = { Ptax: m.sourcePtax, Tenant: m.sourceTenant, Legacy: m.sourceLegacy };
  const rateText = (v: number) => new Intl.NumberFormat(locale, { maximumFractionDigits: 10 }).format(v);

  async function loadMore() {
    if (!next) return;
    const r = await api.get<{ items: ExchangeRate[]; next: string | null }>(
      `/api/exchange-rates?${query}&after=${encodeURIComponent(next)}`,
    );
    if (!r.ok) return onBanner({ kind: "error", text: r.message });
    setAfter((a) => [...a, next]);
    setMore({ key: query, items: [...extra, ...r.data.items], next: r.data.next });
  }

  async function save() {
    if (!editing) return;
    const missing: Record<string, string> = {};
    if (!editing.from) missing.from = pm.required;
    if (!editing.to) missing.to = pm.required;
    if (editing.from && editing.from === editing.to) missing.to = m.sameCurrency;
    if (!editing.date) missing.date = pm.required;
    const rate = parseDecimal(editing.rate);
    if (!editing.rate.trim()) missing.rate = pm.required;
    else if (!rate || rate.value <= 0) missing.rate = m.invalidNumber;
    else if (rate.tooPrecise) missing.rate = m.tooPrecise;
    if (Object.keys(missing).length) return setErrors(missing);
    const r = await api.put<ExchangeRate>("/api/exchange-rates", {
      from: editing.from,
      to: editing.to,
      date: editing.date,
      rate: rate!.value,
      note: editing.note.trim() || null,
    });
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, text(p, { "same-currency": m.sameCurrency })])));
      return onBanner({ kind: "error", text: r.problems.length ? pm.attention : r.message });
    }
    setErrors({});
    setEditing(null);
    onBanner({ kind: "ok", text: m.rateSaved });
    setAfter([]);
    setOwn((x) => x + 1);
  }

  async function remove(row: ExchangeRate) {
    const yes = await confirm({
      title: format(m.confirmDeleteRate, { pair: `${row.from} → ${row.to}`, date: date(row.date) }),
      description: m.confirmDeleteRateBody,
      confirmLabel: m.delete,
      destructive: true,
    });
    if (!yes) return;
    const r = await api.del(`/api/exchange-rates/${row.id}`);
    if (!r.ok) return onBanner({ kind: "error", text: r.problems.length ? text(r.problems[0]!, {}) : r.message });
    onBanner({ kind: "ok", text: m.rateDeleted });
    setAfter([]);
    setOwn((x) => x + 1);
  }

  const options = currencies.map((c) => (
    <option key={c.code} value={c.code}>
      {c.code === c.isoCode || !c.isoCode ? c.code : `${c.code} (${c.isoCode})`}
    </option>
  ));

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-start gap-3">
        <Field id="rates-from" label={m.from} help={m.fromHelp} quietHelp className="w-44">
          <Select
            value={from}
            onChange={(e) => {
              setFrom(e.target.value);
              if (!e.target.value) setTo("");
              setAfter([]);
            }}
          >
            <option value="">{m.anyCurrency}</option>
            {options}
          </Select>
        </Field>
        <Field id="rates-to" label={m.to} help={from ? undefined : m.toNeedsFrom} className="w-40">
          <Select
            value={from ? to : ""}
            disabled={!from}
            onChange={(e) => {
              setTo(e.target.value);
              setAfter([]);
            }}
          >
            <option value="">{m.anyCurrency}</option>
            {options}
          </Select>
        </Field>
        <Field id="rates-until" label={m.until} help={m.untilHelp} quietHelp className="w-44">
          <Input
            type="date"
            value={until}
            onChange={(e) => {
              setUntil(e.target.value);
              setAfter([]);
            }}
          />
        </Field>
        <Button
          className="mt-5 ml-auto"
          onClick={() => {
            setErrors({});
            setEditing({ from: from || "USD", to: to || "BRL", date: firmToday(), rate: "", note: "" });
          }}
          disabled={!canEdit}
          title={canEdit ? undefined : m.readOnly}
          data-tour="new-exchange-rate"
        >
          <Icon name="add" /> {m.newRate}
        </Button>
      </div>
      {editing && (
        <form
          className="flex flex-wrap items-end gap-3 rounded-lg border bg-card p-4"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void save();
          }}
        >
          <Field id="rate-from" label={m.from} required error={errors.from} className="w-36">
            <Select value={editing.from} onChange={(e) => setEditing({ ...editing, from: e.target.value })}>
              <option value="" />
              {options}
            </Select>
          </Field>
          <Field id="rate-to" label={m.to} required error={errors.to} className="w-36">
            <Select value={editing.to} onChange={(e) => setEditing({ ...editing, to: e.target.value })}>
              <option value="" />
              {options}
            </Select>
          </Field>
          <Field id="rate-date" label={m.date} required error={errors.date} className="w-44">
            <Input
              type="date"
              value={editing.date}
              onChange={(e) => setEditing({ ...editing, date: e.target.value })}
            />
          </Field>
          <Field id="rate-value" label={m.rate} required help={m.rateHelp} error={errors.rate} className="w-48">
            <Input
              inputMode="decimal"
              value={editing.rate}
              autoFocus
              onChange={(e) => setEditing({ ...editing, rate: e.target.value })}
            />
          </Field>
          <Field id="rate-note" label={m.note} error={errors.note} className="min-w-56 flex-1">
            <Input
              value={editing.note}
              maxLength={200}
              onChange={(e) => setEditing({ ...editing, note: e.target.value })}
            />
          </Field>
          <div className="flex gap-2">
            <Button type="submit">{m.save}</Button>
            <Button type="button" variant="ghost" onClick={() => setEditing(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}
      {first.status === "error" ? (
        <ListError message={first.message} onClear={() => setOwn((x) => x + 1)} />
      ) : first.status === "ok" && rows.length === 0 ? (
        <EmptyState icon="currency_exchange" title={m.emptyRates} body={m.emptyRatesBody} />
      ) : (
        <Table scroll="page" data-tour="exchange-rates-list">
          <thead>
            <tr>
              <Th>{m.date}</Th>
              <Th>{m.from}</Th>
              <Th>{m.to}</Th>
              <Th className="text-right">{m.rate}</Th>
              <Th>{m.source}</Th>
              <Th>{m.note}</Th>
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {first.status !== "ok" ? (
              <SkeletonRows columns={7} />
            ) : (
              rows.map((row) => (
                <tr key={row.id} className="hover:bg-muted">
                  <Td className="tabular-nums">{date(row.date)}</Td>
                  <Td>{row.from}</Td>
                  <Td>{row.to}</Td>
                  <Td className="text-right tabular-nums">{rateText(row.rate)}</Td>
                  <Td>
                    <Badge tone={row.source === "Tenant" ? "success" : "neutral"}>{source[row.source]}</Badge>
                    {row.bulletin && <span className="block text-xs text-muted-foreground">{row.bulletin}</span>}
                  </Td>
                  <Td className="text-sm text-muted-foreground">{row.note}</Td>
                  <Td className="text-right">
                    {canEdit && row.source === "Tenant" && (
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => void remove(row)}>
                            <Icon name="delete" size="sm" /> {m.delete}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    )}
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}
      {next && (
        <DataFooter>
          <div className="flex items-center justify-end gap-2 text-sm" data-testid="pager">
            <span className="mr-auto text-xs text-muted-foreground tabular-nums" data-testid="pager-position">
              {format(lm.rangeOpen, { from: count(1), to: count(rows.length) })}
            </span>
            <Button variant="outline" size="sm" onClick={() => void loadMore()}>
              {m.loadMore}
            </Button>
          </div>
        </DataFooter>
      )}
      {dialog}
    </div>
  );
}

function IndexesTab({
  canEdit,
  refresh,
  onBanner,
}: {
  canEdit: boolean;
  refresh: number;
  onBanner: (b: Banner) => void;
}) {
  const api = useApiClient();
  const { m, format, monthYear, locale } = useI18n(indicatorMessages);
  const { pm, text } = useProblemText();
  const [own, setOwn] = useState(0);
  const indexes = useApi<CorrectionIndex[]>(`/api/correction-indexes?r=${refresh}-${own}`);
  const [selected, setSelected] = useState("");
  const list = indexes.status === "ok" ? indexes.data : [];
  const current = list.find((i) => i.id === selected) ?? list[0];
  const [year, setYear] = useState(() => {
    const asked = Number(new URLSearchParams(window.location.search).get("year"));
    return Number.isInteger(asked) && asked >= 1990 && asked <= 2199 ? asked : Number(firmToday().slice(0, 4));
  });
  const values = useApi<IndexValue[]>(
    current ? `/api/correction-indexes/${current.id}/values?year=${year}&r=${refresh}-${own}` : null,
  );
  const [typed, setTyped] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [creating, setCreating] = useState<{ code: string; name: string; kind: IndexKind } | null>(null);
  const kind: Record<IndexKind, string> = {
    MonthlyPercent: m.kindMonthlyPercent,
    AccumulatedDecreasing: m.kindAccumulatedDecreasing,
    AccumulatedIncreasing: m.kindAccumulatedIncreasing,
    Factor: m.kindFactor,
  };
  const origin = { sgs: m.originSgs, tenant: m.originTenant, legacy: m.originLegacy };
  const months = Array.from({ length: 12 }, (_, i) => `${year}-${String(i + 1).padStart(2, "0")}-01`);
  const byMonth = Object.fromEntries((values.status === "ok" ? values.data : []).map((v) => [v.month, v]));
  const valueText = (v: number) => new Intl.NumberFormat(locale, { maximumFractionDigits: 10 }).format(v);
  const { confirm, dialog } = useConfirm();

  async function saveValue(month: string, remove = false) {
    if (!current) return;
    if (
      remove &&
      !(await confirm({
        title: format(m.confirmDeleteValue, { month: monthYear(month), index: current.code }),
        description: m.confirmDeleteValueBody,
        confirmLabel: m.delete,
        destructive: true,
      }))
    )
      return;
    const typedText = typed[month] ?? "";
    const parsed = parseDecimal(typedText);
    if (!remove) {
      if (!parsed) return setErrors({ [month]: m.invalidNumber });
      if (parsed.tooPrecise) return setErrors({ [month]: m.tooPrecise });
    }
    const r = await api.put<IndexValue>(`/api/correction-indexes/${current.id}/values`, {
      month,
      value: remove ? null : parsed!.value,
      delete: remove,
    });
    if (!r.ok) return onBanner({ kind: "error", text: r.problems.length ? text(r.problems[0]!, {}) : r.message });
    setErrors({});
    setTyped((t) => {
      const rest = { ...t };
      delete rest[month];
      return rest;
    });
    onBanner({ kind: "ok", text: remove ? m.valueDeleted : m.valueSaved });
    setOwn((x) => x + 1);
  }

  async function createIndex() {
    if (!creating) return;
    const missing: Record<string, string> = {};
    if (!creating.code.trim()) missing.code = pm.required;
    if (!creating.name.trim()) missing.name = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    const r = await api.post<CorrectionIndex>("/api/correction-indexes", creating);
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, text(p, { "duplicate-code": m.codeTaken })])));
      return onBanner({ kind: "error", text: r.problems.length ? pm.attention : r.message });
    }
    setErrors({});
    setCreating(null);
    setSelected(r.data.id);
    onBanner({ kind: "ok", text: m.indexSaved });
    setOwn((x) => x + 1);
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-end gap-3">
        <Field id="index-pick" label={m.tabIndexes} className="w-72">
          <Select value={current?.id ?? ""} onChange={(e) => setSelected(e.target.value)}>
            {list.map((i) => (
              <option key={i.id} value={i.id}>
                {i.code} · {i.name}
              </option>
            ))}
          </Select>
        </Field>
        {current && (
          <p className="text-sm text-muted-foreground" data-tour="index-kind">
            {kind[current.kind]} ·{" "}
            {current.source === "BcbSgs"
              ? format(m.sourceSgs, { series: String(current.seriesCode) })
              : m.sourceIndexTenant}{" "}
            · {current.active ? m.active : m.inactive}
          </p>
        )}
        <Button
          className="mt-5 ml-auto"
          onClick={() => {
            setErrors({});
            setCreating({ code: "", name: "", kind: "MonthlyPercent" });
          }}
          disabled={!canEdit}
          title={canEdit ? undefined : m.readOnly}
          data-tour="new-correction-index"
        >
          <Icon name="add" /> {m.newIndex}
        </Button>
      </div>
      {creating && (
        <form
          className="flex flex-wrap items-end gap-3 rounded-lg border bg-card p-4"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void createIndex();
          }}
        >
          <Field id="index-code" label={m.code} required error={errors.code} className="w-36">
            <Input
              value={creating.code}
              maxLength={20}
              autoFocus
              onChange={(e) => setCreating({ ...creating, code: e.target.value })}
            />
          </Field>
          <Field id="index-name" label={m.name} required error={errors.name} className="min-w-64 flex-1">
            <Input
              value={creating.name}
              maxLength={100}
              onChange={(e) => setCreating({ ...creating, name: e.target.value })}
            />
          </Field>
          <Field id="index-kind" label={m.kind} help={m.kindHelp} className="w-64">
            <Select
              value={creating.kind}
              onChange={(e) => setCreating({ ...creating, kind: e.target.value as IndexKind })}
            >
              {INDEX_KINDS.map((k) => (
                <option key={k} value={k}>
                  {kind[k]}
                </option>
              ))}
            </Select>
          </Field>
          <div className="flex gap-2">
            <Button type="submit">{m.save}</Button>
            <Button type="button" variant="ghost" onClick={() => setCreating(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}
      {indexes.status === "error" && <ListError message={indexes.message} onClear={() => setOwn((x) => x + 1)} />}
      {indexes.status === "ok" && list.length === 0 && (
        <EmptyState icon="trending_up" title={m.emptyIndexes} body={m.emptyIndexesBody} />
      )}
      {current && (
        <>
          <div className="flex items-center gap-2">
            <Button variant="ghost" size="sm" aria-label={m.previousYear} onClick={() => setYear((y) => y - 1)}>
              <Icon name="chevron_left" />
            </Button>
            <h2 className="text-base font-semibold tabular-nums" aria-live="polite">
              {format(m.values, { year })}
            </h2>
            <Button variant="ghost" size="sm" aria-label={m.nextYear} onClick={() => setYear((y) => y + 1)}>
              <Icon name="chevron_right" />
            </Button>
          </div>
          <Table scroll="page" data-tour="index-values">
            <thead>
              <tr>
                <Th>{m.month}</Th>
                <Th className="text-right">{m.value}</Th>
                <Th>{m.origin}</Th>
                {canEdit && (
                  <Th>
                    <span className="sr-only">{m.save}</span>
                  </Th>
                )}
              </tr>
            </thead>
            <tbody>
              {values.status === "error" ? (
                <tr>
                  <td colSpan={canEdit ? 4 : 3}>
                    <ListError message={values.message} onClear={() => setOwn((x) => x + 1)} />
                  </td>
                </tr>
              ) : values.status !== "ok" ? (
                <SkeletonRows columns={canEdit ? 4 : 3} />
              ) : (
                months.map((month) => {
                  const v = byMonth[month];
                  return (
                    <tr key={month} className="hover:bg-muted">
                      <Td>{capitalizeFirst(monthYear(month), locale)}</Td>
                      <Td className="text-right tabular-nums">
                        {canEdit ? (
                          <Field
                            id={`index-value-${month}`}
                            label={monthYear(month)}
                            error={errors[month]}
                            className="ml-auto w-40 [&>label]:sr-only"
                          >
                            <Input
                              inputMode="decimal"
                              className="text-right"
                              value={typed[month] ?? (v ? editableDecimal(v.value, locale) : "")}
                              placeholder={m.missing}
                              onChange={(e) => setTyped({ ...typed, [month]: e.target.value })}
                              onKeyDown={(e) => {
                                if (e.key === "Enter") void saveValue(month);
                              }}
                            />
                          </Field>
                        ) : v ? (
                          valueText(v.value)
                        ) : (
                          <span className="text-muted-foreground">{m.missing}</span>
                        )}
                      </Td>
                      <Td>
                        {v && <Badge tone={v.origin === "tenant" ? "success" : "neutral"}>{origin[v.origin]}</Badge>}
                      </Td>
                      {canEdit && (
                        <Td className="text-right whitespace-nowrap">
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={typed[month] === undefined}
                            title={typed[month] === undefined ? m.saveNeedsValue : undefined}
                            onClick={() => void saveValue(month)}
                          >
                            {m.save}
                          </Button>
                          {v && (
                            // Only a value the firm typed is deleted; imported and migrated ones are the record of what was used.
                            <Button
                              size="sm"
                              variant="ghost"
                              aria-label={`${m.clearValue} ${monthYear(month)}`}
                              disabled={v.origin !== "tenant"}
                              title={v.origin !== "tenant" ? m.deleteValueOnlyTenant : undefined}
                              onClick={() => void saveValue(month, true)}
                            >
                              <Icon name="delete" size="sm" />
                            </Button>
                          )}
                        </Td>
                      )}
                    </tr>
                  );
                })
              )}
            </tbody>
          </Table>
        </>
      )}
      {dialog}
    </div>
  );
}

function CurrenciesTab({
  canEdit,
  currencies,
  onBanner,
  onChanged,
}: {
  canEdit: boolean;
  currencies: ReturnType<typeof useApi<Currency[]>>;
  onBanner: (b: Banner) => void;
  onChanged: () => void;
}) {
  const api = useApiClient();
  const { m } = useI18n(indicatorMessages);
  const { pm, text } = useProblemText();
  const [editing, setEditing] = useState<{
    code: string;
    isoCode: string;
    name: string;
    symbol: string;
    decimals: string;
  } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const own = { "duplicate-code": m.currencyCodeTaken, "invalid-iso": m.invalidIso };

  async function create() {
    if (!editing) return;
    const missing: Record<string, string> = {};
    if (!editing.code.trim()) missing.code = pm.required;
    if (!editing.name.trim()) missing.name = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    const r = await api.post<Currency>("/api/currencies", {
      code: editing.code.trim(),
      isoCode: editing.isoCode.trim() || null,
      name: editing.name.trim(),
      symbol: editing.symbol.trim() || null,
      decimals: Number(editing.decimals || "2"),
    });
    if (!r.ok) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, text(p, own)])));
      return onBanner({ kind: "error", text: r.problems.length ? pm.attention : r.message });
    }
    setErrors({});
    setEditing(null);
    onBanner({ kind: "ok", text: m.currencySaved });
    onChanged();
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="flex">
        <Button
          className="mt-5 ml-auto"
          onClick={() => {
            setErrors({});
            setEditing({ code: "", isoCode: "", name: "", symbol: "", decimals: "2" });
          }}
          disabled={!canEdit}
          title={canEdit ? undefined : m.readOnly}
          data-tour="new-currency"
        >
          <Icon name="add" /> {m.newCurrency}
        </Button>
      </div>
      {editing && (
        <form
          className="flex flex-wrap items-end gap-3 rounded-lg border bg-card p-4"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void create();
          }}
        >
          <Field id="currency-code" label={m.code} required error={errors.code} className="w-28">
            <Input
              value={editing.code}
              maxLength={10}
              autoFocus
              onChange={(e) => setEditing({ ...editing, code: e.target.value })}
            />
          </Field>
          <Field id="currency-iso" label={m.isoCode} help={m.isoCodeHelp} error={errors.isoCode} className="w-32">
            <Input
              value={editing.isoCode}
              maxLength={3}
              onChange={(e) => setEditing({ ...editing, isoCode: e.target.value })}
            />
          </Field>
          <Field id="currency-name" label={m.name} required error={errors.name} className="min-w-56 flex-1">
            <Input
              value={editing.name}
              maxLength={100}
              onChange={(e) => setEditing({ ...editing, name: e.target.value })}
            />
          </Field>
          <Field id="currency-symbol" label={m.symbol} error={errors.symbol} className="w-24">
            <Input
              value={editing.symbol}
              maxLength={10}
              onChange={(e) => setEditing({ ...editing, symbol: e.target.value })}
            />
          </Field>
          <Field id="currency-decimals" label={m.decimals} error={errors.decimals} className="w-32">
            <Select value={editing.decimals} onChange={(e) => setEditing({ ...editing, decimals: e.target.value })}>
              {["0", "1", "2", "3", "4"].map((d) => (
                <option key={d} value={d}>
                  {d}
                </option>
              ))}
            </Select>
          </Field>
          <div className="flex gap-2">
            <Button type="submit">{m.save}</Button>
            <Button type="button" variant="ghost" onClick={() => setEditing(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}
      {currencies.status === "error" ? (
        <ListError message={currencies.message} onClear={onChanged} />
      ) : currencies.status === "ok" && currencies.data.length === 0 ? (
        <EmptyState icon="payments" title={m.emptyCurrencies} body={m.emptyCurrenciesBody} />
      ) : (
        <Table scroll="page" data-tour="currencies-list">
          <thead>
            <tr>
              <Th>{m.code}</Th>
              <Th>{m.isoCode}</Th>
              <Th>{m.name}</Th>
              <Th>{m.symbol}</Th>
              <Th>{m.decimals}</Th>
              <Th>{m.active}</Th>
            </tr>
          </thead>
          <tbody>
            {currencies.status !== "ok" ? (
              <SkeletonRows columns={6} />
            ) : (
              currencies.data.map((c) => (
                <tr key={c.code} className="hover:bg-muted">
                  <Td className="font-semibold">{c.code}</Td>
                  <Td>{c.isoCode}</Td>
                  <Td>{c.name}</Td>
                  <Td>{c.symbol}</Td>
                  <Td className="tabular-nums">{c.decimals}</Td>
                  <Td>
                    <Badge tone={c.active ? "success" : "neutral"}>{c.active ? m.active : m.inactive}</Badge>
                  </Td>
                </tr>
              ))
            )}
          </tbody>
        </Table>
      )}
    </div>
  );
}
