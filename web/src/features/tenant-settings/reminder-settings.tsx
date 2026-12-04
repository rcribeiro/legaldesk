import { useState } from "react";

import { useApiClient } from "@/api/http";
import { reminderMessages } from "@/features/time-entries/reminder-messages";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";

const ENABLED = "timeExpense.missingTimeReminders";
const TOLERANCE = "timeExpense.missingTimeToleranceMinutes";

/** Missing Time Reminders on Configurações (docs/specs/timesheet-productivity.md §3.3): on or off for the firm, and the tolerance. */
export function ReminderSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(reminderMessages);
  const [enabled, setEnabled] = useState<boolean | null>(null);
  const [tolerance, setTolerance] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shownEnabled = enabled ?? settings?.values[ENABLED] !== false;
  const shownTolerance = tolerance ?? String(settings?.values[TOLERANCE] ?? 0);

  async function save() {
    if (!settings) return;
    const minutes = Number(shownTolerance);
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [ENABLED]: shownEnabled, [TOLERANCE]: Number.isInteger(minutes) ? minutes : shownTolerance },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setEnabled(null);
    setTolerance(null);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-reminders-heading"
      data-tour="settings-reminders"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-reminders-heading" className="text-base font-semibold">
        <Icon name="notifications_active" className="mr-1 align-[-3px]" /> {m.settingsTitle}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <div data-field="setting-reminder-enabled">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox checked={shownEnabled} disabled={!settings} onChange={(e) => setEnabled(e.target.checked)} />
          {m.settingsEnabled}
        </label>
      </div>
      <Field id="setting-reminder-tolerance" label={m.tolerance} help={m.toleranceHelp} className="max-w-xs">
        <Input
          inputMode="numeric"
          value={shownTolerance}
          disabled={!settings}
          onChange={(e) => setTolerance(e.target.value)}
        />
      </Field>
      <div>
        <Button type="submit" disabled={!settings}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
