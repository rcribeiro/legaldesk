import type { ReactNode } from "react";

import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { CurrencyPicker } from "@/components/currency/currency-picker";
import { ReferencePicker } from "@/features/reference-lists/reference-picker";

import { parseDecimalInput } from "./decimal-input.ts";
import { billingMessages } from "./messages";
import type { ArrangementTerms, ContactRow, OverrideRow } from "./payor-rows";
import { PayorPaymentTerms } from "./payor-payment-terms";

/**
 * A Payor's Invoice Contacts (ADR-0035 §7) and its own values (spec §1.2), each shown with its effective value and where it
 * comes from ("da regra" / "deste pagador").
 */
export function PayorDetails({
  index,
  payorName,
  contacts,
  overrides,
  terms,
  errors,
  onContacts,
  onOverrides,
  picker,
}: {
  index: number;
  payorName: string;
  contacts: ContactRow[];
  overrides: OverrideRow;
  terms: ArrangementTerms;
  errors: Record<string, string>;
  onContacts: (rows: ContactRow[]) => void;
  onOverrides: (row: OverrideRow) => void;
  picker: ReactNode;
}) {
  const { m, format, number, locale } = useI18n(billingMessages);
  const set = (j: number, patch: Partial<ContactRow>) =>
    onContacts(contacts.map((c, k) => (k === j ? { ...c, ...patch } : c)));
  const language = (code: string) => (code ? (m[`language.${code}` as "language.pt-BR"] ?? code) : m.sameAsInvoice);
  const effective = (own: string, inherited: string, show: (v: string) => string) =>
    own
      ? format(m.effectiveFromPayor, { value: show(own) })
      : format(m.effectiveFromArrangement, { value: show(inherited) });
  const discountEffective = () => {
    const own = parseDecimalInput(overrides.discount, locale);
    if (own !== null && Number.isNaN(own)) return m.invalidNumber;
    if (own !== null) return `${format(m.effectiveFromPayor, { value: `${number(own)}%` })} ${m.payorDiscountReplaces}`;
    const standard = terms.standardDiscount;
    if (standard !== null && terms.otherPercentageDiscounts)
      return format(m.effectiveStandardAndOthers, { value: `${number(standard)}%` });
    if (standard !== null) return format(m.effectiveStandardOnly, { value: `${number(standard)}%` });
    return terms.otherPercentageDiscounts ? m.effectiveOthersOnly : m.noStandardDiscount;
  };
  const contactError = (j: number) =>
    ["personId", "emailId", "addressId", "phoneId"]
      .map((f) => errors[`payors[${index}].contacts[${j}].${f}`])
      .find(Boolean);

  return (
    <div className="flex flex-col gap-4 rounded-md bg-muted/40 p-3" data-tour="arrangement-payor-details">
      <section className="flex flex-col gap-2" aria-label={`${m.invoiceContacts}: ${payorName}`}>
        <h4 className="text-sm font-semibold">{m.invoiceContacts}</h4>
        <p className="text-xs text-muted-foreground">{m.invoiceContactsHelp}</p>
        {contacts.map((c, j) => (
          <div
            key={c.personId}
            className="grid gap-2 rounded-sm border bg-card p-2 md:grid-cols-[1fr_1fr_1fr_1fr_auto_auto]"
          >
            <span className="self-center text-sm font-medium">{c.personName}</span>
            <Select
              aria-label={`${m.contactEmail}: ${c.personName}`}
              value={c.emailId}
              onChange={(e) => set(j, { emailId: e.target.value })}
            >
              <option value="">{c.emails.length ? m.mainEmail : m.noEmail}</option>
              {c.emails.map((x) => (
                <option key={x.id} value={x.id}>
                  {x.label}
                </option>
              ))}
            </Select>
            <Select
              aria-label={`${m.deliveryAddress}: ${c.personName}`}
              value={c.addressId}
              onChange={(e) => set(j, { addressId: e.target.value })}
            >
              <option value="">{m.payorBillingAddress}</option>
              {c.addresses.map((x) => (
                <option key={x.id} value={x.id}>
                  {x.label}
                </option>
              ))}
            </Select>
            <Select
              aria-label={`${m.contactPhone}: ${c.personName}`}
              value={c.phoneId}
              onChange={(e) => set(j, { phoneId: e.target.value })}
            >
              <option value="">{c.phones.length ? m.mainPhone : m.noPhone}</option>
              {c.phones.map((x) => (
                <option key={x.id} value={x.id}>
                  {x.label}
                </option>
              ))}
            </Select>
            <label className="flex items-center gap-1 text-xs">
              <input
                type="radio"
                name={`primary-contact-${index}`}
                checked={c.primary}
                onChange={() => onContacts(contacts.map((x, k) => ({ ...x, primary: k === j })))}
              />
              {m.primaryContact}
            </label>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              aria-label={`${m.remove}: ${c.personName}`}
              disabled={contacts.length === 1}
              title={contacts.length === 1 ? m.lastContact : undefined}
              onClick={() => {
                const rest = contacts.filter((_, k) => k !== j);
                onContacts(c.primary && rest.length ? rest.map((x, k) => ({ ...x, primary: k === 0 })) : rest);
              }}
            >
              <Icon name="delete" size="sm" />
            </Button>
            {c.fallback.length > 0 && (
              <p className="text-xs text-muted-foreground md:col-span-6">{m.contactFallback}</p>
            )}
            {contactError(j) && (
              <p role="alert" className="text-xs text-destructive md:col-span-6">
                {contactError(j)}
              </p>
            )}
          </div>
        ))}
        {errors[`payors[${index}].contacts`] && (
          <p role="alert" className="text-xs text-destructive">
            {errors[`payors[${index}].contacts`]}
          </p>
        )}
        {picker}
      </section>

      <section className="flex flex-col gap-2" aria-label={`${m.payorOverrides}: ${payorName}`}>
        <h4 className="text-sm font-semibold">{m.payorOverrides}</h4>
        <p className="text-xs text-muted-foreground">{m.payorOverridesHelp}</p>
        <div className="grid gap-3 md:grid-cols-4">
          <label className="flex flex-col gap-1 text-xs">
            {m.currency}
            <CurrencyPicker
              optional
              aria-label={`${m.currency}: ${payorName}`}
              placeholder={terms.currency}
              aria-invalid={!!errors[`payors[${index}].overrides.currency`]}
              value={overrides.currency}
              onChange={(currency) => onOverrides({ ...overrides, currency })}
            />
            <span className="text-muted-foreground" data-testid={`effective-currency-${index}`}>
              {effective(overrides.currency.trim(), terms.currency, (v) => v)}
            </span>
          </label>
          <label className="flex flex-col gap-1 text-xs">
            {m.invoiceLanguage}
            <Select
              value={overrides.invoiceLanguage}
              onChange={(e) => onOverrides({ ...overrides, invoiceLanguage: e.target.value })}
            >
              <option value="">{m.fromArrangement}</option>
              {["pt-BR", "en", "es"].map((l) => (
                <option key={l} value={l}>
                  {language(l)}
                </option>
              ))}
            </Select>
            <span className="text-muted-foreground">
              {effective(overrides.invoiceLanguage, terms.invoiceLanguage, language)}
            </span>
          </label>
          <label className="flex flex-col gap-1 text-xs">
            {m.coverLetterLanguage}
            <Select
              value={overrides.coverLetterLanguage}
              onChange={(e) => onOverrides({ ...overrides, coverLetterLanguage: e.target.value })}
            >
              <option value="">{m.fromArrangement}</option>
              {["pt-BR", "en", "es"].map((l) => (
                <option key={l} value={l}>
                  {language(l)}
                </option>
              ))}
            </Select>
            <span className="text-muted-foreground">
              {effective(overrides.coverLetterLanguage, terms.coverLetterLanguage, language)}
            </span>
          </label>
          <label className="flex flex-col gap-1 text-xs" data-tour={index === 0 ? "payor-discount" : undefined}>
            {m.payorDiscount}
            <Input
              inputMode="decimal"
              value={overrides.discount}
              aria-invalid={!!errors[`payors[${index}].overrides.discount`]}
              onChange={(e) => onOverrides({ ...overrides, discount: e.target.value })}
            />
            <span className="text-muted-foreground" data-testid={`effective-discount-${index}`}>
              {discountEffective()}
            </span>
          </label>
        </div>
        <label
          className="flex flex-col gap-1 text-xs md:max-w-sm"
          data-tour={index === 0 ? "payor-billing-office" : undefined}
        >
          {m.payorBillingOffice}
          <ReferencePicker
            list="offices"
            aria-invalid={!!errors[`payors[${index}].overrides.billingOfficeId`]}
            value={overrides.billingOffice}
            onPick={(billingOffice) => onOverrides({ ...overrides, billingOffice })}
          />
          <span className="text-muted-foreground" data-testid={`effective-billing-office-${index}`}>
            {overrides.billingOffice
              ? format(m.effectiveFromPayor, { value: overrides.billingOffice.label })
              : terms.billingOffice
                ? format(m.effectiveFromArrangement, { value: terms.billingOffice })
                : m.payorBillingOfficeNone}
          </span>
          <span className="text-muted-foreground">{m.payorBillingOfficeHelp}</span>
        </label>
        <PayorPaymentTerms
          index={index}
          value={overrides.paymentTerms}
          officeId={overrides.billingOffice?.id ?? null}
          onChange={(paymentTerms) => onOverrides({ ...overrides, paymentTerms })}
        />
        {[
          errors[`payors[${index}].overrides.currency`],
          errors[`payors[${index}].overrides.discount`],
          errors[`payors[${index}].overrides.billingOfficeId`],
        ]
          .filter(Boolean)
          .map((error) => (
            <p key={error} role="alert" className="text-xs text-destructive">
              {error}
            </p>
          ))}
      </section>
    </div>
  );
}
