import { useCallback, useMemo, useState, type ReactNode } from "react";
import { Link, useLocation, useNavigate, useParams, useSearchParams } from "react-router";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useAccess } from "@/auth/access";
import { RecordHeader, RecordPage, RecordSection } from "@/components/record/record-page";
import { fieldChanges, setChanges, type RecordProblem } from "@/components/record/record-state";
import { useRecordPage } from "@/components/record/use-record-page";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { AREAS, type PermissionArea, type PermissionDefinition, type Profile } from "./api";
import { profileMessages } from "./messages";

type Draft = { name: string; description: string; isDefault: boolean; permissions: string[] };

/**
 * Creates or edits a Profile on a record page (docs/ux/reference-patterns.md, "Record pages"): name, description, default flag
 * and its Permissions grouped by area, the timesheet exemptions last (ADR-0036). `/profiles/new?from=<id>` starts from another
 * Profile's Permissions (Duplicar). The Administrator Profile is shown read-only. Saving stays on the record.
 */
export function ProfileEditor() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const from = params.get("from");
  const loadId = id ?? from;
  const profile = useApi<Profile>(loadId ? `/api/access/profiles/${loadId}` : null);
  const catalogue = useApi<PermissionDefinition[]>("/api/access/permissions");
  const { m } = useI18n(profileMessages);
  const savedAt = (useLocation().state as { savedAt?: string } | null)?.savedAt ?? null;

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
      savedAt={id ? savedAt : null}
    />
  );
}

const GENERAL = "general";
const FIELD_IDS: Record<string, string> = {
  name: "profile-name",
  description: "profile-description",
  isDefault: "profile-default",
};

const toDraft = (p: Profile | null, template: Profile | null): Draft => ({
  name: p?.name ?? "",
  description: p?.description ?? template?.description ?? "",
  isDefault: p?.isDefault ?? false,
  permissions: p?.permissions ?? (template?.allPermissions ? [] : (template?.permissions ?? [])),
});

