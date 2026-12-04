import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { capSettingsMessages } from "./cap-messages";
import type { SettingsResponse } from "./cutoff-settings";

const BILL_WHEN_EXHAUSTED = "billing.billWhenCapExhausted";

/**
 * Fee caps on Configurações (ADR-0044; docs/specs/billing-methods-m3.md §3.4): whether an arrangement whose overall cap is used up
 * still gets a pre-bill at zero, or the billing issue cap-exhausted.
 */
export function CapSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(capSettingsMessages);
  const [billWhenExhausted, setBillWhenExhausted] = useState<boolean | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shown = billWhenExhausted ?? settings?.values[BILL_WHEN_EXHAUSTED] === true;

  async function save() {
    if (!settings) return;
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [BILL_WHEN_EXHAUSTED]: shown },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setBillWhenExhausted(null);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-caps-heading"
      data-tour="settings-caps"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-caps-heading" className="text-base font-semibold">
        <Icon name="price_check" className="mr-1 align-[-3px]" /> {m.title}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <div className="flex flex-col gap-1" data-field="setting-caps-exhausted">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={shown}
            disabled={!settings}
            aria-describedby="setting-caps-exhausted-help"
            onChange={(e) => setBillWhenExhausted(e.target.checked)}
          />
          {m.billWhenExhausted}
        </label>
        <p id="setting-caps-exhausted-help" className="text-xs text-muted-foreground">
          {m.billWhenExhaustedHelp}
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
