import { useState } from "react";
import { Link } from "react-router";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { LEDES_FORMAT_LABELS, LEDES_FORMATS, type CodeSetSummary, type EbillingProfile, type LedesFormat } from "./api";
import { ebillingMessages } from "./messages";

/**
 * The Client screen's "E-billing" section (ADR-0037 §2; docs/specs/ebilling.md): whether the Client uses e-billing, the Code
 * Set its timekeepers pick codes from, the required codes and the LEDES format. Changing it needs `ebilling.manage`, and never
 * changes time already recorded.
 */
export function ClientEbillingCard({ clientId }: { clientId: string }) {
  const { can } = useAccess();
  const [refresh, setRefresh] = useState(0);
  // The form is rebuilt from the saved Profile, so the confirmation lives here and survives that.
  const [saved, setSaved] = useState(false);
  const profile = useApi<EbillingProfile>(`/api/clients/${clientId}/ebilling-profile?r=${refresh}`);
  const sets = useApi<CodeSetSummary[]>("/api/ebilling/code-sets");

  if (profile.status !== "ok") return null;
  return (
    <ProfileForm
      key={`${profile.data.version}-${refresh}`}
      clientId={clientId}
      profile={profile.data}
      sets={sets.status === "ok" ? sets.data : []}
      canEdit={can("ebilling.manage")}
      saved={saved}
      onSaved={() => {
        setSaved(true);
        setRefresh((r) => r + 1);
      }}
    />
  );
}

