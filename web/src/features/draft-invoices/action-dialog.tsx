import { useState } from "react";

import { useApiClient, type ApiResult } from "@/api/http";
import { Button } from "@/components/ui/button";
import { DateInput } from "@/components/ui/date-input";
import { Dialog } from "@/components/ui/dialog";
import { Field, Input, Textarea } from "@/components/ui/form";

export type ActionField = {
  key: string;
  label: string;
  help?: string;
  required?: boolean;
  max: number;
  /** One line (a name) instead of a text box. */
  line?: boolean;
  /** A date (ISO yyyy-MM-dd) in the User's language; `max` is ignored. */
  date?: boolean;
};

/**
 * A DS dialog for a write that sends the record's version and a few texts (an instruction, a reason, who approved): never the
 * browser's prompt. A 422 stays in the dialog with the field's message; any other answer goes to `onDone` for the page's banner.
 */
export function ActionDialog({
  title,
  description,
  fields,
  confirmLabel,
  closeLabel,
  backLabel,
  destructive,
  path,
  version,
  tour,
  problemText,
  extra,
  blocked,
  onClose,
  onDone,
}: {
  title: string;
  description: string;
  fields: ActionField[];
  confirmLabel: string;
  closeLabel: string;
  backLabel: string;
  destructive?: boolean;
  path: string;
  version: number;
  tour?: string;
  /** Words a 422 problem that names no field (a refusal of the whole act, e.g. `payor-person-changed`); else its message shows. */
  problemText?: (code: string) => string;
  /** Sent with the typed fields (e.g. the ids of the records the dialog names). */
  extra?: Record<string, unknown>;
  /** Why the act can't be confirmed now (a refusal already known): the confirm button is disabled and the dialog says why. */
  blocked?: string | null;
  onClose: () => void;
  onDone: (result: ApiResult<unknown>) => void;
}) {
  const api = useApiClient();
  const [values, setValues] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [general, setGeneral] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const missing = fields.some((f) => f.required && !(values[f.key] ?? "").trim());

  async function submit() {
    setBusy(true);
    const body = Object.fromEntries(fields.map((f) => [f.key, (values[f.key] ?? "").trim() || null]));
    const r = await api.post(path, { version, ...extra, ...body }).finally(() => setBusy(false));
    if (!r.ok && r.status === 422) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, p.message])));
      const other = r.problems.find((p) => !fields.some((f) => f.key === p.path));
      setGeneral(other ? (problemText?.(other.code) ?? other.message) : null);
      return;
    }
    onDone(r);
  }

  return (
    <Dialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={title}
      description={description}
      closeLabel={closeLabel}
      tour={tour}
      footer={
        <>
          <Button type="button" variant="outline" onClick={onClose}>
            {backLabel}
          </Button>
          <Button
            type="submit"
            form="draft-action"
            variant={destructive ? "destructive" : "default"}
            disabled={busy || missing || !!blocked}
            title={blocked ?? undefined}
          >
            {confirmLabel}
          </Button>
        </>
      }
    >
      <form
        id="draft-action"
        className="flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          void submit();
        }}
      >
        {blocked && (
          <p role="alert" className="text-sm text-destructive" data-testid="action-blocked">
            {blocked}
          </p>
        )}
        {general && (
          <p role="alert" className="text-sm text-destructive">
            {general}
          </p>
        )}
        {fields.map((f, i) => (
          <Field
            key={f.key}
            id={`draft-action-${f.key}`}
            label={f.label}
            help={f.help}
            error={errors[f.key]}
            required={f.required}
          >
            {f.date ? (
              <DateInput
                value={values[f.key] ?? ""}
                onChange={(e) => setValues((v) => ({ ...v, [f.key]: e.target.value }))}
              />
            ) : f.line ? (
              <Input
                value={values[f.key] ?? ""}
                maxLength={f.max}
                autoFocus={i === 0}
                onChange={(e) => setValues((v) => ({ ...v, [f.key]: e.target.value }))}
              />
            ) : (
              <Textarea
                value={values[f.key] ?? ""}
                maxLength={f.max}
                autoFocus={i === 0}
                onChange={(e) => setValues((v) => ({ ...v, [f.key]: e.target.value }))}
              />
            )}
          </Field>
        ))}
      </form>
    </Dialog>
  );
}