function Editor({
  existing: loaded,
  template,
  catalogue,
  savedAt: savedOnArrival,
}: {
  existing: Profile | null;
  template: Profile | null;
  catalogue: PermissionDefinition[];
  savedAt: string | null;
}) {
  const api = useApiClient();
  const navigate = useNavigate();
  const { reload } = useAccess();
  const { m, format, dateTime } = useI18n(profileMessages);
  const { m: pm } = useI18n(problemMessages);
  const labels = m as unknown as Record<string, string>;
  const [existing, setExisting] = useState(loaded);
  const [saved, setSaved] = useState<Draft>(() => toDraft(loaded, template));
  const [draft, setDraft] = useState<Draft>(saved);
  const [refusals, setRefusals] = useState<RecordProblem[]>([]);
  const [banner, setBanner] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [savedAt, setSavedAt] = useState<string | null>(savedOnArrival);
  const locked = existing?.locked ?? false;
  const areaOf = useMemo(() => new Map(catalogue.map((p) => [p.key, p.area])), [catalogue]);

  const sections = useMemo(
    () => [
      { key: GENERAL, label: m.sectionGeneral },
      ...AREAS.map((area) => ({ key: area, label: labels[`area.${area}`] ?? area })),
    ],
    [m, labels],
  );
  const changes = useMemo(
    () => [
      ...fieldChanges(saved, draft, { name: GENERAL, description: GENERAL, isDefault: GENERAL }),
      ...setChanges(saved.permissions, draft.permissions, (k) => areaOf.get(k) ?? GENERAL),
    ],
    [saved, draft, areaOf],
  );
  const changed = new Set(changes.map((c) => c.key));
  const problems = useMemo<RecordProblem[]>(
    () => [
      ...(draft.name.trim() ? [] : [{ field: "profile-name", section: GENERAL, label: m.name, message: pm.required }]),
      ...refusals,
    ],
    [draft.name, refusals, m.name, pm.required],
  );

  const problemText = useCallback(
    (p: ApiProblem) =>
      p.code === "duplicate-name" ? m.duplicateName : p.code in pm ? pm[p.code as keyof typeof pm] : p.message,
    [m, pm],
  );
  const edit = (next: Partial<Draft>, field?: string) => {
    setDraft((d) => ({ ...d, ...next }));
    if (field) setRefusals((r) => r.filter((p) => p.field !== field));
  };
  const toggle = (key: string, on: boolean) => {
    setDraft((d) => ({ ...d, permissions: on ? [...d.permissions, key] : d.permissions.filter((p) => p !== key) }));
    setRefusals((r) => r.filter((p) => p.field !== "profile-permissions"));
  };

  async function save() {
    setBanner(null);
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
      setRefusals(
        result.problems
          .filter((p) => p.path in FIELD_IDS || p.path === "permissions")
          .map((p) => ({
            field: FIELD_IDS[p.path] ?? "profile-permissions",
            section: p.path === "permissions" ? "Administration" : GENERAL,
            label: p.path === "permissions" ? m.permissions : (labels[p.path] ?? p.path),
            message: problemText(p),
            server: true,
          })),
      );
      const text = failureText(result, problemText, pm, onFields("description", "name", "isDefault", "permissions"));
      setBanner(text === pm.attention ? null : text);
      return;
    }
    reload(); // the User's own Active Profile may have changed
    const now = new Date().toISOString();
    if (!existing) {
      page.allowLeave();
      navigate(`/profiles/${result.data.id}`, { replace: true, state: { savedAt: now } });
      return;
    }
    const next = toDraft(result.data, null);
    setExisting(result.data);
    setSaved(next);
    setDraft(next);
    setRefusals([]);
    setSavedAt(now);
  }

  const page = useRecordPage({
    sections,
    changes,
    problems,
    onSave: save,
    onDiscard: () => {
      setDraft(saved);
      setRefusals([]);
      setBanner(null);
    },
    busy,
    savedAt,
    readOnlyReason: locked ? m.lockedReason : null,
  });

  const headingId = "profile-heading";
  return (
    <RecordPage
      page={page}
      labelledBy={headingId}
      header={
        <RecordHeader
          back={{ to: "/profiles", label: m.back }}
          titleId={headingId}
          title={existing ? existing.name : m.newProfile}
          badges={
            <>
              {existing?.builtInKey && <Badge>{m.builtInBadge}</Badge>}
              {existing?.isDefault && <Badge>{m.defaultBadge}</Badge>}
            </>
          }
          actions={
            existing &&
            !locked && (
              <Button asChild variant="outline" size="sm" data-tour="profile-duplicate">
                <Link to={`/profiles/new?from=${existing.id}`}>
                  <Icon name="content_copy" size="sm" />
                  {m.duplicateProfile}
                </Link>
              </Button>
            )
          }
        >
          {locked && (
            <p className="rounded-sm border bg-muted px-3 py-2 text-sm" role="note">
              <Icon name="lock" size="sm" className="mr-1 align-[-3px]" />
              {m.lockedNotice}
            </p>
          )}
          {banner && <Banner error>{banner}</Banner>}
        </RecordHeader>
      }
      summary={
        <div className="flex flex-col gap-3" data-tour="profile-summary">
          {existing ? (
            <dl className="flex flex-col gap-2">
              <SummaryRow label={m.summaryUsers}>
                {existing.users}
                {existing.isDefault && existing.implicitUsers > 0 && (
                  <span className="block text-xs font-normal text-muted-foreground">
                    {format(m.implicitUsers, { count: existing.implicitUsers })}
                  </span>
                )}
              </SummaryRow>
              <SummaryRow label={m.summaryPermissions}>
                {existing.allPermissions ? m.allPermissions : draft.permissions.length}
              </SummaryRow>
              <SummaryRow label={m.summaryUpdated}>
                {format(m.summaryUpdatedBy, { name: existing.updatedBy, when: dateTime(existing.updatedAt) })}
              </SummaryRow>
            </dl>
          ) : (
            <p className="text-muted-foreground">{m.summaryNew}</p>
          )}
        </div>
      }
    >
      <RecordSection sectionKey={GENERAL} title={m.sectionGeneral} data-tour="profile-form">
        <Field
          id="profile-name"
          label={m.name}
          required
          error={page.error("profile-name")}
          changed={changed.has("name")}
        >
          <Input
            value={draft.name}
            maxLength={100}
            readOnly={locked}
            autoFocus={!locked && !existing}
            onChange={(e) => edit({ name: e.target.value }, "profile-name")}
          />
        </Field>
        <div className="flex flex-col gap-0.5 md:pt-4">
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              id="profile-default"
              checked={draft.isDefault}
              disabled={locked || !!saved.isDefault}
              aria-describedby="profile-default-help"
              onChange={(e) => edit({ isDefault: e.target.checked }, "profile-default")}
            />
            {m.isDefault}
            {changed.has("isDefault") && (
              <span aria-hidden="true" className="text-warning">
                ●
              </span>
            )}
          </label>
          <p id="profile-default-help" className="text-[11px] text-muted-foreground">
            {saved.isDefault ? `${m.isDefaultHelp} ${m.defaultLockedHelp}` : m.isDefaultHelp}
          </p>
          {page.error("profile-default") && (
            <p role="alert" className="text-[11px] font-semibold text-destructive">
              {page.error("profile-default")}
            </p>
          )}
        </div>
        <Field
          id="profile-description"
          label={m.description}
          error={page.error("profile-description")}
          changed={changed.has("description")}
          className="col-span-full"
        >
          <Textarea
            rows={2}
            maxLength={500}
            readOnly={locked}
            value={draft.description}
            onChange={(e) => edit({ description: e.target.value }, "profile-description")}
          />
        </Field>
      </RecordSection>

      {AREAS.map((area, index) => (
        <RecordSection
          key={area}
          sectionKey={area}
          title={labels[`area.${area}`] ?? area}
          help={areaHelp(area, m)}
          data-tour={index === 0 ? "profile-permissions" : undefined}
        >
          {index === 0 && page.error("profile-permissions") && (
            <p role="alert" className="col-span-full text-sm text-destructive">
              {page.error("profile-permissions")}
            </p>
          )}
          {catalogue
            .filter((p) => p.area === area)
            .map((p) => (
              <label key={p.key} className="flex items-start gap-2 text-sm">
                <Checkbox
                  name={p.key}
                  className="mt-0.5"
                  checked={locked || draft.permissions.includes(p.key)}
                  disabled={locked}
                  onChange={(e) => toggle(p.key, e.target.checked)}
                />
                <span>
                  {labels[`permission.${p.key}`] ?? p.key}
                  {changed.has(p.key) && (
                    <span aria-hidden="true" className="ml-1 text-warning">
                      ●
                    </span>
                  )}
                </span>
              </label>
            ))}
        </RecordSection>
      ))}
    </RecordPage>
  );
}

function areaHelp(
  area: PermissionArea,
  m: { areaRegistersHelp: string; areaTimeHelp: string; areaExemptionsHelp: string },
) {
  if (area === "Registers") return m.areaRegistersHelp;
  if (area === "Time") return m.areaTimeHelp;
  if (area === "TimeExemptions") return m.areaExemptionsHelp;
  return undefined;
}

function SummaryRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-[11px] font-semibold text-muted-foreground uppercase">{label}</dt>
      <dd className="font-semibold">{children}</dd>
    </div>
  );
}
