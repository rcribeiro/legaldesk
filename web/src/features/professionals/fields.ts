import type { ReferenceControl, StandardField } from "@/configuration/layout-form";
import type { Layout } from "@/configuration/types";
import type { LocalizedText } from "@/i18n/locale";

import { professionalMessages, type ProfessionalMessages } from "./messages";

export type CategoryOption = { id: string; code: string; name: string; active: boolean };

/**
 * The Professional's standard fields as Layouts and Conditions see them (same names as ProfessionalEntity on the server).
 * `category` holds the Category's code, as the server's Conditions read it; period fields are this month's values.
 */
export function professionalFields(
  m: ProfessionalMessages,
  categories: CategoryOption[],
  currentCategory: string | undefined,
  canEdit: boolean,
  pickers?: { officeId?: ReferenceControl; practiceGroupId?: ReferenceControl },
): StandardField[] {
  const editable = (field: StandardField): StandardField => (canEdit ? field : { ...field, readOnly: true });
  return [
    { name: "name", kind: "text", label: m.name, help: m.nameHelp, readOnly: true },
    editable({
      name: "initials",
      kind: "text",
      label: m.initials,
      required: true,
      maxLength: 10,
      help: m.initialsHelp,
    }),
    editable({ name: "displayName", kind: "text", label: m.displayName, maxLength: 50, help: m.displayNameHelp }),
    editable({ name: "barNumber", kind: "text", label: m.barNumber, help: m.barNumberHelp, maxLength: 20 }),
    editable({
      name: "category",
      kind: "choice",
      label: m.category,
      help: m.categoryHelp,
      required: true,
      // Inactive Categories can't be chosen, but the one already in effect stays visible.
      options: categories
        .filter((c) => c.active || c.code === currentCategory)
        .map((c) => ({ value: c.code, label: `${c.name} (${c.code})` })),
    }),
    editable({ name: "partner", kind: "boolean", label: m.partner, required: true, help: m.partnerHelp }),
    editable({ name: "reviewer", kind: "boolean", label: m.reviewer, required: true, help: m.reviewerHelp }),
    editable({ name: "dailyHours", kind: "number", label: m.dailyHours, required: true, help: m.dailyHoursHelp }),
    editable({
      name: "officeId",
      kind: "reference",
      required: true,
      label: m.office,
      help: m.officeHelp,
      reference: pickers?.officeId,
    }),
    editable({
      name: "practiceGroupId",
      kind: "reference",
      required: true,
      label: m.practiceGroup,
      help: m.practiceGroupHelp,
      reference: pickers?.practiceGroupId,
    }),
    editable({ name: "startedOn", kind: "date", label: m.startedOn, required: true, help: m.startedOnHelp }),
    { name: "leftOn", kind: "date", label: m.leftOn, help: m.leftOnHelp, readOnly: true },
    {
      name: "status",
      kind: "choice",
      label: m.status,
      help: m.statusHelp,
      readOnly: true,
      options: [
        { value: "Active", label: m.statusActive },
        { value: "Inactive", label: m.statusInactive },
      ],
    },
    editable({ name: "login", kind: "text", label: m.login, maxLength: 100, help: m.loginHelp }),
    editable({ name: "notes", kind: "longText", label: m.notes, help: m.notesHelp }),
  ];
}

const text = (key: keyof ProfessionalMessages): LocalizedText => ({
  "pt-BR": professionalMessages["pt-BR"][key],
  en: professionalMessages.en[key],
  es: professionalMessages.es[key],
});

/** The product's default Professional Layout, used until a Tenant publishes its own (ADR-0019). */
export const defaultProfessionalLayout: Layout = {
  entity: "professional",
  key: "default",
  name: text("professionals"),
  sections: [
    {
      key: "identification",
      label: text("identification"),
      fields: ["name", "initials", "displayName", "barNumber"].map((field) => ({ field })),
    },
    {
      key: "classification",
      label: text("classification"),
      fields: ["category", "partner", "reviewer", "dailyHours", "officeId", "practiceGroupId"].map((field) => ({
        field,
      })),
    },
    {
      key: "work",
      label: text("work"),
      fields: ["startedOn", "leftOn", "status", "login", "notes"].map((field) => ({ field })),
    },
  ],
};
