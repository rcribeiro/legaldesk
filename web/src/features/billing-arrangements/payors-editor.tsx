import { Fragment, useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { PayorCandidate, PersonAddress } from "./api";
import { billingMessages } from "./messages";
import { NewContactForm } from "./new-contact-form";
import { PayorDetails } from "./payor-details";
import { type ArrangementTerms, type ContactRow, contactFrom, hasOverrides, type OverrideRow } from "./payor-rows";

export type PayorRow = {
  personId: string;
  personName: string;
  addressId: string | null;
  addresses: PersonAddress[];
  share: number | null;
  poNumber: string;
  contacts: ContactRow[];
  overrides: OverrideRow;
};

/**
 * A Billing Arrangement's Payors (spec §1.2): each Person once, at a billing address of its own, with shares adding up to
 * exactly 100% (checked again by the server).
 */
export function PayorsEditor({
  rows,
  onChange,
  errors,
  disabled,
  terms,
}: {
  rows: PayorRow[];
  onChange: (rows: PayorRow[]) => void;
  errors: Record<string, string>;
  disabled?: boolean;
  terms: ArrangementTerms;
}) {
  const { m, number, format } = useI18n(billingMessages);
  const [open, setOpen] = useState<string | null>(null);
  const own = rows.filter((r) => hasOverrides(r.overrides)).length;
  const total = rows.reduce((sum, r) => sum + (r.share ?? 0), 0);
  const off = Math.abs(total - 100) >= 0.005;
  const set = (i: number, patch: Partial<PayorRow>) => onChange(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  return (
    <fieldset className="flex flex-col gap-3" data-tour="arrangement-payors" disabled={disabled}>
      <legend className="mb-1 text-sm font-semibold">{m.payors}</legend>
      <p className="text-xs text-muted-foreground">{m.payorsHelp}</p>
      {own > 0 && (
        <p className="text-xs font-medium" data-testid="payors-own-values">
          {format(m.payorsWithOwnValues, { count: String(own) })}
        </p>
      )}
      {rows.length > 0 && (
        <div className="overflow-x-auto rounded-lg border" role="table" aria-label={m.payors}>
          <div
            role="row"
            className="grid min-w-[44rem] grid-cols-[1fr_1.4fr_7rem_9rem_auto] gap-2 bg-muted px-3 py-2 text-xs font-semibold text-muted-foreground"
          >
            <span role="columnheader">{m.payor}</span>
            <span role="columnheader">{m.billingAddress}</span>
            <span role="columnheader">{m.share}</span>
            <span role="columnheader">{m.poNumber}</span>
            <span role="columnheader" className="sr-only">
              {m.remove}
            </span>
          </div>
          {rows.map((row, i) => (
            <Fragment key={row.personId}>
              <div
                role="row"
                className="grid min-w-[44rem] grid-cols-[1fr_1.4fr_7rem_9rem_auto] items-center gap-2 border-t px-3 py-2"
              >
                <span role="cell" className="text-sm">
                  {row.personName}
                </span>
                <span role="cell">
                  <Select
                    aria-label={`${m.billingAddress}: ${row.personName}`}
                    aria-invalid={!!errors[`payors[${i}].addressId`]}
                    value={row.addressId ?? ""}
                    onChange={(e) => set(i, { addressId: e.target.value || null })}
                  >
                    <option value="">{m.mainAddress}</option>
                    {row.addresses.map((a) => (
                      <option key={a.id} value={a.id}>
                        {a.label}
                      </option>
                    ))}
                  </Select>
                </span>
                <span role="cell">
                  <Input
                    type="number"
                    inputMode="decimal"
                    step="0.01"
                    min="0.01"
                    max="100"
                    aria-label={`${m.share}: ${row.personName}`}
                    aria-invalid={!!errors[`payors[${i}].share`]}
                    value={row.share ?? ""}
                    onChange={(e) => set(i, { share: e.target.value === "" ? null : Number(e.target.value) })}
                  />
                </span>
                <span role="cell">
                  <Input
                    aria-label={`${m.poNumber}: ${row.personName}`}
                    maxLength={50}
                    value={row.poNumber}
                    onChange={(e) => set(i, { poNumber: e.target.value })}
                  />
                </span>
                <span role="cell" className="flex">
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    aria-expanded={open === row.personId}
                    aria-label={`${m.payorDetails}: ${row.personName}`}
                    title={m.payorDetails}
                    data-tour={i === 0 ? "arrangement-payor-details-toggle" : undefined}
                    onClick={() => setOpen(open === row.personId ? null : row.personId)}
                  >
                    <Icon name={open === row.personId ? "expand_less" : "contact_mail"} size="sm" />
                  </Button>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    aria-label={`${m.remove}: ${row.personName}`}
                    onClick={() => onChange(rows.filter((_, j) => j !== i))}
                  >
                    <Icon name="delete" size="sm" />
                  </Button>
                </span>
                {(errors[`payors[${i}].share`] ||
                  errors[`payors[${i}].personId`] ||
                  errors[`payors[${i}].addressId`]) && (
                  <p role="alert" className="col-span-5 text-xs text-destructive">
                    {errors[`payors[${i}].share`] ??
                      errors[`payors[${i}].personId`] ??
                      errors[`payors[${i}].addressId`]}
                  </p>
                )}
                {open !== row.personId && (
                  <p className="col-span-5 text-xs text-muted-foreground">
                    {format(m.payorContactSummary, {
                      name: row.contacts.find((c) => c.primary)?.personName ?? "—",
                      count: String(row.contacts.length),
                    })}
                    {hasOverrides(row.overrides) && ` · ${m.hasOwnValues}`}
                    {Object.keys(errors).some(
                      (k) => k.startsWith(`payors[${i}].contacts`) || k.startsWith(`payors[${i}].overrides`),
                    ) && <span className="ml-1 text-destructive">· {m.payorDetailsErrors}</span>}
                  </p>
                )}
              </div>
              {open === row.personId && (
                <div role="row" className="min-w-[44rem] border-t px-3 py-2">
                  <div role="cell">
                    <PayorDetails
                      index={i}
                      payorName={row.personName}
                      contacts={row.contacts}
                      overrides={row.overrides}
                      terms={terms}
                      errors={errors}
                      onContacts={(contacts) => set(i, { contacts })}
                      onOverrides={(overrides) => set(i, { overrides })}
                      picker={
                        !disabled && (
                          <div className="flex flex-col gap-2">
                            <PersonPicker
                              id={`add-contact-${i}`}
                              placeholder={m.addContact}
                              onPick={(p) => {
                                if (row.contacts.some((c) => c.personId === p.id)) return;
                                set(i, { contacts: [...row.contacts, contactFrom(p, row.contacts.length === 0)] });
                              }}
                            />
                            <NewContactForm
                              index={i}
                              onCreated={(p) => {
                                if (row.contacts.some((c) => c.personId === p.id)) return;
                                set(i, { contacts: [...row.contacts, contactFrom(p, row.contacts.length === 0)] });
                              }}
                            />
                          </div>
                        )
                      }
                    />
                  </div>
                </div>
              )}
            </Fragment>
          ))}
        </div>
      )}
      {rows.length > 0 && (
        <p className={`text-sm ${off ? "text-destructive" : "text-muted-foreground"}`} data-testid="payors-total">
          {m.total}: {number(total)}%
          {off && (
            <span className="ml-2 font-semibold">
              (
              {total < 100
                ? format(m.remaining, { value: number(100 - total) })
                : format(m.over, { value: number(total - 100) })}
              )
            </span>
          )}
        </p>
      )}
      {errors.payors && (
        <p role="alert" className="text-xs text-destructive">
          {errors.payors}
        </p>
      )}
      <p className="text-xs text-muted-foreground">{m.billingAddressHelp}</p>
      {!disabled && (
        <PersonPicker
          id="arrangement-add-payor"
          placeholder={m.addPayor}
          onPick={(p) => {
            if (rows.some((r) => r.personId === p.id)) return;
            onChange([
              ...rows,
              {
                personId: p.id,
                personName: p.name,
                addressId: null,
                addresses: p.addresses,
                share: rows.length === 0 ? 100 : null,
                poNumber: "",
                // A new Payor is its own primary Invoice Contact, at its main e-mail (ADR-0035 §7).
                contacts: [contactFrom(p, true)],
                overrides: {
                  currency: "",
                  invoiceLanguage: "",
                  coverLetterLanguage: "",
                  discount: "",
                  paymentTerms: null,
                  billingOffice: null,
                },
              },
            ]);
          }}
        />
      )}
    </fieldset>
  );
}

/** Search any Person (not merged) by name or CNPJ/CPF. */
function PersonPicker({
  id,
  placeholder,
  onPick,
}: {
  id: string;
  placeholder: string;
  onPick: (person: PayorCandidate) => void;
}) {
  const api = useApiClient();
  const { m } = useI18n(billingMessages);
  const [search, setSearch] = useState("");
  const [results, setResults] = useState<PayorCandidate[] | null>(null);
  const searching = search.trim().length >= 2;

  useEffect(() => {
    if (!searching) return;
    const timer = setTimeout(() => {
      void api
        .get<PayorCandidate[]>(`/api/billing-arrangements/payor-candidates?search=${encodeURIComponent(search.trim())}`)
        .then((r) => r.ok && setResults(r.data));
    }, 250);
    return () => clearTimeout(timer);
  }, [api, search, searching]);

  return (
    <div className="flex max-w-md flex-col gap-1">
      <Input
        id={id}
        type="search"
        placeholder={placeholder}
        aria-label={placeholder}
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        autoComplete="off"
      />
      {searching && results && results.length === 0 && <p className="text-xs text-muted-foreground">{m.noResults}</p>}
      {searching && results && results.length > 0 && (
        <ul className="rounded-sm border bg-card text-sm" role="listbox" aria-label={placeholder}>
          {results.map((p) => (
            <li key={p.id}>
              <button
                type="button"
                role="option"
                aria-selected={false}
                className="w-full px-3 py-1.5 text-left hover:bg-accent focus-visible:bg-accent focus-visible:outline-none"
                onClick={() => {
                  onPick(p);
                  setSearch("");
                  setResults(null);
                }}
              >
                {p.name}
                {p.taxId && <span className="ml-2 text-xs text-muted-foreground tabular-nums">{p.taxId}</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
