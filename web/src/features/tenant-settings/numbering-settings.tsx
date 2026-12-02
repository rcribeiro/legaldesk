import { useEffect, useState } from "react";

import { failureText } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText as describe } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import { Checkbox, Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";
import { formatMatterCode } from "./matter-code";
import { numberingMessages } from "./numbering-messages";

const SCOPE = "legal.matterNumberScope";
const FORMAT = "legal.matterCodeFormat";
const MANUAL = "legal.manualNumbers";

type Form = { scope: string; format: string; manual: boolean };
type Status = { total: number; rewritten: number; format: string };

const fromValues = (values: Record<string, unknown>): Form => ({
  scope: values[SCOPE] === "tenant" ? "tenant" : "client",
  format: typeof values[FORMAT] === "string" ? (values[FORMAT] as string) : "{client}/{number}",
  manual: values[MANUAL] === "allowed",
});

/**
 * Matter and Client numbering (Tenant Settings, ADR-0049) on Administração › Configurações: per Client or for the whole
 * firm, the Matter Code format with a live example, and whether codes may be typed. After a format change the existing codes
 * are rewritten in the background; the section shows the progress until it ends.
 */
export function NumberingSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m, format: fill, date, count } = useI18n(numberingMessages);
  const { m: pm } = useI18n(problemMessages);
  const [form, setForm] = useState<Form | null>(null);
  const [dirty, setDirty] = useState(false);
  const [loadedVersion, setLoadedVersion] = useState<number | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [status, setStatus] = useState<Status | null>(null);
  const { confirm, dialog } = useConfirm();

  if (settings && settings.version !== loadedVersion) {
    setLoadedVersion(settings.version);
    if (!dirty || !form) setForm(fromValues(settings.values));
  }

  // The rewrite's progress, every 5 s while it runs.
  useEffect(() => {
    let stop = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const poll = () =>
      void api.get<Status>("/api/matters/numbering/rewrite").then((r) => {
        if (stop || !r.ok) return;
        setStatus(r.data);
        if (r.data.rewritten < r.data.total) timer = setTimeout(poll, 5000);
      });
    poll();
    return () => {
      stop = true;
      clearTimeout(timer);
    };
  }, [api, loadedVersion]);

  const problemText = (p: ApiProblem) => describe(p, pm, date, pm.endOfDay);
  const example = form ? formatMatterCode(form.format.trim(), "1023", "7") : null;

  async function save() {
    if (!settings || !form) return;
    setBanner(null);
    const pattern = form.format.trim();
    if (!example) {
      setErrors({ [FORMAT]: pm["format-invalid"] });
      return setBanner({ kind: "error", text: pm.attention });
    }
    if (form.scope === "client" && !pattern.includes("{client}")) {
      setErrors({ [FORMAT]: m.needsClient });
      return setBanner({ kind: "error", text: pm.attention });
    }
    // A new format rewrites every Matter Code: say how many before going on.
    const saved = fromValues(settings.values).format;
    if (pattern !== saved) {
      const all = await api.get<{ total: number }>("/api/matters?pageSize=1");
      const total = all.ok ? all.data.total : 0;
      if (
        total > 0 &&
        !(await confirm({
          title: m.confirmTitle,
          description: fill(m.confirmBody, { count: count(total), example: example ?? "" }),
          confirmLabel: m.save,
        }))
      )
        return;
    }
    setBusy(true);
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [SCOPE]: form.scope, [FORMAT]: pattern, [MANUAL]: form.manual ? "allowed" : "none" },
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path.replace(/^settings\./, ""), problemText(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, problemText, pm, (p) => [FORMAT, SCOPE].includes(p.replace(/^settings\./, ""))),
      });
      return;
    }
    setErrors({});
    setDirty(false);
    await onSaved(result.data);
    setBanner({ kind: "ok", text: fill(m.saved, { version: result.data.version }) });
  }

  const edit = (next: Form) => {
    setForm(next);
    setDirty(true);
  };

  return (
    <form
      noValidate
      aria-labelledby="settings-numbering-heading"
      data-tour="settings-numbering"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-numbering-heading" className="text-base font-semibold">
        <Icon name="tag" className="mr-1 align-[-3px]" /> {m.title}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
          {banner.text}
        </p>
      )}
      {status && status.rewritten < status.total && (
        <p role="status" className="text-sm text-muted-foreground">
          <Icon name="sync" className="mr-1 align-[-2px]" />
          {fill(m.rewriting, { done: count(status.rewritten), total: count(status.total) })}
        </p>
      )}
      <Field id="setting-matter-scope" label={m.scope} help={m.scopeHelp} error={errors[SCOPE]} className="max-w-md">
        <Select
          value={form?.scope ?? "client"}
          disabled={!form}
          onChange={(e) => form && edit({ ...form, scope: e.target.value })}
        >
          <option value="client">{m.scopeClient}</option>
          <option value="tenant">{m.scopeTenant}</option>
        </Select>
      </Field>
      <Field
        id="setting-matter-format"
        label={m.format}
        help={m.formatHelp}
        error={errors[FORMAT]}
        className="max-w-md"
      >
        <Input
          value={form?.format ?? ""}
          maxLength={40}
          disabled={!form}
          aria-describedby="setting-matter-format-example"
          onChange={(e) => form && edit({ ...form, format: e.target.value })}
        />
      </Field>
      <p
        id="setting-matter-format-example"
        aria-live="polite"
        className="-mt-2 text-sm tabular-nums"
        data-testid="format-example"
      >
        {example ? fill(m.example, { example }) : pm["format-invalid"]}
      </p>
      <label className="flex items-start gap-2 text-sm">
        <Checkbox
          checked={form?.manual ?? false}
          disabled={!form}
          aria-describedby="setting-manual-help"
          onChange={(e) => form && edit({ ...form, manual: e.target.checked })}
        />
        <span>
          {m.manual}
          <span id="setting-manual-help" className="block text-xs text-muted-foreground">
            {m.manualHelp}
          </span>
        </span>
      </label>
      {dialog}
      <div>
        <Button type="submit" disabled={busy || !form}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
