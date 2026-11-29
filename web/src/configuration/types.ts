/** Mirrors LegalDesk.Platform.Configuration.Contracts (ConfigurationDocument.cs), as the API sends it. */

export type LocalizedText = { "pt-BR": string; en: string; es: string };

export type CustomFieldType = "Text" | "LongText" | "Number" | "Money" | "Date" | "Boolean" | "Choice" | "MultiChoice";

export type CustomField = {
  entity: string;
  key: string;
  label: LocalizedText;
  type: CustomFieldType;
  required?: boolean;
  options?: { key: string; label: LocalizedText }[] | null;
  help?: LocalizedText | null;
};

export type LayoutField = {
  field: string;
  visibleWhen?: string | null;
  requiredWhen?: string | null;
  readOnlyWhen?: string | null;
};

export type LayoutSection = { key: string; label: LocalizedText; fields: LayoutField[]; visibleWhen?: string | null };

export type Layout = { entity: string; key: string; name: LocalizedText; sections: LayoutSection[] };

/** `settings`: Tenant Settings that differ from their defaults, by key (ADR-0035); edit them at /api/configuration/settings. */
export type ConfigurationDocument = {
  customFields: CustomField[];
  layouts: Layout[];
  settings?: Record<string, unknown> | null;
};

export type PublishedConfiguration = { version: number; document: ConfigurationDocument };

export type ExpressionType = "Text" | "Number" | "Money" | "Date" | "DateTime" | "Boolean" | "Record" | "List";

export type EntityField = { name: string; type: ExpressionType };

export type LayoutUser = { id: string; login: string; roles: string[] };

export type FieldState = { visible: boolean; required: boolean; readOnly: boolean };
