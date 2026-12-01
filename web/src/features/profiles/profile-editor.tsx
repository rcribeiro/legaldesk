import { useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { AREAS, type PermissionDefinition, type Profile } from "./api";
import { profileMessages } from "./messages";

type Draft = { name: string; description: string; isDefault: boolean; permissions: string[] };

/**
 * Creates or edits a Profile: name, description, default flag and its Permissions grouped by area, the timesheet
 * exemptions last (ADR-0036). `/profiles/new?from=<id>` starts from another Profile's Permissions (Duplicar). The
 * Administrator Profile is shown read-only.
 */
export function ProfileEditor() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const from = params.get("from");
  const loadId = id ?? from;
  const profile = useApi<Profile>(loadId ? `/api/access/profiles/${loadId}` : null);
  const catalogue = useApi<PermissionDefinition[]>("/api/access/permissions");
  const { m } = useI18n(profileMessages);

  if (loadId && profile.status !== "ok") {
    return (
      <p role={profile.status === "error" ? "alert" : "status"}>
        {profile.status === "error" ? profile.message : m.loading}
      </p>
    );
  }
  if (catalogue.status !== "ok") {
    return (
      <p role={catalogue.status === "error" ? "alert" : "status"}>
        {catalogue.status === "error" ? catalogue.message : m.loading}
      </p>
    );
  }
  const loaded = profile.status === "ok" ? profile.data : null;
  return (
    <Editor
      key={loaded ? `${loaded.id}-${loaded.version}` : "new"}
      existing={id ? loaded : null}
      template={!id ? loaded : null}
      catalogue={catalogue.data}
    />
  );
}

function Editor({
  existing,
  template,
  catalogue,
}: {
  existing: Profile | null;
  template: Profile | null;
  catalogue: PermissionDefinition[];
}) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { reload } = useAccess();
  const { m, format } = useI18n(profileMessages);
  const { m: pm } = useI18n(problemMessages);
  const labels = m as unknown as Record<string, string>;
  const [draft, setDraft] = useState<Draft>({
    name: existing?.name ?? "",
    description: existing?.description ?? template?.description ?? "",
    isDefault: existing?.isDefault ?? false,
    permissions: existing?.permissions ?? (template?.allPermissions ? [] : (template?.permissions ?? [])),
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const locked = existing?.locked ?? false;

  const problemText = (p: ApiProblem) =>
    p.code === "duplicate-name" ? m.duplicateName : p.code in pm ? pm[p.code as keyof typeof pm] : p.message;
  const toggle = (key: string, on: boolean) =>
    setDraft((d) => ({ ...d, permissions: on ? [...d.permissions, key] : d.permissions.filter((p) => p !== key) }));

  async function save() {
    setBanner(null);
    if (!draft.name.trim()) {
      setErrors({ name: pm.required });
      setBanner(pm.attention);
      return;
    }
    setBusy(true);
    const body = {
      version: existing?.version,
      ...draft,
      name: draft.name.trim(),
      description: draft.description.trim() || null,
    };
    const result = existing
      ? await api.put<Profile>(`/api/access/profiles/${existing.id}`, body)
      : await api.post<Profile>("/api/access/profiles", body);
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, problemText(p)])));
      setBanner(failureText(result, problemText, pm, onFields("description", "name", "permissions")));
      return;
    }
    reload(); // the User's own Active Profile may have changed
    navigate(`/profiles?saved=${encodeURIComponent(result.data.name)}`);
  }

  return (
    <section className="flex max-w-3xl flex-col gap-4" aria-labelledby="profile-heading">
      <p>
        <Link to="/profiles" className="text-sm text-muted-foreground hover:underline">
          <Icon name="arrow_back" size="sm" className="mr-1 align-[-3px]" />
          {m.back}
        </Link>
      </p>
      <h1 id="profile-heading" className="text-xl font-semibold">
        {existing ? existing.name : m.newProfile}
      </h1>
      {locked && (
        <p className="rounded-lg border bg-muted p-3 text-sm" role="note">
          <Icon name="lock" size="sm" className="mr-1 align-[-3px]" />
          {m.lockedNotice}
        </p>
      )}
      {banner && (
        <p role="alert" className="text-destructive">
          {banner}
        </p>
      )}
      <form
        noValidate
        className="flex flex-col gap-4"
        data-tour="profile-form"
        onSubmit={(e) => {
          e.preventDefault();
          void save();
        }}
      >
        <Field id="profile-name" label={m.name} required error={errors.name}>
          <Input
            value={draft.name}
            maxLength={100}
            readOnly={locked}
            autoFocus={!locked}
            onChange={(e) => setDraft({ ...draft, name: e.target.value })}
          />
        </Field>
        <Field id="profile-description" label={m.description} error={errors.description}>
          <Textarea
            rows={2}
            maxLength={500}
            readOnly={locked}
            value={draft.description}
            onChange={(e) => setDraft({ ...draft, description: e.target.value })}
          />
        </Field>
        <div className="flex flex-col gap-1">
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              checked={draft.isDefault}
              disabled={locked || !!existing?.isDefault}
              aria-describedby="profile-default-help"
              onChange={(e) => setDraft({ ...draft, isDefault: e.target.checked })}
            />
            {m.isDefault}
          </label>
          <p id="profile-default-help" className="text-xs text-muted-foreground">
            {existing?.isDefault ? `${m.isDefaultHelp} ${m.defaultLockedHelp}` : m.isDefaultHelp}
          </p>
        </div>

        <h2 className="text-base font-semibold">{m.permissions}</h2>
        {errors.permissions && (
          <p role="alert" className="text-sm text-destructive">
            {errors.permissions}
          </p>
        )}
        <div className="flex flex-col gap-4" data-tour="profile-permissions">
          {AREAS.map((area) => (
            <fieldset key={area} className="flex flex-col gap-2 rounded-lg border p-4">
              <legend className="px-1 text-sm font-semibold">{labels[`area.${area}`]}</legend>
              {area === "Registers" && <p className="text-xs text-muted-foreground">{m.areaRegistersHelp}</p>}
              {area === "Time" && <p className="text-xs text-muted-foreground">{m.areaTimeHelp}</p>}
              {area === "TimeExemptions" && <p className="text-xs text-muted-foreground">{m.areaExemptionsHelp}</p>}
              {catalogue
                .filter((p) => p.area === area)
                .map((p) => (
                  <label key={p.key} className="flex items-center gap-2 text-sm">
                    <Checkbox
                      name={p.key}
                      checked={locked || draft.permissions.includes(p.key)}
                      disabled={locked}
                      onChange={(e) => toggle(p.key, e.target.checked)}
                    />
                    {labels[`permission.${p.key}`] ?? p.key}
                  </label>
                ))}
            </fieldset>
          ))}
        </div>

        {!locked && (
          <div className="flex gap-2">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => navigate("/profiles")}>
              {m.cancel}
            </Button>
          </div>
        )}
        {existing && (
          <p className="text-xs text-muted-foreground">
            {format(m.permissionsCount, { count: existing.permissions.length })}
          </p>
        )}
      </form>
    </section>
  );
}
