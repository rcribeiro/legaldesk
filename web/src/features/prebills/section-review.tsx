import { useState } from "react";

import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Field, Input, Textarea } from "@/components/ui/form";
import type { ProfessionalOption } from "@/features/time-entries/api";
import { ProfessionalPicker } from "@/features/time-entries/professional-picker";
import { useI18n } from "@/i18n/i18n";

import type { SectionState } from "./api";
import { reviewMessages, type ReviewMessages } from "./review-messages";

/** The longest restriction or instruction the API takes (PrebillMatter.TextMaxLength). */
export const TEXT_MAX = 2000;

/** The badge of a section's review state. */
export function SectionStateBadge({ state }: { state: SectionState }) {
  const { m } = useI18n(reviewMessages);
  const tone =
    state === "Concluded"
      ? "success"
      : state === "ConcludedWithRestrictions" || state === "Returned"
        ? "warning"
        : "neutral";
  return (
    <Badge tone={tone} data-testid="section-state">
      {m[`sectionState.${state}`]}
    </Badge>
  );
}

/** A dialog that collects one text (required when it has a label) and submits it; stays open on a 422. */
export function TextDialog({
  title,
  description,
  label,
  help,
  confirmLabel,
  onClose,
  onSubmit,
  m,
}: {
  title: string;
  description?: string;
  label: string | null;
  help: string;
  confirmLabel: string;
  onClose: () => void;
  onSubmit: (text: string) => Promise<boolean>;
  m: ReviewMessages;
}) {
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const required = label !== null;
  return (
    <Dialog
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      description={description}
      closeLabel={m.close}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button
            type="submit"
            form="section-text-dialog"
            disabled={busy || (required && text.trim() === "")}
            data-testid="section-dialog-confirm"
          >
            {confirmLabel}
          </Button>
        </>
      }
    >
      <form
        id="section-text-dialog"
        onSubmit={(e) => {
          e.preventDefault();
          setBusy(true);
          void onSubmit(text.trim()).then((close) => {
            setBusy(false);
            if (close) onClose();
          });
        }}
      >
        {required && (
          <Field id="section-text" label={label} help={help} required>
            <Textarea value={text} maxLength={TEXT_MAX} onChange={(e) => setText(e.target.value)} autoFocus />
          </Field>
        )}
      </form>
    </Dialog>
  );
}

/**
 * Pick an active Professional who may review Pre-bills (and an optional reason) to hand one or many sections to; the picker lists only
 * those whose Profiles grant "Revisar pré-faturas dos meus casos" or "Revisar qualquer pré-fatura" (owner decision 2026-12-04). Also
 * the second review's dialog, with its own title, text and button.
 */
export function DelegateDialog({
  title,
  description,
  confirmLabel,
  toLabel,
  toHelp,
  onClose,
  onSubmit,
}: {
  title: string;
  description?: string;
  confirmLabel?: string;
  toLabel?: string;
  toHelp?: string;
  onClose: () => void;
  onSubmit: (professionalId: string, reason: string) => Promise<boolean>;
}) {
  const { m } = useI18n(reviewMessages);
  const [who, setWho] = useState<ProfessionalOption | null>(null);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  return (
    <Dialog
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      description={description}
      closeLabel={m.close}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.cancel}
          </Button>
          <Button
            type="submit"
            form="section-delegate-dialog"
            disabled={busy || who === null}
            data-testid="section-dialog-confirm"
          >
            {confirmLabel ?? m.delegate}
          </Button>
        </>
      }
    >
      <form
        id="section-delegate-dialog"
        className="flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!who) return;
          setBusy(true);
          void onSubmit(who.id, reason.trim()).then((close) => {
            setBusy(false);
            if (close) onClose();
          });
        }}
      >
        <Field id="section-delegate-to" label={toLabel ?? m.delegateTo} help={toHelp ?? m.delegateToHelp} required>
          <ProfessionalPicker
            value={who}
            onChange={setWho}
            placeholder={m.searchProfessional}
            searchPath="/api/professionals?status=Active&withLogin=true&reviewsPrebills=true&pageSize=8"
          />
        </Field>
        <Field id="section-delegate-reason" label={m.delegateReason} help={m.delegateReasonHelp}>
          <Input value={reason} maxLength={500} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  );
}
