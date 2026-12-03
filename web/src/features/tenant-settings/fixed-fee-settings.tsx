import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Checkbox, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";
import { fixedFeeSettingsMessages } from "./fixed-fee-messages";

const LEAD = "billing.instalmentLeadDays";
const LEAD_FOREIGN = "billing.instalmentLeadDaysForeign";
const CONSUMES = "billing.fixedFeeConsumesTime";

/**
 * Flat-fee billing on Configurações (ADR-0044, ADR-0055): how many days before its due date an installment is billed
 * (in reais and in a foreign currency), and whether a flat-fee arrangement's billable time in an installment's period is
 * billed with it.
 */
export function FixedFeeSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(fixedFeeSettingsMessages);
  const [lead, setLead] = useState<string | null>(null);
  const [leadForeign, setLeadForeign] = useState<string | null>(null);
  const [consumes, setConsumes] = useState<boolean | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shownLead = lead ?? String(settings?.values[LEAD] ?? 0);
  const shownForeign = leadForeign ?? String(settings?.values[LEAD_FOREIGN] ?? 0);
  const shownConsumes = consumes ?? settings?.values[CONSUMES] !== false;

  async function save() {
    if (!settings) return;
    const days = [shownLead, shownForeign].map((v) => (/^\d{1,3}$/.test(v.trim()) ? Number(v.trim()) : Number.NaN));
    if (days.some((d) => Number.isNaN(d) || d > 365)) return setBanner({ kind: "error", text: m.invalidDays });
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [LEAD]: days[0], [LEAD_FOREIGN]: days[1], [CONSUMES]: shownConsumes },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setLead(null);
    setLeadForeign(null);
    setConsumes(null);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-fixed-fee-heading"
      data-tour="settings-fixed-fee"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-fixed-fee-heading" className="text-base font-semibold">
        <Icon name="request_quote" className="mr-1 align-[-3px]" /> {m.title}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <div className="grid gap-3 md:grid-cols-2">
        <label className="flex flex-col gap-1 text-sm">
          {m.leadDays}
          <Input
            type="number"
            min="0"
            max="365"
            disabled={!settings}
            value={shownLead}
            onChange={(e) => setLead(e.target.value)}
          />
        </label>
        <label className="flex flex-col gap-1 text-sm">
          {m.leadDaysForeign}
          <Input
            type="number"
            min="0"
            max="365"
            disabled={!settings}
            value={shownForeign}
            onChange={(e) => setLeadForeign(e.target.value)}
          />
        </label>
      </div>
      <p className="text-xs text-muted-foreground">{m.leadDaysHelp}</p>
      <div className="flex flex-col gap-1" data-field="setting-fixed-fee-consumes">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={shownConsumes}
            disabled={!settings}
            aria-describedby="setting-fixed-fee-consumes-help"
            onChange={(e) => setConsumes(e.target.checked)}
          />
          {m.consumesTime}
        </label>
        <p id="setting-fixed-fee-consumes-help" className="text-xs text-muted-foreground">
          {m.consumesTimeHelp}
        </p>
      </div>
      <div>
        <Button type="submit" disabled={!settings}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
