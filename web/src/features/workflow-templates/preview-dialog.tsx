import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Checkbox } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Notice } from "@/components/ui/notice";
import { useI18n } from "@/i18n/i18n";

import type { ApplyResult, InterviewAnswers, Preview, PreviewItem, TemplateSummary } from "./api";
import { useLabels } from "./labels";
import { workflowTemplateMessages } from "./messages";
import { initialSelection, selectedIds, toggle } from "./selection";

/**
 * The preview before applying a template (docs/specs/workflow-templates.md §3.5): one section per built-in Profile with what it gains
 * (+) and loses (−), then the Settings, each ticked unless it would undo a firm adjustment (ajuste do escritório). Items paired by
 * "view follows edit" are ticked and unticked together. Applying sends only the ticked ids and the versions the preview read; if
 * anything moved since, the server answers 409 `stale` and the dialog shows the fresh preview.
 */
export function PreviewDialog({
  template,
  onClose,
  onApplied,
  profileName,
  interview,
}: {
  /** The interview's answers, when the template came from it: the server adjusts the preview and the apply from them (§3.10). */
  interview?: InterviewAnswers;
  template: TemplateSummary;
  onClose: () => void;
  onApplied: (result: ApplyResult) => void;
  profileName: (key: string) => string;
}) {
  const api = useApiClient();
  const { m, format, text, dateTime } = useI18n(workflowTemplateMessages);
  const { permissionLabel, settingLabel, settingValue } = useLabels();
  const [reload, setReload] = useState(0);
  const [preview, setPreview] = useState<Preview | null>(null);
  const [failed, setFailed] = useState(false);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [message, setMessage] = useState<{ error: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  // One key per preview shown: a retried click gets the first answer, a new preview is a new apply.
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());

  useEffect(() => {
    const controller = new AbortController();
    const request = interview
      ? api.post<Preview>(`/api/workflow-templates/${template.key}/preview`, interview, undefined, controller.signal)
      : api.get<Preview>(`/api/workflow-templates/${template.key}/preview`, controller.signal);
    void request.then((result) => {
      if (controller.signal.aborted) return;
      if (!result.ok) return setFailed(true);
      setFailed(false);
      setPreview(result.data);
      setSelected(initialSelection(result.data.items));
      setIdempotencyKey(crypto.randomUUID());
    });
    return () => controller.abort();
  }, [api, template.key, reload, interview]);

  const items = preview?.items ?? [];
  const byId = new Map(items.map((i) => [i.id, i]));
  const groups = new Map<string, PreviewItem[]>();
  for (const item of items.filter((i) => i.profile)) {
    const key = item.profile!.id;
    groups.set(key, [...(groups.get(key) ?? []), item]);
  }
  const settings = items.filter((i) => i.kind === "Setting");
  const hasCustom = items.some((i) => i.custom);

  const label = (item: PreviewItem) =>
    item.kind === "Setting"
      ? `${settingLabel(item.setting!)}: ${settingValue(item.current)} → ${settingValue(item.target)}`
      : `${item.kind === "Grant" ? "+" : "−"} ${permissionLabel(item.permission!)}`;

  const customText = (item: PreviewItem) => {
    const custom = item.custom!;
    if (custom.reason === "Preload") return m.customPreload;
    if (custom.reason === "Interview") return m.customInterview;
    return custom.changedAt && custom.changedBy
      ? format(m.customChanged, { date: dateTime(custom.changedAt), by: custom.changedBy })
      : m.customChangedNoDate;
  };

  const apply = async () => {
    if (!preview) return;
    setBusy(true);
    setMessage(null);
    const result = await api.post<ApplyResult>(
      `/api/workflow-templates/${template.key}/apply`,
      {
        version: preview.templateVersion,
        selectedItemIds: selectedIds(items, selected),
        accessGeneration: preview.versions.accessGeneration,
        profileVersions: preview.versions.profileVersions,
        configurationVersion: preview.versions.configurationVersion,
        ...(interview ? { interviewVersion: interview.version, answers: interview.answers } : {}),
      },
      { "Idempotency-Key": idempotencyKey },
    );
    setBusy(false);
    if (result.ok) return onApplied(result.data);
    if (result.status === 409 && result.code === "stale") {
      setMessage({ error: true, text: m.stale });
      setReload((r) => r + 1);
      return;
    }
    if (result.code === "administrator-only") return setMessage({ error: true, text: m.administratorOnly });
    setMessage({
      error: true,
      text: format(m.applyFailed, { message: result.problems[0]?.message ?? result.message }),
    });
  };

  const firstCustom = items.find((i) => i.custom)?.id;
  const row = (item: PreviewItem) => {
    const tour = item.id === firstCustom ? "workflow-template-custom" : undefined;
    const requires = item.requires.map((id) => byId.get(id)).filter((r): r is PreviewItem => !!r);
    return (
      <li key={item.id} className="flex flex-col gap-0.5 py-1" data-testid="preview-item" data-item={item.id}>
        <label className="flex items-start gap-2 text-sm">
          <Checkbox
            checked={selected.has(item.id)}
            disabled={!!item.disabled || busy}
            aria-describedby={item.disabled ? `${item.id}-why` : undefined}
            onChange={(e) => setSelected((s) => toggle(items, s, item.id, e.target.checked))}
          />
          <span>{label(item)}</span>
        </label>
        {item.custom && (
          <span className="ml-6 flex items-center gap-1 text-xs text-muted-foreground" data-tour={tour}>
            <Icon name="edit_note" size="sm" /> {customText(item)}
          </span>
        )}
        {item.disabled && (
          <span id={`${item.id}-why`} className="ml-6 flex items-center gap-1 text-xs text-muted-foreground">
            <Icon name="lock" size="sm" /> {m.privileged}
          </span>
        )}
        {requires.length > 0 && (
          <span className="ml-6 text-xs text-muted-foreground">
            {format(m.requiresHint, { items: requires.map(label).join(", ") })}
          </span>
        )}
      </li>
    );
  };

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && !busy && onClose()}
      title={format(m.previewTitle, { name: text(template.name) })}
      description={m.previewIntro}
      closeLabel={m.close}
      className="max-w-3xl"
      tour="workflow-template-preview"
      footer={
        <>
          {preview && items.length > 0 && (
            <span className="mr-auto self-center text-sm" data-testid="preview-counter" aria-live="polite">
              {format(m.counter, { n: String(selected.size), m: String(items.length) })}
            </span>
          )}
          <Button variant="outline" onClick={onClose} disabled={busy}>
            {items.length > 0 ? m.cancel : m.close}
          </Button>
          {items.length > 0 && (
            <DisabledReason reason={selected.size === 0 ? m.applyNothingTicked : undefined}>
              <Button onClick={() => void apply()} disabled={busy || !preview}>
                {busy ? m.applying : m.apply}
              </Button>
            </DisabledReason>
          )}
        </>
      }
    >
      {message && <Banner error={message.error}>{message.text}</Banner>}
      {failed && <Banner error>{m.previewError}</Banner>}
      {!preview && !failed && (
        <p role="status" className="text-sm text-muted-foreground">
          {m.previewLoading}
        </p>
      )}
      {preview?.notices.map((notice, i) => (
        <Notice key={i} icon="warning" data-testid="preview-notice">
          {notice.code === "built-in-deleted"
            ? format(m.noticeDeleted, { name: profileName(notice.builtInKey ?? "") })
            : format(m.noticeNobody, { step: m[`step.${notice.step}` as keyof typeof m] ?? notice.step ?? "" })}
        </Notice>
      ))}
      {preview && items.length === 0 && (
        <p className="text-sm" data-testid="preview-empty">
          {m.nothingToChange}
        </p>
      )}
      {hasCustom && <p className="text-xs text-muted-foreground">{m.customHelp}</p>}
      {[...groups.values()].map((group) => {
        const profile = group[0]!.profile!;
        return (
          <section
            key={profile.id}
            aria-labelledby={`preview-${profile.id}`}
            data-testid={`preview-profile-${profile.builtInKey}`}
          >
            <h3 id={`preview-${profile.id}`} className="flex items-center gap-2 text-sm font-semibold">
              {profile.name}
              <span className="rounded-xs border px-1 text-xs font-normal text-muted-foreground">{m.builtInTag}</span>
            </h3>
            <ul className="flex flex-col">{group.map(row)}</ul>
          </section>
        );
      })}
      {settings.length > 0 && (
        <section aria-labelledby="preview-settings" data-testid="preview-settings">
          <h3 id="preview-settings" className="text-sm font-semibold">
            {m.settingsSection}
          </h3>
          <ul className="flex flex-col">{settings.map(row)}</ul>
        </section>
      )}
    </Dialog>
  );
}
