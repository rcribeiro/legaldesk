import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import type { SettingsResponse } from "./cutoff-settings";

const ROUNDING = "billing.valuationRounding";
const HOLD = "billing.holdPrebillsUntilTimeReviewed";

const messages = defineMessages({
  "pt-BR": {
    title: "Valor das horas",
    rounding: "Arredondamento do valor de cada lançamento",
    "rounding.two-decimals": "Ao centavo, em cada lançamento",
    "rounding.raw": "Sem arredondar (só no total da pré-fatura)",
    help: "O valor de um lançamento é o valor-hora vezes o tempo revisado. Arredondar ao centavo em cada lançamento é o padrão; escritórios que vieram do SISJURI mantêm o valor sem arredondar, como ele guardava.",
    save: "Salvar arredondamento",
    saved: "Arredondamento salvo.",
    hold: "Segurar pré-faturas até a revisão por caso",
    holdHelp:
      "Ligado, uma regra só gera pré-fatura quando todos os lançamentos cobráveis do período estiverem revisados por caso; até lá, ela fica com uma pendência de faturamento dizendo quantos lançamentos faltam.",
  },
  en: {
    title: "Value of time",
    rounding: "Rounding of each time entry's value",
    "rounding.two-decimals": "To the cent, per time entry",
    "rounding.raw": "Unrounded (rounded on the pre-bill total only)",
    help: "A time entry's value is the hourly rate times its billable time. Rounding to the cent per entry is the default; firms that came from SISJURI keep unrounded values, as it stored them.",
    save: "Save rounding",
    saved: "Rounding saved.",
    hold: "Hold prebills until matter review",
    holdHelp:
      "When on, an arrangement gets a prebill only once every billable entry of the period has been reviewed by matter; until then it gets a billing issue saying how many entries are left.",
  },
  es: {
    title: "Valor de las horas",
    rounding: "Redondeo del valor de cada registro",
    "rounding.two-decimals": "Al centavo, en cada registro",
    "rounding.raw": "Sin redondear (solo en el total de la prefactura)",
    help: "El valor de un registro es la tarifa horaria por el tiempo facturable. Redondear al centavo en cada registro es lo predeterminado; los estudios que vienen de SISJURI mantienen el valor sin redondear, como él lo guardaba.",
    save: "Guardar redondeo",
    saved: "Redondeo guardado.",
    hold: "Retener prefacturas hasta la revisión por asunto",
    holdHelp:
      "Activado, un acuerdo solo genera prefactura cuando todos los registros facturables del período estén revisados por asunto; hasta entonces tiene una pendiente de facturación que dice cuántos registros faltan.",
  },
});

/** Billing on Configurações: how each Time Entry's value is rounded (Tenant Setting `billing.valuationRounding`, ADR-0041 §1). */
export function ValuationSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m } = useI18n(messages);
  const [value, setValue] = useState<string | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const shown = value ?? String(settings?.values[ROUNDING] ?? "two-decimals");
  const [hold, setHold] = useState<boolean | null>(null);
  const shownHold = hold ?? settings?.values[HOLD] === true;

  async function save() {
    if (!settings) return;
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [ROUNDING]: shown, [HOLD]: shownHold },
    });
    if (!result.ok) return setBanner({ kind: "error", text: result.problems[0]?.message ?? result.message });
    setValue(null);
    setHold(null);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-valuation-heading"
      data-tour="settings-valuation"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-valuation-heading" className="text-base font-semibold">
        <Icon name="payments" className="mr-1 align-[-3px]" /> {m.title}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      <Field id="setting-valuation-rounding" label={m.rounding} help={m.help} className="max-w-md">
        <Select value={shown} disabled={!settings} onChange={(e) => setValue(e.target.value)}>
          <option value="two-decimals">{m["rounding.two-decimals"]}</option>
          <option value="raw">{m["rounding.raw"]}</option>
        </Select>
      </Field>
      <div className="flex flex-col gap-1" data-field="setting-valuation-hold">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            checked={shownHold}
            disabled={!settings}
            aria-describedby="setting-valuation-hold-help"
            onChange={(e) => setHold(e.target.checked)}
          />
          {m.hold}
        </label>
        <p id="setting-valuation-hold-help" className="text-xs text-muted-foreground">
          {m.holdHelp}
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
