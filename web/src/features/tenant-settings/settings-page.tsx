import { useEffect, useState } from "react";

import { failureText } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText as describe } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { ClientPicker } from "@/features/matters/client-picker";
import { loadMatter, type PickedMatter } from "@/features/time-entries/api";
import { MatterPicker } from "@/features/time-entries/matter-picker";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { ExportSettings } from "./export-settings";
import { CapSettings } from "./cap-settings";
import { FixedFeeSettings } from "./fixed-fee-settings";
import { InvoiceSettings } from "./invoice-settings";
import { HolidaySettings } from "./holiday-settings";
import { IndicatorSettings } from "./indicator-settings";
import { ReminderSettings } from "./reminder-settings";
import { CutoffSettings, type SettingsResponse } from "./cutoff-settings";
import { tenantSettingsMessages } from "./messages";
import { NumberingSettings } from "./numbering-settings";
import { PrebillReviewSettings } from "./prebill-review-settings";
import { ValuationSettings } from "./valuation-settings";

const INCREMENT = "timeExpense.billingIncrementMinutes";
const CLIENT = "timeExpense.complementaryTimeClientId";
const MATTER = "timeExpense.vacationMatterId";
const VACATION_TYPE = "timeExpense.vacationActivityTypeId";
const JUSTIFY_CUTS = "timeExpense.justifyBillableCuts";
const SHOW_PRODUCTIVE = "timeExpense.showProductiveTime";

type ClientRef = { id: string; code: string; name: string };

/**
 * Tenant Settings (Tenant Admin › Configurações). Each save publishes a new version of the Tenant's configuration, so it can
 * be rolled back like any other change (ADR-0019, ADR-0044). Sections are grouped by area; Time entries is the first.
 */
