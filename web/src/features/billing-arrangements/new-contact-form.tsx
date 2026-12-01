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
  emails: { id: string; address: string; label: string | null; main: boolean; archived: boolean }[];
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

  if (!open)
    return (
      <Button type="button" variant="ghost" size="sm" className="self-start" onClick={() => setOpen(true)}>
        <Icon name="person_add" size="sm" /> {m.newContact}
      </Button>
    );

  async function create() {
    const result = await api.post<CreatedPerson>("/api/persons/invoice-contacts", {
      name: name.trim(),
      email: email.trim() || null,
    });
    if (!result.ok) return setFailure(result.problems[0]?.message ?? result.message);
    const p = result.data;
    onCreated({
      id: p.id,
      name: p.name,
      kind: p.kind,
      taxId: p.taxId,
      addresses: [],
      emails: p.emails
        .filter((e) => !e.archived)
        .map((e) => ({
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
        disabled={!name.trim()}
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
