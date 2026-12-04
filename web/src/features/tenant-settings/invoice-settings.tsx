import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Checkbox, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";
import { invoiceSettingsMessages } from "./invoice-messages";

const DUE = "billing.defaultDueDays.national";
const DUE_FOREIGN = "billing.defaultDueDays.foreign";
const MOVE = "billing.dueDateNextBusinessDay";
const RATE_AGE = "billing.exchangeRateAgeWarningDays";

/**
 * Invoices on Configurações (docs/specs/invoices.md §3.1, §3.5): the due date of a Payor without Payment Terms, in reais and in a
 * foreign currency. The age past which the issue dialog warns about a kept exchange rate (§3.4.2). (billing.draftApprovalRequired comes with plan step 3c.)
 */
export function InvoiceSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(invoiceSettingsMessages);
  const [due, setDue] = useState<string | null>(null);
  const [dueForeign, setDueForeign] = useState<string | null>(null);
  const [move, setMove] = useState<boolean | null>(null);
  const [rateAge, setRateAge] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shownDue = due ?? String(settings?.values[DUE] ?? 30);
  const shownForeign = dueForeign ?? String(settings?.values[DUE_FOREIGN] ?? 30);
  const shownMove = move ?? settings?.values[MOVE] !== false;
  const shownRateAge = rateAge ?? String(settings?.values[RATE_AGE] ?? 7);

  async function save() {
    if (!settings) return;
    const days = [shownDue, shownForeign, shownRateAge].map((v) =>
      /^\d{1,3}$/.test(v.trim()) ? Number(v.trim()) : Number.NaN,
    );
    if (days.some((d) => Number.isNaN(d) || d > 365)) return setBanner({ kind: "error", text: m.invalidDays });
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [DUE]: days[0], [DUE_FOREIGN]: days[1], [MOVE]: shownMove, [RATE_AGE]: days[2] },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setDue(null);
    setDueForeign(null);
    setMove(null);
    setRateAge(null);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-invoices-heading"
      data-tour="settings-invoices"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-invoices-heading" className="text-base font-semibold">
        <Icon name="receipt_long" className="mr-1 align-[-3px]" /> {m.title}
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
          {m.dueDays}
          <Input
            type="number"
            min="0"
            max="365"
            disabled={!settings}
            value={shownDue}
            onChange={(e) => setDue(e.target.value)}
          />
        </label>
        <label className="flex flex-col gap-1 text-sm">
          {m.dueDaysForeign}
          <Input
            type="number"
            min="0"
            max="365"
            disabled={!settings}
            value={shownForeign}
            onChange={(e) => setDueForeign(e.target.value)}
          />
        </label>
      </div>
      <p className="text-xs text-muted-foreground">{m.dueDaysHelp}</p>
      <div className="flex flex-col gap-1" data-tour="settings-due-business-day">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={shownMove}
            disabled={!settings}
            aria-describedby="settings-due-business-day-help"
            onChange={(e) => setMove(e.target.checked)}
          />
          {m.moveToBusinessDay}
        </label>
        <p id="settings-due-business-day-help" className="text-xs text-muted-foreground">
          {m.moveToBusinessDayHelp}
        </p>
      </div>
      <label className="flex max-w-md flex-col gap-1 text-sm" data-tour="settings-rate-age">
        {m.rateAge}
        <Input
          type="number"
          min="0"
          max="365"
          disabled={!settings}
          value={shownRateAge}
          aria-describedby="settings-rate-age-help"
          onChange={(e) => setRateAge(e.target.value)}
        />
      </label>
      <p id="settings-rate-age-help" className="-mt-3 text-xs text-muted-foreground">
        {m.rateAgeHelp}
      </p>
      <div>
        <Button type="submit" disabled={!settings}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
