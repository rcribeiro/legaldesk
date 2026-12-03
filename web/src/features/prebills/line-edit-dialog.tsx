import { useState } from "react";

import { Button } from "@/components/ui/button";
import { DateInput } from "@/components/ui/date-input";
import { Dialog } from "@/components/ui/dialog";
import { Field, Input, Select, Textarea } from "@/components/ui/form";
import type { ActivityType, ProfessionalOption } from "@/features/time-entries/api";
import { formatDuration } from "@/features/time-entries/duration";
import { ProfessionalPicker } from "@/features/time-entries/professional-picker";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { PrebillLine } from "./api";
import { editMessages } from "./edit-messages";
import { parseMinutes, type EditValue, type LineEditAction } from "./line-edits";

/** The actions that need a value typed or picked in this dialog. */
export type DialogAction = Extract<
  LineEditAction,
  "set-billable-time" | "set-productive-time" | "edit-narrative" | "set-billed-as" | "set-day" | "set-activity-type"
>;

const NARRATIVE_MAX = 4000;
const TEXT_MAX = 2000;

/**
 * Collects the value of one review edit for one or many lines (docs/specs/prebill-review.md §3.4): Billable Time with the cut's
 * justification, Productive Time, Narrative, day, Activity Type or billed-as. Pre-filled from the first line; every field has its
 * help; the dialog stays open while the save is refused for the whole act (422, 409).
 */
export function LineEditDialog({
  action,
  lines,
  onClose,
  onSubmit,
}: {
  action: DialogAction;
  lines: readonly PrebillLine[];
  onClose: () => void;
  onSubmit: (value: EditValue) => Promise<boolean>;
}) {
  const { m, format } = useI18n(editMessages);
  const first = lines[0];
  const [text, setText] = useState(() => initialText(action, first));
  const [justification, setJustification] = useState("");
  const [professional, setProfessional] = useState<ProfessionalOption | null>(null);
  const [busy, setBusy] = useState(false);
  const types = useApi<ActivityType[]>(action === "set-activity-type" ? "/api/activity-types?active=true" : null);

  const minutes = action === "set-billable-time" || action === "set-productive-time" ? parseMinutes(text) : null;
  const invalidTime =
    (action === "set-billable-time" && minutes === null) ||
    (action === "set-productive-time" && text.trim() !== "" && minutes === null);
  const value = (): EditValue | null => {
    switch (action) {
      case "set-billable-time":
        return minutes === null ? null : { minutes, justification: justification.trim() || null };
      case "set-productive-time":
        return text.trim() === "" ? { minutes: null } : minutes === null ? null : { minutes };
      case "edit-narrative":
        return text.trim() === "" ? null : { narrative: text.trim() };
      case "set-day":
        return text ? { day: text } : null;
      case "set-activity-type":
        return text ? { activityTypeId: text } : null;
      case "set-billed-as":
        return professional ? { professionalId: professional.id } : null;
    }
  };
  const ready = value() !== null;

  return (
    <Dialog
      open
      onOpenChange={(o) => !o && onClose()}
      title={format(m.editTitle, { action: m[`action.${action}`], n: String(lines.length) })}
      description={m.editBody}
      closeLabel={m.close}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button type="submit" form="line-edit-dialog" disabled={busy || !ready} data-testid="line-edit-save">
            {m.save}
          </Button>
        </>
      }
    >
      <form
        id="line-edit-dialog"
        className="flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const v = value();
          if (!v) return;
          setBusy(true);
          void onSubmit(v).then((close) => {
            setBusy(false);
            if (close) onClose();
          });
        }}
      >
        {action === "set-billable-time" && (
          <>
            <Field
              id="line-edit-minutes"
              label={m.minutes}
              help={m.minutesHelp}
              required
              error={invalidTime && text.trim() !== "" ? m["refusal.out-of-range"] : undefined}
            >
              <Input value={text} onChange={(e) => setText(e.target.value)} autoFocus inputMode="decimal" />
            </Field>
            <Field id="line-edit-justification" label={m.justification} help={m.justificationHelp}>
              <Textarea value={justification} maxLength={TEXT_MAX} onChange={(e) => setJustification(e.target.value)} />
            </Field>
          </>
        )}
        {action === "set-productive-time" && (
          <Field
            id="line-edit-productive"
            label={m.productive}
            help={m.productiveHelp}
            error={invalidTime ? m["refusal.out-of-range"] : undefined}
          >
            <Input value={text} onChange={(e) => setText(e.target.value)} autoFocus inputMode="decimal" />
          </Field>
        )}
        {action === "edit-narrative" && (
          <Field id="line-edit-narrative" label={m.narrative} help={m.narrativeHelp} required>
            <Textarea
              value={text}
              maxLength={NARRATIVE_MAX}
              rows={5}
              onChange={(e) => setText(e.target.value)}
              autoFocus
            />
          </Field>
        )}
        {action === "set-day" && (
          <Field id="line-edit-day" label={m.day} help={m.dayHelp} required>
            <DateInput value={text} onChange={(e) => setText(e.target.value)} autoFocus />
          </Field>
        )}
        {action === "set-activity-type" && (
          <Field id="line-edit-activity" label={m.activityType} help={m.activityTypeHelp} required>
            <Select value={text} onChange={(e) => setText(e.target.value)} autoFocus>
              <option value="">{m.choose}</option>
              {types.status === "ok" &&
                types.data.map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name}
                  </option>
                ))}
            </Select>
          </Field>
        )}
        {action === "set-billed-as" && (
          <Field id="line-edit-billed-as" label={m.billedAs} help={m.billedAsHelp} required>
            <ProfessionalPicker value={professional} onChange={setProfessional} />
          </Field>
        )}
      </form>
    </Dialog>
  );
}

function initialText(action: DialogAction, line: PrebillLine | undefined): string {
  if (!line) return "";
  switch (action) {
    case "set-billable-time":
      return line.minutes === null ? "" : formatDuration(line.minutes);
    case "set-productive-time":
      return line.productiveMinutes === null ? "" : formatDuration(line.productiveMinutes);
    case "edit-narrative":
      return line.narrative ?? "";
    case "set-day":
      return line.day;
    case "set-activity-type":
      return line.activityTypeId ?? "";
    case "set-billed-as":
      return "";
  }
}
