import type { ReactNode } from "react";

import type { LocalizedText } from "@/i18n/locale";
import type { ReferenceControl, StandardField } from "@/configuration/layout-form";
import type { Layout } from "@/configuration/types";

import { clientMessages, type ClientMessages } from "./messages";

/** The Client's standard fields as Layouts and Conditions see them (same names as ClientEntity on the server). */
export function clientFields(
  m: ClientMessages,
  kind: string | undefined,
  taxIdAddon?: ReactNode,
  pickers?: {
    responsiblePartnerId?: ReferenceControl;
    clientGroupId?: ReferenceControl;
    email?: ReferenceControl;
    phone?: ReferenceControl;
    socialProfiles?: ReferenceControl;
  },
): StandardField[] {
  return [
    { name: "code", kind: "text", label: m.code, help: m.codeHelp, readOnly: true },
    {
      name: "kind",
      kind: "choice",
      label: m.kind,
      help: m.kindHelp,
      required: true,
      options: [
        { value: "Company", label: m.kindCompany },
        { value: "Individual", label: m.kindIndividual },
        { value: "Foreign", label: m.kindForeign },
      ],
    },
    {
      name: "name",
      kind: "text",
      label: kind === "Individual" ? m.name : m.legalName,
      help: m.nameHelp,
      required: true,
      maxLength: 255,
    },
    { name: "tradeName", kind: "text", label: m.tradeName, help: m.tradeNameHelp, maxLength: 200 },
    {
      name: "taxId",
      kind: "text",
      label: m.taxId,
      required: kind !== "Foreign",
      help: m.taxIdHelp,
      maxLength: 18,
      addon: kind === "Company" ? taxIdAddon : undefined,
    },
    {
      name: "stateRegistration",
      kind: "text",
      label: m.stateRegistration,
      help: m.stateRegistrationHelp,
      maxLength: 30,
    },
    {
      name: "municipalRegistration",
      kind: "text",
      label: m.municipalRegistration,
      help: m.municipalRegistrationHelp,
      maxLength: 30,
    },
    // The Person's main e-mail and phone (what Layouts and Conditions see), edited in their lists of Contact Points (ADR-0035).
    {
      name: "email",
      kind: "text",
      label: m.emails,
      maxLength: 200,
      help: m.contactHelp,
      reference: pickers?.email,
      span: "full",
    },
    {
      name: "phone",
      kind: "text",
      label: m.phones,
      help: m.phonesHelp,
      maxLength: 60,
      reference: pickers?.phone,
      span: "full",
    },
    {
      name: "socialProfiles",
      kind: "text",
      label: m.socialProfiles,
      help: m.socialProfilesHelp,
      reference: pickers?.socialProfiles,
      span: "full",
    },
    {
      name: "stage",
      kind: "choice",
      label: m.stage,
      help: m.stageHelp,
      required: true,
      options: [
        { value: "Lead", label: m.stageLead },
        { value: "Prospect", label: m.stageProspect },
        { value: "Active", label: m.stageActive },
      ],
    },
    {
      name: "status",
      kind: "choice",
      label: m.status,
      help: m.statusHelp,
      readOnly: true,
      options: [
        { value: "Open", label: m.statusOpen },
        { value: "Closed", label: m.statusClosed },
      ],
    },
    { name: "openedOn", kind: "date", label: m.openedOn, help: m.openedOnHelp, required: true },
    { name: "closedOn", kind: "date", label: m.closedOn, help: m.closedOnHelp, readOnly: true },
    {
      name: "acceptsNewMatters",
      kind: "boolean",
      label: m.acceptsNewMatters,
      help: m.acceptsNewMattersHelp,
      required: true,
    },
    { name: "confidential", kind: "boolean", label: m.confidential, help: m.confidentialHelp, required: true },
    { name: "notes", kind: "longText", label: m.notes, help: m.notesHelp },
    {
      name: "responsiblePartnerId",
      kind: "reference",
      label: m.responsiblePartner,
      help: m.responsiblePartnerHelp,
      reference: pickers?.responsiblePartnerId,
    },
    {
      name: "clientGroupId",
      kind: "reference",
      label: m.clientGroup,
      help: m.clientGroupHelp,
      reference: pickers?.clientGroupId,
    },
  ];
}

const text = (key: keyof ClientMessages): LocalizedText => ({
  "pt-BR": clientMessages["pt-BR"][key],
  en: clientMessages.en[key],
  es: clientMessages.es[key],
});

/** The product's default Client Layout, used until a Tenant publishes its own (ADR-0019). */
export const defaultClientLayout: Layout = {
  entity: "client",
  key: "default",
  name: text("clients"),
  sections: [
    {
      key: "identification",
      label: text("identification"),
      fields: ["kind", "taxId", "name", "tradeName", "stateRegistration", "municipalRegistration"].map((field) => ({
        field,
      })),
    },
    {
      key: "contact",
      label: text("contact"),
      fields: ["email", "phone", "socialProfiles"].map((field) => ({ field })),
    },
    {
      key: "relationship",
      label: text("relationship"),
      fields: [
        "stage",
        "responsiblePartnerId",
        "clientGroupId",
        "openedOn",
        "acceptsNewMatters",
        "confidential",
        "notes",
      ].map((field) => ({ field })),
    },
  ],
};

/** CPF and CNPJ as people read them; anything else as typed. */
export function formatTaxId(taxId: string | null | undefined): string {
  if (!taxId) return "";
  if (/^\d{11}$/.test(taxId)) return `${taxId.slice(0, 3)}.${taxId.slice(3, 6)}.${taxId.slice(6, 9)}-${taxId.slice(9)}`;
  if (/^[0-9A-Z]{12}\d{2}$/.test(taxId))
    return `${taxId.slice(0, 2)}.${taxId.slice(2, 5)}.${taxId.slice(5, 8)}/${taxId.slice(8, 12)}-${taxId.slice(12)}`;
  return taxId;
}
