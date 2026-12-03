import type { ReferenceControl, StandardField } from "@/configuration/layout-form";
import type { Layout } from "@/configuration/types";
import type { LocalizedText } from "@/i18n/locale";

import { matterMessages, type MatterMessages } from "./messages";

/** The Matter's standard fields as Layouts and Conditions see them (same names as MatterEntity on the server). */
/** The Professional and Reference List fields of a Matter (docs/specs/pilot-fields.md §2), by API name. */
export const MATTER_REFERENCES = [
  "responsiblePartnerId",
  "requestingProfessionalId",
  "originatingProfessionalId",
  "reviewerProfessionalId",
  "officeId",
  "practiceAreaId",
  "practiceSubareaId",
] as const;

export type MatterReference = (typeof MATTER_REFERENCES)[number];

export function matterFields(
  m: MatterMessages,
  pickers?: Partial<Record<MatterReference, ReferenceControl>>,
): StandardField[] {
  const reference = (name: MatterReference, label: string, help?: string): StandardField => ({
    name,
    kind: "reference",
    label,
    help,
    reference: pickers?.[name],
  });
  return [
    { name: "number", kind: "text", label: m.number, help: m.numberHelp, readOnly: true },
    { name: "title", kind: "text", label: m.title, help: m.titleHelp, required: true, maxLength: 200 },
    { name: "description", kind: "longText", label: m.description, help: m.descriptionHelp },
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
    { name: "confidential", kind: "boolean", label: m.confidential, help: m.confidentialHelp, required: true },
    reference("responsiblePartnerId", m.responsiblePartner, m.responsiblePartnerHelp),
    reference("requestingProfessionalId", m.requestingProfessional, m.requestingProfessionalHelp),
    reference("originatingProfessionalId", m.originatingProfessional, m.originatingProfessionalHelp),
    reference("reviewerProfessionalId", m.reviewerProfessional, m.reviewerProfessionalHelp),
    reference("officeId", m.office, m.officeHelp),
    reference("practiceAreaId", m.practiceArea, m.practiceAreaHelp),
    reference("practiceSubareaId", m.practiceSubarea, m.practiceSubareaHelp),
  ];
}

const text = (key: keyof MatterMessages): LocalizedText => ({
  "pt-BR": matterMessages["pt-BR"][key],
  en: matterMessages.en[key],
  es: matterMessages.es[key],
});

/** The product's default Matter Layout, used until a Tenant publishes its own (ADR-0019). */
export const defaultMatterLayout: Layout = {
  entity: "matter",
  key: "default",
  name: text("matters"),
  sections: [
    {
      key: "details",
      label: text("details"),
      fields: ["title", "openedOn", "confidential", "description"].map((field) => ({ field })),
    },
    {
      key: "people",
      label: text("people"),
      fields: [...MATTER_REFERENCES].map((field) => ({ field })),
    },
  ],
};
