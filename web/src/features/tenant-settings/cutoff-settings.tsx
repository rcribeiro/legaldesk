import { useState } from "react";

import { failureText } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText as describe } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { cutoffMessages } from "./cutoff-messages";

/** GET/PUT /api/configuration/settings, as the settings page reads it. */
export type SettingsResponse = { version: number; values: Record<string, unknown>; warnings?: ApiProblem[] };

const KEY = "timeExpense.cutoff.";
const MONTHLY = `${KEY}monthly`;
const SEMI_MONTHLY = `${KEY}semiMonthly`;
const DAY_OF_MONTH = `${KEY}dayOfMonth`;
const WEEKLY = `${KEY}weekly`;
const ROLLING = `${KEY}rollingBusinessDays`;
/** The Grace Window of Rejected entries (ADR-0042 §4), business days: shown with the Cut-off it opens. */
const GRACE = "timeExpense.rejectedGraceDays";
const WITH_TOLERANCE = [MONTHLY, SEMI_MONTHLY, DAY_OF_MONTH, WEEKLY] as const;
const WEEKDAYS = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"] as const;

type Tolerance = { days: string; time: string };
type Form = {
  monthly: boolean;
  semiMonthly: boolean;
  dayOfMonth: string;
  weekly: string;
  rolling: string;
  grace: string;
  tolerance: Record<(typeof WITH_TOLERANCE)[number], Tolerance>;
};

function fromValues(values: Record<string, unknown>): Form {
  const text = (key: string) => (values[key] === null || values[key] === undefined ? "" : String(values[key]));
  return {
    monthly: values[MONTHLY] === true,
    semiMonthly: values[SEMI_MONTHLY] === true,
    dayOfMonth: text(DAY_OF_MONTH),
    weekly: text(WEEKLY),
    rolling: text(ROLLING),
    grace: text(GRACE) || "2",
    tolerance: Object.fromEntries(
      WITH_TOLERANCE.map((k) => [k, { days: text(`${k}ToleranceDays`) || "0", time: text(`${k}ToleranceTime`) }]),
    ) as Form["tolerance"],
  };
}

/**
 * The Cut-off (Tenant Setting, ADR-0042) on Administração › Configurações: which period kinds close past days, and each
 * one's tolerance in business days and time. Saving publishes a new configuration version with only these settings.
 */
