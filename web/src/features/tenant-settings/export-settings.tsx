import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { exportMessages } from "@/features/exports/messages";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";

const RETENTION = "exports.fileRetentionDays";

/** Exports on Configurações: how many days exported files stay available (Tenant Setting, 1 to 30, default 7; ADR-0048 §10). */
export function ExportSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(exportMessages);
  const [value, setValue] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shown = value ?? String(settings?.values[RETENTION] ?? "7");

  async function save() {
    if (!settings) return;
    const days = Number(shown);
    if (!/^\d{1,2}$/.test(shown.trim()) || days < 1 || days > 30) {
      setError(m.retentionInvalid);
      return;
    }
    setError(null);
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [RETENTION]: days },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setValue(null);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-exports-heading"
      data-tour="settings-exports"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-exports-heading" className="text-base font-semibold">
        <Icon name="file_download" className="mr-1 align-[-3px]" /> {m.settingsTitle}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <Field
        id="setting-export-retention"
        label={m.retention}
        required
        help={m.retentionHelp}
        error={error ?? undefined}
        className="w-64"
      >
        <Input inputMode="numeric" value={shown} disabled={!settings} onChange={(e) => setValue(e.target.value)} />
      </Field>
      <div>
        <Button type="submit" disabled={!settings}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
