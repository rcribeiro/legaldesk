import { useState, type ReactNode } from "react";

import { Button } from "@/components/ui/button";
import { Checkbox, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { contactPointMessages } from "./messages";
import type { Common, EmailPoint, PhoneKind, PhonePoint, SocialNetwork, SocialPoint } from "./types";

/**
 * One kind of Contact Point as an editable list: add, edit, label, choose the main one, archive (a saved one) or remove (a new
 * one), and show and restore archived ones. Errors use the API's paths for this list (`emails[1].address`, `emails`); the
 * index is the row's position in `items`, archived rows included, as the list is sent.
 */
function ContactPointList<T extends Common>({
  idPrefix,
  kind,
  items,
  onChange,
  errors,
  readOnly,
  addLabel,
  newItem,
  renderFields,
  id,
  label,
  tour,
}: {
  idPrefix: string;
  kind: "emails" | "phones" | "socialProfiles";
  items: T[];
  onChange: (items: T[]) => void;
  errors: Record<string, string>;
  readOnly: boolean;
  addLabel: string;
  newItem: () => T;
  renderFields: (item: T, index: number, set: (change: Partial<T>) => void) => ReactNode;
  id?: string;
  /** The group's accessible name (the field's label). */
  label?: string;
  tour?: string;
}) {
  const { m, format, dateTime } = useI18n(contactPointMessages);
  const [showArchived, setShowArchived] = useState(false);
  const [notice, setNotice] = useState("");
  const archivedCount = items.filter((i) => i.archived).length;

  const update = (index: number, change: Partial<T>) =>
    onChange(items.map((item, i) => (i === index ? { ...item, ...change } : item)));

  const setMain = (index: number) => onChange(items.map((item, i) => ({ ...item, main: i === index })));

  /** Archive a saved entry, remove a new one; the main role passes to the first remaining active entry. */
  const takeOut = (index: number) => {
    const target = items[index];
    if (!target) return;
    const saved = !!target.id;
    let next = saved
      ? items.map((item, i) => (i === index ? { ...item, archived: true, main: false } : item))
      : items.filter((_, i) => i !== index);
    if (target.main) {
      const first = next.findIndex((i) => !i.archived);
      next = next.map((item, i) => ({ ...item, main: i === first }));
    }
    onChange(next);
    setNotice(saved ? m.archived : "");
  };

  const restore = (index: number) => {
    const hasMain = items.some((i) => i.main && !i.archived);
    onChange(items.map((item, i) => (i === index ? { ...item, archived: false, main: !hasMain } : item)));
    setNotice(m.restored);
  };

  const add = () => {
    const hasActive = items.some((i) => !i.archived);
    onChange([...items, { ...newItem(), main: !hasActive }]);
  };

  return (
    <div id={id} role="group" aria-label={label} className="flex flex-col gap-2" data-tour={tour}>
      {items.every((i) => i.archived) && <p className="text-xs text-muted-foreground">{m.none}</p>}
      <ul className="flex flex-col gap-2">
        {items.map((item, index) => {
          if (item.archived && !showArchived) return null;
          const n = index + 1;
          const rowError = Object.entries(errors)
            .filter(([path]) => path === `${kind}[${index}]` || path.startsWith(`${kind}[${index}].`))
            .map(([, text]) => text);
          return (
            <li
              key={item.id ?? `new-${index}`}
              className={`flex flex-col gap-2 rounded-sm border p-2 ${item.archived ? "bg-muted text-muted-foreground" : ""}`}
              data-testid={`${idPrefix}-${kind}-row`}
            >
              <div className="flex flex-wrap items-center gap-2">
                {renderFields(item, index, (change) => update(index, change))}
                <Input
                  aria-label={`${m.label} ${n}`}
                  placeholder={m.labelPlaceholder}
                  className="w-40"
                  maxLength={60}
                  value={item.label ?? ""}
                  readOnly={readOnly || item.archived}
                  onChange={(e) => update(index, { label: e.target.value } as Partial<T>)}
                />
                {item.archived ? (
                  <>
                    {item.archivedAt && (
                      <span className="text-xs">{format(m.archivedOn, { date: dateTime(item.archivedAt) })}</span>
                    )}
                    {!readOnly && (
                      <Button type="button" variant="outline" size="sm" onClick={() => restore(index)}>
                        <Icon name="unarchive" /> {m.restore}
                      </Button>
                    )}
                  </>
                ) : (
                  <>
                    <label className="flex items-center gap-1 text-xs">
                      <input
                        type="radio"
                        name={`${idPrefix}-${kind}-main`}
                        checked={item.main}
                        disabled={readOnly}
                        onChange={() => setMain(index)}
                        className="size-4 accent-[var(--primary)]"
                      />
                      {m.main}
                    </label>
                    {!readOnly && (
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        aria-label={`${item.id ? m.archive : m.remove} ${n}`}
                        onClick={() => takeOut(index)}
                      >
                        <Icon name={item.id ? "archive" : "delete"} /> {item.id ? m.archive : m.remove}
                      </Button>
                    )}
                  </>
                )}
              </div>
              {rowError.length > 0 && (
                <p role="alert" className="text-xs text-destructive">
                  {rowError.join(" ")}
                </p>
              )}
            </li>
          );
        })}
      </ul>
      {errors[kind] && (
        <p role="alert" className="text-xs text-destructive">
          {errors[kind]}
        </p>
      )}
      <div className="flex flex-wrap items-center gap-2">
        {!readOnly && (
          <Button type="button" variant="outline" size="sm" onClick={add}>
            <Icon name="add" /> {addLabel}
          </Button>
        )}
        {archivedCount > 0 && (
          <Button type="button" variant="ghost" size="sm" onClick={() => setShowArchived((s) => !s)}>
            {showArchived ? m.hideArchived : format(m.showArchived, { count: archivedCount })}
          </Button>
        )}
      </div>
      <p role="status" className="text-xs text-success">
        {notice}
      </p>
    </div>
  );
}

type ListProps<T> = {
  idPrefix: string;
  label?: string;
  items: T[];
  onChange: (items: T[]) => void;
  errors: Record<string, string>;
  readOnly?: boolean;
  id?: string;
};

export function EmailList(props: ListProps<EmailPoint>) {
  const { m, format } = useI18n(contactPointMessages);
  return (
    <ContactPointList
      {...props}
      readOnly={props.readOnly ?? false}
      kind="emails"
      tour="contact-emails"
      addLabel={m.addEmail}
      newItem={() => ({ address: "", main: false, archived: false })}
      renderFields={(item, index, set) => (
        <Input
          type="email"
          aria-label={format(m.email, { n: index + 1 })}
          aria-invalid={!!props.errors[`emails[${index}].address`]}
          className="min-w-56 flex-1"
          maxLength={200}
          value={item.address}
          readOnly={props.readOnly || item.archived}
          onChange={(e) => set({ address: e.target.value })}
        />
      )}
    />
  );
}

export function PhoneList(props: ListProps<PhonePoint>) {
  const { m, format } = useI18n(contactPointMessages);
  return (
    <ContactPointList
      {...props}
      readOnly={props.readOnly ?? false}
      kind="phones"
      tour="contact-phones"
      addLabel={m.addPhone}
      newItem={(): PhonePoint => ({ number: "", kind: "Mobile", whatsApp: false, main: false, archived: false })}
      renderFields={(item, index, set) => (
        <>
          <Input
            type="tel"
            aria-label={format(m.phone, { n: index + 1 })}
            aria-invalid={!!props.errors[`phones[${index}].number`]}
            className="w-44"
            maxLength={30}
            value={item.number}
            readOnly={props.readOnly || item.archived}
            onChange={(e) => set({ number: e.target.value })}
          />
          <Select
            aria-label={format(m.phoneKind, { n: index + 1 })}
            className="w-32"
            value={item.kind}
            disabled={props.readOnly || item.archived}
            onChange={(e) => set({ kind: e.target.value as PhoneKind })}
          >
            <option value="Mobile">{m.mobile}</option>
            <option value="Landline">{m.landline}</option>
            <option value="Fax">{m.fax}</option>
            <option value="Other">{m.other}</option>
          </Select>
          <label className="flex items-center gap-1 text-xs">
            <Checkbox
              checked={item.whatsApp}
              disabled={props.readOnly || item.archived}
              onChange={(e) => set({ whatsApp: e.target.checked })}
            />
            {m.whatsApp}
          </label>
        </>
      )}
    />
  );
}

const NETWORKS: SocialNetwork[] = ["LinkedIn", "Instagram", "Facebook", "X", "YouTube", "TikTok", "Website", "Other"];

export function SocialProfileList(props: ListProps<SocialPoint>) {
  const { m, format } = useI18n(contactPointMessages);
  return (
    <ContactPointList
      {...props}
      readOnly={props.readOnly ?? false}
      kind="socialProfiles"
      tour="contact-social-profiles"
      addLabel={m.addSocialProfile}
      newItem={(): SocialPoint => ({ handle: "", network: null, main: false, archived: false })}
      renderFields={(item, index, set) => (
        <>
          <Select
            aria-label={format(m.network, { n: index + 1 })}
            aria-invalid={!!props.errors[`socialProfiles[${index}].network`]}
            className="w-36"
            value={item.network ?? ""}
            disabled={props.readOnly || item.archived}
            onChange={(e) => set({ network: (e.target.value || null) as SocialNetwork | null })}
          >
            <option value="">—</option>
            {NETWORKS.map((n) => (
              <option key={n} value={n}>
                {n === "Website" ? m.website : n === "Other" ? m.other : n}
              </option>
            ))}
          </Select>
          <Input
            aria-label={format(m.socialProfile, { n: index + 1 })}
            aria-invalid={!!props.errors[`socialProfiles[${index}].handle`]}
            placeholder={m.handlePlaceholder}
            className="min-w-56 flex-1"
            maxLength={300}
            value={item.handle}
            readOnly={props.readOnly || item.archived}
            onChange={(e) => set({ handle: e.target.value })}
          />
        </>
      )}
    />
  );
}
