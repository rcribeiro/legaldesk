import { useState } from "react";
import { Link, useLocation, useParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { Banner } from "@/components/ui/banner";
import { CurrencyPicker } from "@/components/currency/currency-picker";
import { MonthInput } from "@/components/ui/month-input";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { monthLabel, monthOf, parseRate, type RateCategory, type RateTable, type RateVersion } from "./api";
import { ratesMessages } from "./messages";
import { RateHistory } from "./rate-history";

/**
 * One Rate Table (docs/specs/rates-and-valuation.md, "Rate Table"): its code, name and status, its versions by month and the
 * rates grid of the chosen version, and its history. Changes need `rates.edit`; billed time never changes (ADR-0041 §5).
 */
export function RateTablePage() {
  const { id = "" } = useParams();
  const location = useLocation();
  const api = useApiClient();
  const { can } = useAccess();
  const { m, locale, format, number } = useI18n(ratesMessages);
  const { m: pm } = useI18n(problemMessages);
  const { confirm, dialog } = useConfirm();
  const canEdit = can("rates.edit");
  const [refresh, setRefresh] = useState(0);
  const table = useApi<RateTable>(`/api/rate-tables/${id}?r=${refresh}`);
  const categories = useApi<RateCategory[]>("/api/rate-tables/categories");
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(
    (location.state as { banner?: string } | null)?.banner
      ? { kind: "ok", text: (location.state as { banner: string }).banner }
      : null,
  );
  const [selected, setSelected] = useState<string | null>(null); // yyyy-MM of the version shown
  const [header, setHeader] = useState<{ code: string; name: string; active: boolean } | null>(null);
  const [rates, setRates] = useState<Record<string, string>>({});
  const [newMonth, setNewMonth] = useState<string | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  const loaded = table.status === "ok" ? table.data : null;
  const versions = loaded?.versions ?? [];
  const month = newMonth ?? selected ?? (versions[0] ? monthOf(versions[0].effectiveFrom) : null);
  const version: RateVersion | undefined = versions.find((v) => monthOf(v.effectiveFrom) === (selected ?? month));

  // The grid shows the chosen version's rates; a new version starts from the one in force before it. Reset while rendering
  // whenever the table, the chosen month or the new month changes (React's "adjust state when a prop changes" pattern).
  const gridKey = loaded ? `${loaded.version}|${newMonth ?? ""}|${selected ?? ""}` : "";
  const [shownKey, setShownKey] = useState("");
  if (loaded && shownKey !== gridKey) {
    const source = newMonth
      ? (loaded.versions.find((v) => monthOf(v.effectiveFrom) <= newMonth) ??
        loaded.versions[loaded.versions.length - 1])
      : version;
    setShownKey(gridKey);
    setRates(Object.fromEntries((source?.rates ?? []).map((r) => [r.categoryId, number(r.rate, rateDigits(r.rate))])));
    setErrors({});
  }

  const message = (p: ApiProblem) =>
    p.code === "duplicate-code"
      ? m.duplicateCode
      : p.code === "invalid-rate"
        ? m.invalidRate
        : p.code === "last-version"
          ? m.lastVersion
          : p.code in pm
            ? pm[p.code as keyof typeof pm]
            : p.message;

  // "Confirmar moeda" on a table the pre-load flagged: the currency shown or another active one, once.
  const [confirming, setConfirming] = useState<string | null>(null);
  async function confirmTableCurrency(currency: string) {
    if (!loaded) return;
    setBusy(true);
    const result = await api.post<RateTable>(`/api/rate-tables/${loaded.id}/confirm-currency`, {
      version: loaded.version,
      currency,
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
    setConfirming(null);
    setErrors({});
    setBanner({ kind: "ok", text: m.currencyConfirmedBanner });
    setRefresh((r) => r + 1);
  }

  async function saveHeader() {
    if (!loaded || !header) return;
    const missing: Record<string, string> = {};
    if (!header.code.trim()) missing.code = pm.required;
    if (!header.name.trim()) missing.name = pm.required;
    if (Object.keys(missing).length) return setErrors(missing);
    setBusy(true);
    const result = await api.put<RateTable>(`/api/rate-tables/${loaded.id}`, {
      version: loaded.version,
      code: header.code.trim(),
      name: header.name.trim(),
      active: header.active,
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
    setHeader(null);
    setErrors({});
    setBanner({ kind: "ok", text: m.rateTableSaved });
    setRefresh((r) => r + 1);
  }

  async function saveVersion() {
    if (!loaded || !month) return;
    const found: Record<string, string> = {};
    const body: { categoryId: string; rate: number }[] = [];
    for (const [categoryId, text] of Object.entries(rates)) {
      if (!text.trim()) continue;
      const value = parseRate(text, locale);
      if (value === null) found[categoryId] = m.invalidRate;
      else body.push({ categoryId, rate: value });
    }
    if (Object.keys(found).length) {
      setErrors(found);
      setBanner({ kind: "error", text: pm.attention });
      return;
    }
    setBusy(true);
    const result = await api.put<RateTable>(`/api/rate-tables/${loaded.id}/versions/${month}`, {
      version: loaded.version,
      rates: body,
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(
        Object.fromEntries(
          result.problems.map((p) => {
            const i = /^rates\[(\d+)\]/.exec(p.path);
            return [i ? body[Number(i[1])]!.categoryId : p.path, message(p)];
          }),
        ),
      );
      setBanner({
        kind: "error",
        text: result.status === 409 ? pm.conflict : result.problems.length ? pm.attention : result.message,
      });
      return;
    }
    setNewMonth(null);
    setSelected(month);
    setErrors({});
    setBanner({ kind: "ok", text: format(m.versionSaved, { month: monthLabel(`${month}-01`) }) });
    setRefresh((r) => r + 1);
  }

  async function removeVersion() {
    if (!loaded || !version) return;
    const label = monthLabel(version.effectiveFrom);
    const ok = await confirm({
      title: format(m.removeVersionTitle, { month: label }),
      description: m.removeVersionBody,
      confirmLabel: m.removeVersion,
      destructive: true,
    });
    if (!ok) return;
    const result = await api.del<RateTable>(
      `/api/rate-tables/${loaded.id}/versions/${monthOf(version.effectiveFrom)}?version=${loaded.version}`,
    );
    if (!result.ok) {
      setBanner({
        kind: "error",
        text:
          result.status === 409 ? pm.conflict : result.problems.length ? message(result.problems[0]!) : result.message,
      });
      return;
    }
    setSelected(null);
    setBanner({ kind: "ok", text: m.versionRemoved });
    setRefresh((r) => r + 1);
  }

  if (table.status === "error") return <p role="alert">{table.message}</p>;
  if (!loaded) return <p className="text-sm text-muted-foreground">…</p>;
  const list = categories.status === "ok" ? categories.data : [];
  const shown = list.filter((c) => c.active || rates[c.id]);

  return (
    <section className="flex flex-col gap-4" aria-labelledby="rate-table-heading">
      {dialog}
      <Link to="/rates/tables" className="text-sm text-muted-foreground hover:underline">
        <Icon name="arrow_back" size="sm" /> {m.back}
      </Link>
      <div className="flex flex-wrap items-center gap-3" data-tour="rate-table-header">
        <h1 id="rate-table-heading" className="mr-auto text-xl font-semibold">
          <span className="font-mono">{loaded.code}</span> · {loaded.name}
        </h1>
        <Badge tone="neutral">{loaded.currency}</Badge>
        <Badge tone={loaded.active ? "success" : "neutral"}>{loaded.active ? m.active : m.inactive}</Badge>
        {canEdit && !header && (
          <Button
            variant="outline"
            onClick={() => setHeader({ code: loaded.code, name: loaded.name, active: loaded.active })}
          >
            <Icon name="edit" /> {m.edit}
          </Button>
        )}
      </div>
      {!canEdit && <p className="text-xs text-muted-foreground">{m.readOnly}</p>}

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {loaded.currencyCheck === "Unconfirmed" && (
        <div
          className="flex flex-col gap-2 rounded-lg border border-destructive p-4 text-sm"
          data-testid="rate-table-currency-unconfirmed"
        >
          <p>{format(m.currencyUnconfirmed, { currency: loaded.currency })}</p>
          {canEdit && (
            <div className="flex flex-wrap items-end gap-2">
              <Field id="rate-table-confirm-currency" label={m.currency} error={errors.currency} className="w-72">
                <CurrencyPicker value={confirming ?? loaded.currency} onChange={(c) => setConfirming(c)} />
              </Field>
              <Button disabled={busy} onClick={() => void confirmTableCurrency(confirming ?? loaded.currency)}>
                <Icon name="check" /> {m.confirmCurrency}
              </Button>
            </div>
          )}
        </div>
      )}

      {header && (
        <form
          className="grid gap-3 rounded-lg border p-4 sm:grid-cols-3"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void saveHeader();
          }}
        >
          <Field id="rate-table-edit-code" label={m.code} required error={errors.code}>
            <Input
              value={header.code}
              maxLength={10}
              onChange={(e) => setHeader({ ...header, code: e.target.value.toUpperCase() })}
            />
          </Field>
          <Field id="rate-table-edit-name" label={m.name} required error={errors.name} className="sm:col-span-2">
            <Input
              value={header.name}
              maxLength={100}
              onChange={(e) => setHeader({ ...header, name: e.target.value })}
            />
          </Field>
          <label className="flex items-center gap-2 text-sm">
            <Checkbox checked={header.active} onChange={(e) => setHeader({ ...header, active: e.target.checked })} />
            {m.active}
          </label>
          <div className="flex gap-2 sm:col-span-3">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setHeader(null)}>
              {m.cancel}
            </Button>
          </div>
        </form>
      )}

      <section
        className="flex flex-col gap-3 rounded-lg border p-4"
        aria-labelledby="versions-heading"
        data-tour="rate-table-versions"
      >
        <h2 id="versions-heading" className="text-base font-semibold">
          {m.versions}
        </h2>
        <p className="text-xs text-muted-foreground">{m.versionsHelp}</p>
        <div className="flex flex-wrap items-end gap-3">
          <Field id="rate-version-month" label={m.versionMonth} help={m.versionMonthHelp} quietHelp>
            {newMonth !== null ? (
              <MonthInput value={newMonth} onChange={(e) => setNewMonth(e.target.value)} />
            ) : (
              <Select value={month ?? ""} onChange={(e) => setSelected(e.target.value)}>
                {versions.map((v) => (
                  <option key={v.effectiveFrom} value={monthOf(v.effectiveFrom)}>
                    {monthLabel(v.effectiveFrom)}
                  </option>
                ))}
              </Select>
            )}
          </Field>
          {canEdit && newMonth === null && (
            <Button variant="outline" onClick={() => setNewMonth(month ?? "")} data-tour="new-rate-version">
              <Icon name="add" /> {m.newVersion}
            </Button>
          )}
          {canEdit && newMonth === null && versions.length > 1 && (
            <Button variant="ghost" onClick={() => void removeVersion()}>
              <Icon name="delete" /> {m.removeVersion}
            </Button>
          )}
          {newMonth !== null && (
            <Button variant="ghost" onClick={() => setNewMonth(null)}>
              {m.cancel}
            </Button>
          )}
        </div>

        <Table data-tour="rate-table-rates">
          <thead>
            <tr>
              <Th>{m.category}</Th>
              <Th className="text-right">
                {m.rate} ({loaded.currency})
              </Th>
            </tr>
          </thead>
          <tbody>
            {shown.map((c) => (
              <tr key={c.id}>
                <Td>
                  <span className="font-mono">{c.code}</span> {c.name}
                  {!c.active && <span className="text-xs text-muted-foreground"> ({m.inactiveCategory})</span>}
                </Td>
                <Td className="text-right">
                  {canEdit ? (
                    <Field
                      id={`rate-${c.code}`}
                      label={`${m.rate} ${c.code}`}
                      help={m.rateHelp}
                      quietHelp
                      error={errors[c.id]}
                      className="items-end [&>label]:sr-only"
                    >
                      <Input
                        inputMode="decimal"
                        className="w-36 text-right"
                        placeholder={m.noRate}
                        value={rates[c.id] ?? ""}
                        onChange={(e) => setRates({ ...rates, [c.id]: e.target.value })}
                      />
                    </Field>
                  ) : rates[c.id] ? (
                    rates[c.id]
                  ) : (
                    <span className="text-muted-foreground">{m.noRate}</span>
                  )}
                </Td>
              </tr>
            ))}
          </tbody>
        </Table>
        {canEdit && <p className="text-xs text-muted-foreground">{m.noRateHelp}</p>}
        {canEdit && (
          <div>
            <Button onClick={() => void saveVersion()} disabled={busy || !month} data-tour="save-rate-version">
              <Icon name="save" /> {m.saveVersion}
            </Button>
          </div>
        )}
      </section>

      <RateHistory
        path={`/api/rate-tables/${loaded.id}/history?r=${refresh}`}
        headingId="rate-table-history-heading"
        tour="rate-table-history"
      />
    </section>
  );
}

/** Up to four decimals, at least two (rates are typed with cents). */
function rateDigits(rate: number) {
  const decimals = (String(rate).split(".")[1] ?? "").length;
  return Math.min(4, Math.max(2, decimals));
}
