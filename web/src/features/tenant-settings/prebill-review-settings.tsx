import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import type { ProfessionalOption } from "@/features/time-entries/api";
import { ProfessionalPicker } from "@/features/time-entries/professional-picker";
import { useI18n } from "@/i18n/i18n";

import type { SettingsResponse } from "./cutoff-settings";
import { prebillReviewSettingsMessages } from "./prebill-review-messages";

const DEFAULT_REVIEWER = "billing.defaultPrebillReviewerId";

/**
 * Prebill review on Configurações (ADR-0060; docs/specs/prebill-review.md §3.2.1): the Default Pre-bill Reviewer, the last source a
 * section's reviewer comes from. Required before the first Pre-bill Batch, so the section says why while it is unset. The picker lists
 * only active Professionals whose User may review Pre-bills; the server checks it again (`reviewer-not-permitted`).
 */
export function PrebillReviewSettings({
  settings,
  onSaved,
}: {
  settings: SettingsResponse | null;
  onSaved: (settings: SettingsResponse) => Promise<void>;
}) {
  const api = useApiClient();
  const { m, date } = useI18n(prebillReviewSettingsMessages);
  const { m: pm } = useI18n(problemMessages);
  const savedId =
    typeof settings?.values[DEFAULT_REVIEWER] === "string" ? (settings.values[DEFAULT_REVIEWER] as string) : null;
  const [picked, setPicked] = useState<ProfessionalOption | null | undefined>(undefined);
  const [saved, setSaved] = useState<ProfessionalOption | null>(null);
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);

  useEffect(() => {
    if (!savedId) return;
    let live = true;
    void api
      .get<{ id: string; initials: string; displayName: string | null; person: { name: string } | null }>(
        `/api/professionals/${savedId}`,
      )
      .then((r) => {
        if (live && r.ok)
          setSaved({
            id: r.data.id,
            initials: r.data.initials,
            name: r.data.person?.name ?? "",
            displayName: r.data.displayName,
          });
      });
    return () => {
      live = false;
    };
  }, [api, savedId]);

  const shown = picked === undefined ? (savedId ? saved : null) : picked;

  async function save() {
    if (!settings) return;
    if (!shown) return setBanner({ kind: "error", text: m.required });
    const result = await api.put<SettingsResponse>("/api/configuration/settings", {
      basedOn: settings.version,
      values: { [DEFAULT_REVIEWER]: shown.id },
    });
    if (!result.ok)
      return setBanner({
        kind: "error",
        text: result.problems[0] ? problemText(result.problems[0], pm, date) : result.message,
      });
    setPicked(undefined);
    setSaved(shown);
    setBanner({ kind: "ok", text: m.saved });
    await onSaved(result.data);
  }

  return (
    <form
      noValidate
      aria-labelledby="settings-prebill-review-heading"
      data-tour="settings-prebill-review"
      className="flex flex-col gap-4 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void save();
      }}
    >
      <h2 id="settings-prebill-review-heading" className="text-base font-semibold">
        <Icon name="rate_review" className="mr-1 align-[-3px]" /> {m.title}
      </h2>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm text-success"}
        >
          {banner.text}
        </p>
      )}
      {settings && !savedId && (
        <p
          className="flex items-start gap-2 rounded-lg border border-warning bg-warning-surface p-3 text-sm"
          data-testid="default-reviewer-required"
        >
          <Icon name="warning" className="text-warning" /> {m.requiredWhy}
        </p>
      )}
      <Field
        id="settings-default-prebill-reviewer"
        label={m.defaultReviewer}
        help={m.defaultReviewerHelp}
        required
        className="max-w-md"
      >
        <ProfessionalPicker
          value={shown}
          onChange={setPicked}
          placeholder={m.search}
          searchPath="/api/professionals?status=Active&withLogin=true&reviewsPrebills=true&pageSize=8"
        />
      </Field>
      <div>
        <Button type="submit" disabled={!settings}>
          <Icon name="save" /> {m.save}
        </Button>
      </div>
    </form>
  );
}
