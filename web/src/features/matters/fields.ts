import type { StandardField } from "@/configuration/layout-form";
import type { Layout } from "@/configuration/types";
import type { LocalizedText } from "@/i18n/locale";

import { matterMessages, type MatterMessages } from "./messages";

/** The Matter's standard fields as Layouts and Conditions see them (same names as MatterEntity on the server). */
export function matterFields(m: MatterMessages): StandardField[] {
  return [
    { name: "number", kind: "text", label: m.number, readOnly: true },
    { name: "title", kind: "text", label: m.title, required: true, maxLength: 200 },
    { name: "description", kind: "longText", label: m.description },
    {
      name: "status",
      kind: "choice",
      label: m.status,
      readOnly: true,
      options: [
        { value: "Open", label: m.statusOpen },
        { value: "Closed", label: m.statusClosed },
      ],
    },
    { name: "openedOn", kind: "date", label: m.openedOn, required: true },
    { name: "closedOn", kind: "date", label: m.closedOn, readOnly: true },
    { name: "confidential", kind: "boolean", label: m.confidential, required: true },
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
  ],
};
