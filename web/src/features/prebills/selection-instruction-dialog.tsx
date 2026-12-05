import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Dialog } from "@/components/ui/dialog";
import { Textarea } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";

import type { PrebillInstruction } from "./instructions";
import { selectionMessages } from "./selection-messages";

/**
 * *Instrução…* on the selection bar (docs/specs/prebill-review-ux-v2.md §2.3): one line instruction for every checked line, sent in one
 * request (the server makes one per line, at most 500, and checks the User may edit each section). Says on the bar how it went.
 */
export function SelectionInstructionDialog({
  prebillId,
  lineIds,
  onClose,
  onDone,
}: {
  prebillId: string;
  lineIds: readonly string[];
  onClose: () => void;
  onDone: (text: string, error: boolean) => void;
}) {
  const api = useApiClient();
  const { m: s, format, count } = useI18n(selectionMessages);
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const one = lineIds.length === 1;
  const n = count(lineIds.length);

  async function add() {
    if (!text.trim()) {
      setError(s.instructionEmpty);
      return;
    }
    setBusy(true);
    const r = await api.post<PrebillInstruction[]>(
      `/api/prebills/${prebillId}/instructions`,
      { level: "Line", kind: "Instruction", lineIds, text: text.trim() },
      { "Idempotency-Key": crypto.randomUUID() },
    );
    setBusy(false);
    if (!r.ok) {
      setError(s.instructionFailed);
      return;
    }
    onDone(one ? s.instructionSavedOne : format(s.instructionSaved, { n }), false);
  }

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={one ? s.instructionTitleOne : format(s.instructionTitle, { n })}
      description={s.instructionHelp}
      closeLabel={s.instructionCancel}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {s.instructionCancel}
          </Button>
          <Button disabled={busy} onClick={() => void add()} data-testid="selection-instruction-add">
            {/* The count on the button is the confirmation for many lines (prebill-review-ux-v2 §11). */}
            {one ? s.instructionAddOne : format(s.instructionAdd, { n })}
          </Button>
        </>
      }
    >
      <label htmlFor="selection-instruction-text" className="text-sm font-medium">
        {s.instructionText}
      </label>
      <Textarea
        id="selection-instruction-text"
        rows={4}
        maxLength={4000}
        value={text}
        aria-invalid={error === s.instructionEmpty || undefined}
        aria-describedby={error ? "selection-instruction-error" : undefined}
        onChange={(ev) => {
          setText(ev.target.value);
          setError(null);
        }}
        onKeyDown={(ev) => {
          if (ev.key === "Enter" && (ev.ctrlKey || ev.metaKey)) {
            ev.preventDefault();
            void add();
          }
        }}
        data-testid="selection-instruction-text"
      />
      {error && (
        <p id="selection-instruction-error" role="alert" className="text-xs text-destructive">
          {error}
        </p>
      )}
    </Dialog>
  );
}
