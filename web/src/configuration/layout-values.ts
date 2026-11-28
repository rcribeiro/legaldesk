import type { LocalizedText } from "@/i18n/locale";

import type { ConfigurationDocument, Layout } from "./types.ts";

/** A form's values: standard fields at the top level, Custom Field values under `custom`. */
export type Values = Record<string, unknown> & { custom?: Record<string, unknown> };

const ADDITIONAL: LocalizedText = {
  "pt-BR": "Informações adicionais",
  en: "Additional information",
  es: "Información adicional",
};

/**
 * The Layout to show for an entity: the Tenant's published one, or the product's default with every Custom Field of the
 * entity in a last "Additional information" section (ADR-0019).
 */
export function layoutFor(
  entity: string,
  configuration: ConfigurationDocument,
  fallback: Layout,
  key = "default",
): Layout {
  const published = configuration.layouts.find((l) => l.entity === entity && l.key === key);
  if (published) return published;
  const custom = configuration.customFields.filter((f) => f.entity === entity);
  return custom.length === 0
    ? fallback
    : {
        ...fallback,
        sections: [
          ...fallback.sections,
          { key: "additional", label: ADDITIONAL, fields: custom.map((f) => ({ field: `custom.${f.key}` })) },
        ],
      };
}

/** Writes a field into form values: standard fields at the top level, Custom Fields under `custom`. */
export function setValue(values: Values, field: string, value: unknown): Values {
  return field.startsWith("custom.")
    ? { ...values, custom: { ...values.custom, [field.slice(7)]: value } }
    : { ...values, [field]: value };
}