export function CutoffSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(cutoffMessages);
  const { m: pm } = useI18n(problemMessages);
  const [form, setForm] = useState<Form | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [loadedVersion, setLoadedVersion] = useState<number | null>(null);

  const [dirty, setDirty] = useState(false);
  const edit = (next: Form) => {
    setForm(next);
    setDirty(true);
  };

  // Take the published values when a new version is loaded (this form's save, or the other section's), unless the User has
  // unsaved edits here: those stay, and saving them is checked against the new version.
  if (settings && settings.version !== loadedVersion) {
    setLoadedVersion(settings.version);
    if (!dirty || !form) setForm(fromValues(settings.values));
  }

  const problemText = (p: ApiProblem) => describe(p, pm, date, pm.endOfDay);
  const kindOn = (f: Form, k: (typeof WITH_TOLERANCE)[number]) =>
    k === MONTHLY ? f.monthly : k === SEMI_MONTHLY ? f.semiMonthly : k === DAY_OF_MONTH ? !!f.dayOfMonth : !!f.weekly;

  function validate(f: Form): Record<string, string> {
    const found: Record<string, string> = {};
    if (f.rolling && !(/^\d{1,2}$/.test(f.rolling) && +f.rolling >= 1 && +f.rolling <= 60))
      found[ROLLING] = m.rollingInvalid;
    if (!/^\d{1,2}$/.test(f.grace) || +f.grace > 30) found[GRACE] = m.graceInvalid;
    for (const k of WITH_TOLERANCE) {
      if (!kindOn(f, k)) continue;
      const t = f.tolerance[k];
      if (!/^\d{1,2}$/.test(t.days) || +t.days > 30) found[`${k}ToleranceDays`] = m.toleranceDaysInvalid;
      if (t.time && !/^([01]\d|2[0-3]):[0-5]\d$/.test(t.time)) found[`${k}ToleranceTime`] = pm["invalid-time"];
    }
    return found;
  }

  async function save() {
    if (!settings || !form) return;
    setBanner(null);
    const found = validate(form);
    setErrors(found);
    if (Object.keys(found).length) return setBanner({ kind: "error", text: pm.attention });
    const values: Record<string, unknown> = {
      [MONTHLY]: form.monthly,
      [SEMI_MONTHLY]: form.semiMonthly,
      [DAY_OF_MONTH]: form.dayOfMonth ? Number(form.dayOfMonth) : null,
      [WEEKLY]: form.weekly || null,
      [ROLLING]: form.rolling ? Number(form.rolling) : null,
      [GRACE]: Number(form.grace),
    };
    // A kind that is off keeps no tolerance, so turning it on later starts from the defaults.
    for (const k of WITH_TOLERANCE) {
      const on = kindOn(form, k);
      values[`${k}ToleranceDays`] = on ? Number(form.tolerance[k].days) : null;
      values[`${k}ToleranceTime`] = on && form.tolerance[k].time ? form.tolerance[k].time : null;
    }
    setBusy(true);
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values,
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path.replace(/^settings\./, ""), problemText(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, problemText, pm, (p) => {
          const key = p.replace(/^settings\./, "");
          return [GRACE, ROLLING, WEEKLY].includes(key) || /Tolerance(Days|Time)$/.test(key);
        }),
      });
      return;
    }
    setDirty(false);
    await onSaved(result.data);
    setBanner({ kind: "ok", text: format(m.saved, { version: result.data.version }) });
  }

  const tolerance = (k: (typeof WITH_TOLERANCE)[number], id: string) =>
    form &&
    kindOn(form, k) && (
      <div className="flex flex-wrap gap-3 pl-6">
        <Field
          id={`${id}-days`}
          label={m.toleranceDays}
          help={k === WEEKLY ? m.weeklyToleranceDaysHelp : m.toleranceDaysHelp}
          error={errors[`${k}ToleranceDays`]}
          className="w-56"
        >
          <Input
            inputMode="numeric"
            value={form.tolerance[k].days}
            onChange={(e) =>
              setForm({
                ...form,
                tolerance: { ...form.tolerance, [k]: { ...form.tolerance[k], days: e.target.value } },
              })
            }
          />
        </Field>
        <Field
          id={`${id}-time`}
          label={m.toleranceTime}
          help={k === WEEKLY ? m.weeklyToleranceTimeHelp : m.toleranceTimeHelp}
          error={errors[`${k}ToleranceTime`]}
          className="w-56"
        >
          <Input
            type="time"
            value={form.tolerance[k].time}
            onChange={(e) =>
              setForm({
                ...form,
                tolerance: { ...form.tolerance, [k]: { ...form.tolerance[k], time: e.target.value } },
              })
            }
          />
        </Field>
      </div>
    );

  return (
    <form
      noValidate
      aria-labelledby="settings-cutoff-heading"
      data-tour="settings-cutoff"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-cutoff-heading" className="text-base font-semibold">
        <Icon name="lock_clock" className="mr-1 align-[-3px]" /> {m.title}
      </h2>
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
      {form && (
        <>
          <fieldset className="flex flex-col gap-2" data-field="cutoff-monthly-on">
            <label className="flex items-center gap-2 text-sm font-semibold">
              <Checkbox
                aria-describedby="cutoff-monthly-on-help"
                checked={form.monthly}
                onChange={(e) => edit({ ...form, monthly: e.target.checked })}
              />
              {m.monthly}
            </label>
            <p id="cutoff-monthly-on-help" className="pl-6 text-xs text-muted-foreground">
              {m.monthlyHelp}
            </p>
            {tolerance(MONTHLY, "cutoff-monthly")}
          </fieldset>
          <fieldset className="flex flex-col gap-2" data-field="cutoff-semi-monthly-on">
            <label className="flex items-center gap-2 text-sm font-semibold">
              <Checkbox
                aria-describedby="cutoff-semi-monthly-on-help"
                checked={form.semiMonthly}
                onChange={(e) => edit({ ...form, semiMonthly: e.target.checked })}
              />
              {m.semiMonthly}
            </label>
            <p id="cutoff-semi-monthly-on-help" className="pl-6 text-xs text-muted-foreground">
              {m.semiMonthlyHelp}
            </p>
            {tolerance(SEMI_MONTHLY, "cutoff-semi-monthly")}
          </fieldset>
          <fieldset className="flex flex-col gap-2">
            <Field id="cutoff-day-of-month" label={m.dayOfMonth} help={m.dayOfMonthHelp} className="w-64">
              <Select value={form.dayOfMonth} onChange={(e) => edit({ ...form, dayOfMonth: e.target.value })}>
                <option value="">{m.off}</option>
                {Array.from({ length: 31 }, (_, i) => String(i + 1)).map((d) => (
                  <option key={d} value={d}>
                    {d}
                  </option>
                ))}
              </Select>
            </Field>
            {tolerance(DAY_OF_MONTH, "cutoff-day-of-month-tolerance")}
          </fieldset>
          <fieldset className="flex flex-col gap-2">
            <Field id="cutoff-weekly" label={m.weekly} help={m.weeklyHelp} error={errors[WEEKLY]} className="w-64">
              <Select value={form.weekly} onChange={(e) => edit({ ...form, weekly: e.target.value })}>
                <option value="">{m.off}</option>
                {WEEKDAYS.map((d) => (
                  <option key={d} value={d}>
                    {m[`weekday.${d}`]}
                  </option>
                ))}
              </Select>
            </Field>
            {tolerance(WEEKLY, "cutoff-weekly-tolerance")}
          </fieldset>
          <Field id="cutoff-rolling" label={m.rolling} help={m.rollingHelp} error={errors[ROLLING]} className="w-64">
            <Input
              inputMode="numeric"
              value={form.rolling}
              placeholder={m.off}
              onChange={(e) => edit({ ...form, rolling: e.target.value })}
            />
          </Field>
          <Field id="cutoff-grace" label={m.grace} help={m.graceHelp} error={errors[GRACE]} className="w-64">
            <Input inputMode="numeric" value={form.grace} onChange={(e) => edit({ ...form, grace: e.target.value })} />
          </Field>
        </>
      )}
      <div>
        <Button type="submit" disabled={busy || !form}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