export function SettingsPage() {
  const api = useApiClient();
  const { m, format, date } = useI18n(tenantSettingsMessages);
  const { m: pm } = useI18n(problemMessages);
  const [loaded, setLoaded] = useState<SettingsResponse | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [increment, setIncrement] = useState("");
  const [client, setClient] = useState<ClientRef | null>(null);
  const [matter, setMatter] = useState<PickedMatter | null>(null);
  const [justifyCuts, setJustifyCuts] = useState(false);
  const [showProductive, setShowProductive] = useState(false);
  const [vacationType, setVacationType] = useState("");
  const activityTypes = useApi<{ id: string; name: string }[]>("/api/activity-types?active=true");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  async function apply(settings: SettingsResponse) {
    setLoaded(settings);
    setIncrement(String(settings.values[INCREMENT] ?? ""));
    setJustifyCuts(settings.values[JUSTIFY_CUTS] === true);
    setShowProductive(settings.values[SHOW_PRODUCTIVE] === true);
    setVacationType(
      typeof settings.values[VACATION_TYPE] === "string" ? (settings.values[VACATION_TYPE] as string) : "",
    );
    const matterId = settings.values[MATTER];
    setMatter(typeof matterId === "string" ? await loadMatter(api, matterId) : null);
    const clientId = settings.values[CLIENT];
    if (typeof clientId === "string") {
      const r = await api.get<{ id: string; code: string; person: { name: string } }>(`/api/clients/${clientId}`);
      setClient(
        r.ok ? { id: r.data.id, code: r.data.code, name: r.data.person.name } : { id: clientId, code: "", name: "" },
      );
    } else {
      setClient(null);
    }
  }

  useEffect(() => {
    let current = true;
    void api.get<SettingsResponse>("/api/configuration/settings").then((r) => {
      if (!current) return;
      if (r.ok) void apply(r.data);
      else setLoadError(r.message);
    });
    return () => {
      current = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- load once; apply only sets state
  }, [api]);

  const problemText = (p: ApiProblem) => describe(p, pm, date, pm.endOfDay);

  async function save() {
    if (!loaded) return;
    setBanner(null);
    const minutes = Number(increment);
    if (!/^\d{1,2}$/.test(increment.trim()) || minutes < 1 || minutes > 60) {
      setErrors({ [INCREMENT]: m.incrementInvalid });
      setBanner({ kind: "error", text: pm.attention });
      return;
    }
    setBusy(true);
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: loaded.version,
      values: {
        [INCREMENT]: minutes,
        [CLIENT]: client?.id ?? null,
        [MATTER]: client && matter ? matter.id : null,
        [VACATION_TYPE]: vacationType || null,
        [JUSTIFY_CUTS]: justifyCuts,
        [SHOW_PRODUCTIVE]: showProductive,
      },
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path.replace(/^settings\./, ""), problemText(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, problemText, pm, (p) =>
          [CLIENT, INCREMENT, MATTER, VACATION_TYPE].includes(p.replace(/^settings\./, "")),
        ),
      });
      return;
    }
    setErrors({});
    await apply(result.data);
    setBanner({ kind: "ok", text: format(m.saved, { version: result.data.version }) });
  }

  if (loadError) return <p role="alert">{loadError}</p>;

  return (
    <section className="flex max-w-3xl flex-col gap-4" aria-labelledby="settings-heading">
      <h1 id="settings-heading" className="text-xl font-semibold">
        {m.title}
      </h1>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
          {banner.text}
        </p>
      )}
      {(loaded?.warnings ?? []).length > 0 && (
        <ul role="alert" className="flex flex-col gap-1 rounded-lg border border-warning p-3 text-sm text-warning">
          {loaded!.warnings!.map((w) => (
            <li key={w.path}>
              <Icon name="warning" className="mr-1 align-[-2px]" />
              {format(m.staleSetting, { problem: problemText(w) })}
            </li>
          ))}
        </ul>
      )}
      <form
        noValidate
        aria-labelledby="settings-time-heading"
        data-tour="settings-time-entries"
        className="flex flex-col gap-4 rounded-lg border bg-card p-4"
        onSubmit={(e) => {
          e.preventDefault();
          void save();
        }}
      >
        <h2 id="settings-time-heading" className="text-base font-semibold">
          <Icon name="schedule" className="mr-1 align-[-3px]" /> {m.timeEntries}
        </h2>
        <Field
          id="setting-increment"
          label={m.increment}
          required
          help={m.incrementHelp}
          error={errors[INCREMENT]}
          className="w-64"
        >
          <Input
            inputMode="numeric"
            value={increment}
            disabled={!loaded}
            onChange={(e) => setIncrement(e.target.value)}
          />
        </Field>
        <Field
          id="setting-client"
          label={m.complementaryClient}
          help={m.complementaryClientHelp}
          error={errors[CLIENT]}
        >
          {client ? (
            <div id="setting-client" className="flex flex-wrap items-center gap-2 text-sm">
              <span data-testid="complementary-client">
                <span className="text-muted-foreground tabular-nums">{client.code}</span> · {client.name}
              </span>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  setClient(null);
                  setMatter(null);
                }}
              >
                <Icon name="close" size="sm" /> {m.removeClient}
              </Button>
            </div>
          ) : (
            <ClientPicker
              id="setting-client"
              label={m.chooseClient}
              onPick={(c) => {
                setClient({ id: c.id, code: c.code, name: c.name });
                setMatter(null);
              }}
            />
          )}
        </Field>
        <Field
          id="setting-vacation-matter"
          label={m.vacationMatter}
          help={client ? m.vacationMatterHelp : m.vacationMatterNeedsClient}
          error={errors[MATTER]}
          className="max-w-md"
        >
          {client ? (
            <MatterPicker key={client.id} clientId={client.id} value={matter} onChange={setMatter} />
          ) : (
            <Input disabled value="" placeholder={m.none} />
          )}
        </Field>
        <Field
          id="setting-vacation-type"
          label={m.vacationActivityType}
          help={m.vacationActivityTypeHelp}
          error={errors[VACATION_TYPE]}
          className="max-w-md"
        >
          <Select value={vacationType} disabled={!loaded} onChange={(e) => setVacationType(e.target.value)}>
            <option value="">{m.none}</option>
            {(activityTypes.status === "ok" ? activityTypes.data : []).map((t) => (
              <option key={t.id} value={t.id}>
                {t.name}
              </option>
            ))}
          </Select>
        </Field>
        <div className="flex flex-col gap-1" data-field="setting-justify-cuts">
          <label className="flex items-center gap-2 text-sm font-semibold">
            <Checkbox
              id="setting-justify-cuts"
              aria-describedby="setting-justify-cuts-help"
              checked={justifyCuts}
              disabled={!loaded}
              onChange={(e) => setJustifyCuts(e.target.checked)}
            />
            {m.justifyCuts}
          </label>
          <p id="setting-justify-cuts-help" className="pl-6 text-xs text-muted-foreground">
            {m.justifyCutsHelp}
          </p>
        </div>
        <div className="flex flex-col gap-1" data-field="setting-show-productive">
          <label className="flex items-center gap-2 text-sm font-semibold">
            <Checkbox
              id="setting-show-productive"
              aria-describedby="setting-show-productive-help"
              checked={showProductive}
              disabled={!loaded}
              onChange={(e) => setShowProductive(e.target.checked)}
            />
            {m.showProductive}
          </label>
          <p id="setting-show-productive-help" className="pl-6 text-xs text-muted-foreground">
            {m.showProductiveHelp}
          </p>
        </div>
        <div>
          <Button type="submit" disabled={busy || !loaded}>
            <Icon name="save" /> {m.save}
          </Button>
        </div>
      </form>
      <CutoffSettings settings={loaded} onSaved={apply} />
      <ReminderSettings settings={loaded} onSaved={apply} />
      <ExportSettings settings={loaded} onSaved={apply} />
      <HolidaySettings settings={loaded} onSaved={apply} />
      <IndicatorSettings settings={loaded} onSaved={apply} />
      <FixedFeeSettings settings={loaded} onSaved={apply} />
      <CapSettings settings={loaded} onSaved={apply} />
      <PrebillReviewSettings settings={loaded} onSaved={apply} />
      <InvoiceSettings settings={loaded} onSaved={apply} />
      <NumberingSettings settings={loaded} onSaved={apply} />
      <ValuationSettings settings={loaded} onSaved={apply} />
    </section>
  );
}
