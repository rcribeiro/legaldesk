import { useState } from "react";

import { useApiClient, type ApiResult } from "@/api/http";
import { Button } from "@/components/ui/button";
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
  onClose: () => void;
  onDone: (result: ApiResult<unknown>) => void;
}) {
  const api = useApiClient();
  const [values, setValues] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const missing = fields.some((f) => f.required && !(values[f.key] ?? "").trim());

  async function submit() {
    setBusy(true);
    const body = Object.fromEntries(fields.map((f) => [f.key, (values[f.key] ?? "").trim() || null]));
    const r = await api.post(path, { version, ...body }).finally(() => setBusy(false));
    if (!r.ok && r.status === 422) {
      setErrors(Object.fromEntries(r.problems.map((p) => [p.path, p.message])));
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
            disabled={busy || missing}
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
        {fields.map((f, i) => (
          <Field
            key={f.key}
            id={`draft-action-${f.key}`}
            label={f.label}
            help={f.help}
            error={errors[f.key]}
            required={f.required}
          >
            {f.line ? (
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