function ProfileForm({
  clientId,
  profile,
  sets,
  canEdit,
  saved,
  onSaved,
}: {
  clientId: string;
  profile: EbillingProfile;
  sets: CodeSetSummary[];
  canEdit: boolean;
  /** The previous form saved: show its confirmation. */
  saved: boolean;
  onSaved: () => void;
}) {
  const api = useApiClient();
  const { m } = useI18n(ebillingMessages);
  const { m: pm } = useI18n(problemMessages);
  const [enabled, setEnabled] = useState(profile.enabled);
  const [codeSetId, setCodeSetId] = useState(profile.codeSet?.id ?? "");
  const [requiresTask, setRequiresTask] = useState(profile.requiresTask);
  const [requiresActivity, setRequiresActivity] = useState(profile.requiresActivity);
  const [requiresExpense, setRequiresExpense] = useState(profile.requiresExpense);
  const [format, setFormat] = useState<LedesFormat | "">(profile.format ?? "");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(
    saved ? { kind: "ok", text: m.profileSaved } : null,
  );
  const [busy, setBusy] = useState(false);
  // The section reads first and edits on request, so the Client screen keeps one "Salvar" until the User asks for this one.
  const [editing, setEditing] = useState(false);
  // The current set stays choosable even when inactive (Profiles using it keep working); new choices are active sets only.
  const options = sets.filter((s) => s.active || s.id === profile.codeSet?.id);

  async function save() {
    const found: Record<string, string> = {};
    if (enabled && !codeSetId) found.codeSetId = pm.required;
    if (enabled && !format) found.format = pm.required;
    if (Object.keys(found).length) {
      setErrors(found);
      setBanner({ kind: "error", text: pm.attention });
      return;
    }
    setBusy(true);
    const result = await api.put<EbillingProfile>(`/api/clients/${clientId}/ebilling-profile`, {
      version: profile.version,
      enabled,
      codeSetId: codeSetId || null,
      requiresTask,
      requiresActivity,
      requiresExpense,
      format: format || null,
    });
    setBusy(false);
    if (!result.ok) {
      setErrors(
        Object.fromEntries(
          result.problems.map((p) => [p.path, p.code in pm ? pm[p.code as keyof typeof pm] : p.message]),
        ),
      );
      setBanner({
        kind: "error",
        text: failureText(
          result,
          (p) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message),
          pm,
          onFields("codeSetId", "format"),
        ),
      });
      return;
    }
    setErrors({});
    onSaved();
  }

  return (
    <section
      aria-labelledby="client-ebilling-heading"
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      data-tour="client-ebilling"
    >
      <h2 id="client-ebilling-heading" className="text-base font-semibold">
        {m.clientSection}
      </h2>
      <p className="text-sm text-muted-foreground">{m.clientIntro}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {!editing && (
        <>
          <dl className="grid gap-1 text-sm sm:grid-cols-[auto_1fr] sm:gap-x-3" data-testid="client-ebilling-summary">
            <dt className="font-semibold">{m.uses}</dt>
            <dd>{profile.enabled ? m.yes : m.no}</dd>
            {profile.enabled && (
              <>
                <dt className="font-semibold">{m.codeSet}</dt>
                <dd>{profile.codeSet ? `${profile.codeSet.key} · ${profile.codeSet.name}` : ""}</dd>
                <dt className="font-semibold">{m.format}</dt>
                <dd>{profile.format ? LEDES_FORMAT_LABELS[profile.format] : ""}</dd>
                <dt className="font-semibold">{m.requiredCodes}</dt>
                <dd>
                  {[
                    profile.requiresTask ? m.requiresTask : null,
                    profile.requiresActivity ? m.requiresActivity : null,
                    profile.requiresExpense ? m.requiresExpense : null,
                  ]
                    .filter(Boolean)
                    .join(", ")}
                </dd>
              </>
            )}
          </dl>
          <div className="flex flex-wrap items-center gap-3">
            <Button
              type="button"
              variant="ghost"
              disabled={!canEdit}
              aria-describedby={!canEdit ? "ebilling-locked" : undefined}
              onClick={() => {
                setBanner(null);
                setEditing(true);
              }}
            >
              <Icon name="edit" /> {m.changeProfile}
            </Button>
            {!canEdit && (
              <p id="ebilling-locked" className="text-xs text-muted-foreground">
                {m.noPermission}
              </p>
            )}
          </div>
        </>
      )}
      {editing && (
        <form
          noValidate
          aria-label={m.clientSection}
          onSubmit={(e) => {
            e.preventDefault();
            void save();
          }}
          className="flex flex-col gap-3"
        >
          <fieldset disabled={!canEdit} className="grid gap-3 sm:grid-cols-2">
            <label className="flex items-center gap-2 text-sm sm:col-span-2">
              <Checkbox name="ebilling-enabled" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
              {m.uses}
            </label>
            {enabled && (
              <>
                <Field id="ebilling-code-set" label={m.codeSet} required error={errors.codeSetId}>
                  <Select value={codeSetId} onChange={(e) => setCodeSetId(e.target.value)}>
                    <option value="">{options.length ? m.chooseCodeSet : m.noSets}</option>
                    {options.map((s) => (
                      <option key={s.id} value={s.id}>
                        {s.key} · {s.name}
                      </option>
                    ))}
                  </Select>
                </Field>
                <Field id="ebilling-format" label={m.format} required error={errors.format}>
                  <Select value={format} onChange={(e) => setFormat(e.target.value as LedesFormat | "")}>
                    <option value="">{m.chooseFormat}</option>
                    {LEDES_FORMATS.map((f) => (
                      <option key={f} value={f}>
                        {LEDES_FORMAT_LABELS[f]}
                      </option>
                    ))}
                  </Select>
                </Field>
                <fieldset className="flex flex-wrap gap-4 sm:col-span-2">
                  <legend className="mb-1 text-xs font-semibold tracking-[0.06em]">{m.requiredCodes}</legend>
                  <label className="flex items-center gap-2 text-sm">
                    <Checkbox checked={requiresTask} onChange={(e) => setRequiresTask(e.target.checked)} />
                    {m.requiresTask}
                  </label>
                  <label className="flex items-center gap-2 text-sm">
                    <Checkbox checked={requiresActivity} onChange={(e) => setRequiresActivity(e.target.checked)} />
                    {m.requiresActivity}
                  </label>
                  <label className="flex items-center gap-2 text-sm">
                    <Checkbox checked={requiresExpense} onChange={(e) => setRequiresExpense(e.target.checked)} />
                    {m.requiresExpense}
                  </label>
                </fieldset>
                <p className="text-xs text-muted-foreground sm:col-span-2">{m.incrementAdvice}</p>
              </>
            )}
          </fieldset>
          <div className="flex flex-wrap items-center gap-3">
            <Button type="submit" disabled={busy}>
              <Icon name="save" /> {m.save}
            </Button>
            <Button type="button" variant="ghost" onClick={() => setEditing(false)}>
              {m.cancel}
            </Button>
            {canEdit && (
              <Link to="/ebilling/code-sets" className="text-sm hover:underline">
                {m.manageSets}
              </Link>
            )}
          </div>
        </form>
      )}
    </section>
  );
}
