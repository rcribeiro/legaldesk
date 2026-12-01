import { useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { PayorCandidate } from "./api";
import { billingMessages } from "./messages";

type CreatedPerson = {
  id: string;
  kind: string;
  name: string;
  taxId: string | null;
  emails: { id: string; address: string; label: string | null; main: boolean }[];
  created: boolean;
  warnings: { code: string }[];
};

/**
 * Creates an Invoice Contact on the spot with a name and an e-mail, no CPF needed (ADR-0035 §7). The same name and e-mail
 * again finds the Person already created.
 */
export function NewContactForm({ index, onCreated }: { index: number; onCreated: (person: PayorCandidate) => void }) {
  const api = useApiClient();
  const { m } = useI18n(billingMessages);
  const [open, setOpen] = useState(false);
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [failure, setFailure] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (!open)
    return (
      <>
        <Button type="button" variant="ghost" size="sm" className="self-start" onClick={() => setOpen(true)}>
          <Icon name="person_add" size="sm" /> {m.newContact}
        </Button>
        {notice && (
          <p role="status" className="text-xs text-muted-foreground">
            {notice}
          </p>
        )}
      </>
    );

  async function create() {
    setBusy(true);
    const result = await api
      .post<CreatedPerson>("/api/persons/invoice-contacts", { name: name.trim(), email: email.trim() || null })
      .finally(() => setBusy(false));
    if (!result.ok) return setFailure(result.problems[0]?.message ?? result.message);
    const p = result.data;
    onCreated({
      id: p.id,
      name: p.name,
      kind: p.kind,
      taxId: p.taxId,
      addresses: [],
      emails: p.emails.map((e) => ({
        id: e.id,
        label: e.label ? `${e.address} (${e.label})` : e.address,
        main: e.main,
        archived: false,
      })),
      phones: [],
    });
    setOpen(false);
    setName("");
    setEmail("");
    setFailure(null);
    setNotice(p.warnings.some((w) => w.code === "same-name-exists") ? m.sameNameExists : null);
  }

  return (
    <div
      className="flex flex-wrap items-end gap-2 rounded-sm border bg-card p-2"
      role="group"
      aria-label={m.newContact}
    >
      <label className="flex flex-col gap-1 text-xs">
        {m.newContactName}
        <Input
          id={`new-contact-name-${index}`}
          value={name}
          maxLength={255}
          onChange={(e) => setName(e.target.value)}
        />
      </label>
      <label className="flex flex-col gap-1 text-xs">
        {m.contactEmail}
        <Input type="email" value={email} maxLength={254} onChange={(e) => setEmail(e.target.value)} />
      </label>
      <Button
        type="button"
        size="sm"
        disabled={!name.trim() || busy}
        aria-busy={busy}
        title={name.trim() ? undefined : m.newContactNameNeeded}
        onClick={() => void create()}
      >
        {m.createContact}
      </Button>
      <Button type="button" variant="ghost" size="sm" onClick={() => setOpen(false)}>
        {m.cancel}
      </Button>
      <p className="w-full text-xs text-muted-foreground">{m.newContactHelp}</p>
      {failure && (
        <p role="alert" className="w-full text-xs text-destructive">
          {failure}
        </p>
      )}
    </div>
  );
}
