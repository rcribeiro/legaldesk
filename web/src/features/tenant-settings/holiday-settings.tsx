import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { firmHolidayMessages } from "@/features/firm-holidays/messages";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";

const AUTO_ADD = "calendar.autoAddNationalHolidays";

/**
 * Holidays on Configurações (ADR-0054 §11): whether the yearly reminder adds next year's national holidays by law itself
 * (off by default: it only tells the administrators).
 */
export function HolidaySettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(firmHolidayMessages);
  const [value, setValue] = useState<boolean | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shown = value ?? settings?.values[AUTO_ADD] === true;

  async function save() {
    if (!settings) return;
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [AUTO_ADD]: shown },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setValue(null);
    setBanner({ kind: "ok", text: m.settingsSaved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-holidays-heading"
      data-tour="settings-holidays"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-holidays-heading" className="text-base font-semibold">
        <Icon name="event_busy" className="mr-1 align-[-3px]" /> {m.settingsTitle}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <div className="flex flex-col gap-1" data-field="setting-holidays-auto">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={shown}
            disabled={!settings}
            aria-describedby="setting-holidays-auto-help"
            onChange={(e) => setValue(e.target.checked)}
          />
          {m.autoAdd}
        </label>
        <p id="setting-holidays-auto-help" className="text-xs text-muted-foreground">
          {m.autoAddHelp}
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
