import { useEffect, useState } from "react";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { ClientPicker } from "@/features/matters/client-picker";
import { useI18n } from "@/i18n/i18n";

import { tenantSettingsMessages } from "./messages";

/** GET/PUT /api/configuration/settings (ADR-0044): the published version and every setting's value, defaults applied. */
type SettingsResponse = { version: number; values: Record<string, unknown> };

const INCREMENT = "timeExpense.billingIncrementMinutes";
const CLIENT = "timeExpense.complementaryTimeClientId";
const MATTER = "timeExpense.vacationMatterId";

type ClientRef = { id: string; code: string; name: string };
type MatterOption = { id: string; number: string; title: string };

/**
 * Tenant Settings (Tenant Admin › Configurações). Each save publishes a new version of the Tenant's configuration, so it can
 * be rolled back like any other change (ADR-0019, ADR-0044). Sections are grouped by area; Time entries is the first.
 */
export function SettingsPage() {
  const api = useApiClient();
  const { m, format } = useI18n(tenantSettingsMessages);
  const { m: pm } = useI18n(problemMessages);
  const [loaded, setLoaded] = useState<SettingsResponse | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [increment, setIncrement] = useState("");
  const [client, setClient] = useState<ClientRef | null>(null);
  const [matterId, setMatterId] = useState("");
  const [matters, setMatters] = useState<MatterOption[]>([]);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  async function apply(settings: SettingsResponse) {
    setLoaded(settings);
    setIncrement(String(settings.values[INCREMENT] ?? ""));
    setMatterId(typeof settings.values[MATTER] === "string" ? (settings.values[MATTER] as string) : "");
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

  // The Vacation Matter is one of the Complementary Time Client's Matters.
  useEffect(() => {
    if (!client) return;
    let current = true;
    void api
      .get<{ items: MatterOption[] }>(`/api/matters?clientId=${client.id}&pageSize=200`)
      .then((r) => current && setMatters(r.ok ? r.data.items : []));
    return () => {
      current = false;
    };
  }, [api, client]);

  const problemText = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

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
      values: { [INCREMENT]: minutes, [CLIENT]: client?.id ?? null, [MATTER]: client && matterId ? matterId : null },
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path.replace(/^settings\./, ""), problemText(p)])));
      setBanner({
        kind: "error",
        text: result.status === 409 ? pm.conflict : result.problems.length ? pm.attention : result.message,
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
                  setMatterId("");
                  setMatters([]);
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
                setMatterId("");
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
          <Select value={matterId} disabled={!client} onChange={(e) => setMatterId(e.target.value)}>
            <option value="">{m.none}</option>
            {matters.map((x) => (
              <option key={x.id} value={x.id}>
                {x.number} · {x.title}
              </option>
            ))}
          </Select>
        </Field>
        <div>
          <Button type="submit" disabled={busy || !loaded}>
            <Icon name="save" /> {m.save}
          </Button>
        </div>
      </form>
    </section>
  );
}
