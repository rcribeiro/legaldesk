import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { indicatorMessages } from "@/features/indicators/messages";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";

const SOURCE = "indicators.exchangeRateSource";
const LOOKBACK = "indicators.exchangeRateLookbackDays";
const IMPORT = "indicators.importPtax";

/**
 * Exchange rates on Configurações (docs/specs/billing-methods-m3b.md §3.4, §7 questions 7 and 12): which rate wins when a day
 * has two, how many business days back a missing day's rate may come from, and whether PTAX is imported.
 */
export function IndicatorSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(indicatorMessages);
  const [source, setSource] = useState<string | null>(null);
  const [lookback, setLookback] = useState<string | null>(null);
  const [importPtax, setImportPtax] = useState<boolean | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shownSource = source ?? (settings?.values[SOURCE] === "ptaxFirst" ? "ptaxFirst" : "tenantFirst");
  const stored = settings?.values[LOOKBACK];
  const shownLookback = lookback ?? String(typeof stored === "number" ? stored : 5);
  const shownImport = importPtax ?? settings?.values[IMPORT] !== false;

  async function save() {
    if (!settings) return;
    const days = Number(shownLookback);
    if (!/^\d{1,2}$/.test(shownLookback) || days > 10)
      return setBanner({ kind: "error", text: m.settingsLookbackHelp });
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [SOURCE]: shownSource, [LOOKBACK]: days, [IMPORT]: shownImport },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setSource(null);
    setLookback(null);
    setImportPtax(null);
    setBanner({ kind: "ok", text: m.settingsSaved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-indicators-heading"
      data-tour="settings-indicators"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-indicators-heading" className="text-base font-semibold">
        <Icon name="currency_exchange" className="mr-1 align-[-3px]" /> {m.settingsTitle}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <div className="flex flex-wrap items-end gap-3">
        <Field id="setting-indicators-source" label={m.settingsSource} help={m.settingsSourceHelp} className="w-72">
          <Select value={shownSource} disabled={!settings} onChange={(e) => setSource(e.target.value)}>
            <option value="tenantFirst">{m.settingsSourceTenant}</option>
            <option value="ptaxFirst">{m.settingsSourcePtax}</option>
          </Select>
        </Field>
        <Field
          id="setting-indicators-lookback"
          label={m.settingsLookback}
          help={m.settingsLookbackHelp}
          className="w-96"
        >
          <Input
            inputMode="numeric"
            value={shownLookback}
            disabled={!settings}
            onChange={(e) => setLookback(e.target.value)}
          />
        </Field>
      </div>
      <div className="flex flex-col gap-1" data-field="setting-indicators-import">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={shownImport}
            disabled={!settings}
            aria-describedby="setting-indicators-import-help"
            onChange={(e) => setImportPtax(e.target.checked)}
          />
          {m.settingsImportPtax}
        </label>
        <p id="setting-indicators-import-help" className="text-xs text-muted-foreground">
          {m.settingsImportPtaxHelp}
        </p>
      </div>
      <div>
        <Button type="submit" disabled={!settings}>
          <Icon name="save" /> {m.saveSettings}
        </Button>
      </div>
    </form>
  );
}
