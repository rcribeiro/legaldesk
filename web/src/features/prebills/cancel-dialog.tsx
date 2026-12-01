import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Field, Textarea } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";

import type { PrebillRow } from "./api";
import { prebillMessages } from "./messages";

/** The longest reason the API takes (Prebill.ReasonMaxLength, LegalDesk 12's CancelamentoPrefatura). */
export const REASON_MAX = 2000;

/**
 * Cancel a Pre-bill *Em revisão* with a reason (docs/specs/prebill-emission.md §3.2): a DS dialog, never the browser's prompt.
 * `onDone` gets "ok", "changed" (409: stale version or no longer in review) or "error"; a 422 stays in the dialog.
 */
export function CancelPrebillDialog({
  prebill,
  onClose,
  onDone,
  title,
  description,
  confirmLabel,
  initialReason = "",
}: {
  prebill: Pick<PrebillRow, "id" | "number" | "version">;
  onClose: () => void;
  onDone: (outcome: "ok" | "changed" | "error") => void;
  title?: string;
  description?: string;
  confirmLabel?: string;
  initialReason?: string;
}) {
  const api = useApiClient();
  const { m, format } = useI18n(prebillMessages);
  const [reason, setReason] = useState(initialReason);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    const r = await api
      .post(`/api/prebills/${prebill.id}/cancel`, { version: prebill.version, reason: reason.trim() })
      .finally(() => setBusy(false));
    if (r.ok) return onDone("ok");
    if (r.status === 409) return onDone("changed");
    if (r.status === 422) return setError(r.problems[0]?.message ?? m.actionError);
    onDone("error");
  }

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={title ?? format(m.cancelTitle, { number: String(prebill.number) })}
      description={description ?? m.cancelBody}
      closeLabel={m.close}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {m.back}
          </Button>
          <Button type="submit" form="prebill-cancel" variant="destructive" disabled={busy || reason.trim() === ""}>
            {confirmLabel ?? m.confirmCancel}
          </Button>
        </>
      }
    >
      <form
        id="prebill-cancel"
        onSubmit={(e) => {
          e.preventDefault();
          void submit();
        }}
      >
        <Field id="prebill-cancel-reason" label={m.reason} help={m.reasonHelp} error={error ?? undefined} required>
          <Textarea value={reason} maxLength={REASON_MAX} onChange={(e) => setReason(e.target.value)} autoFocus />
        </Field>
      </form>
    </Dialog>
  );
}
