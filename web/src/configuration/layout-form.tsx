import { useMemo, type ReactNode } from "react";

import { DateInput } from "@/components/ui/date-input";
import { Field, Input, Select, Textarea } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import { evaluateLayout } from "./layout-rules.ts";
import type { Values } from "./layout-values.ts";
import type { ConfigurationDocument, CustomField, EntityField, ExpressionType, Layout, LayoutUser } from "./types.ts";

/** How a standard field is edited. Custom Fields get theirs from configuration. */
export type FieldKind = "text" | "longText" | "number" | "money" | "date" | "boolean" | "choice" | "reference";

/** What a `reference` field renders: a picker of another record, whose value is the record's id. */
export type ReferenceControl = (props: {
  id: string;
  value: string | null;
  onChange: (value: string | null) => void;
  readOnly: boolean;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) => ReactNode;

export type StandardField = {
  name: string;
  kind: FieldKind;
  label: string;
  /** Always required, whatever the Layout says (a rule of the product, e.g. the name). */
  required?: boolean;
  /** Never editable here (e.g. a generated code, or a status changed through an action). */
  readOnly?: boolean;
  options?: { value: string; label: string }[];
  help?: string;
  maxLength?: number;
  /** Rendered beside the input, e.g. the "Buscar dados" button next to the CNPJ. */
  addon?: ReactNode;
  /**
   * The picker of a `reference` field (e.g. the Responsible Partner, an Office), or the editor of a field whose value is
   * derived from a list (e.g. a Person's main e-mail, edited in its e-mail list, ADR-0035).
   */
  reference?: ReferenceControl;
  /** Takes the section's full width (a list editor). */
  wide?: boolean;
};

const messages = defineMessages({
  "pt-BR": { yes: "Sim", no: "Não", choose: "Selecione…" },
  en: { yes: "Yes", no: "No", choose: "Select…" },
  es: { yes: "Sí", no: "No", choose: "Selecciona…" },
});

const expressionType: Record<FieldKind, ExpressionType> = {
  text: "Text",
  longText: "Text",
  number: "Number",
  money: "Money",
  date: "Date",
  boolean: "Boolean",
  choice: "Text",
  reference: "Text",
};

/**
 * Renders a Layout for one record and applies its Conditions live (visible, required, read-only), with the same rules the
 * server enforces on save (layout-rules.ts). Field errors from the API are shown under each field.
 */
export function LayoutForm({
  entity,
  layout,
  configuration,
  standardFields,
  values,
  onChange,
  errors,
  user,
  today,
  extraRecord,
  idPrefix,
}: {
  entity: string;
  layout: Layout;
  configuration: ConfigurationDocument;
  standardFields: StandardField[];
  values: Values;
  onChange: (field: string, value: unknown) => void;
  errors: Record<string, string>;
  user: LayoutUser;
  today: string;
  /** Extra variables for Conditions, e.g. the Matter's client record. */
  extraRecord?: Record<string, unknown>;
  idPrefix: string;
}) {
  const { m, text } = useI18n(messages);
  const byName = useMemo(() => new Map(standardFields.map((f) => [f.name, f])), [standardFields]);
  const customByKey = useMemo(
    () => new Map(configuration.customFields.filter((f) => f.entity === entity).map((f) => [`custom.${f.key}`, f])),
    [configuration, entity],
  );
  const entityFields: EntityField[] = useMemo(
    () => standardFields.map((f) => ({ name: f.name, type: expressionType[f.kind] })),
    [standardFields],
  );
  const states = evaluateLayout({
    configuration,
    layout,
    entity: { name: entity, standardFields: entityFields },
    record: { ...values, ...extraRecord },
    user,
    today,
  });

  return (
    <div className="flex flex-col gap-6">
      {layout.sections.map((section) => {
        const fields = section.fields.filter((f) => states[f.field]?.visible !== false);
        if (fields.length === 0) return null;
        return (
          <fieldset key={section.key} className="grid gap-4 sm:grid-cols-2" data-section={section.key}>
            <legend className="mb-2 text-sm font-semibold text-foreground">{text(section.label)}</legend>
            {fields.map(({ field }) => {
              const state = states[field];
              const custom = customByKey.get(field);
              const standard = byName.get(field);
              if (!custom && !standard) return null;
              const id = `${idPrefix}-${field.replace(".", "-")}`;
              const value = custom ? values.custom?.[custom.key] : values[field];
              const set = (v: unknown) => onChange(field, v);
              const readOnly = (standard?.readOnly ?? false) || (state?.readOnly ?? false);
              const required = (standard?.required ?? false) || (state?.required ?? false);
              const label = custom ? text(custom.label) : standard!.label;
              const help = custom?.help ? text(custom.help) : standard?.help;
              const kind = custom ? kindOf(custom) : standard!.kind;
              const options = custom
                ? (custom.options ?? []).map((o) => ({ value: o.key, label: text(o.label) }))
                : (standard?.options ?? []);
              const wide = kind === "longText" || standard?.wide === true;
              const input = (
                <Field
                  key={field}
                  id={id}
                  label={label}
                  required={required}
                  help={help}
                  error={errors[field]}
                  className={standard?.addon ? "flex-1" : wide ? "sm:col-span-2" : undefined}
                >
                  {standard?.reference ? (
                    <ReferenceField
                      control={standard.reference}
                      value={(value as string | null) ?? null}
                      onChange={set}
                      readOnly={readOnly}
                    />
                  ) : (
                    control(kind, value, set, readOnly, options, m, standard?.maxLength, custom?.type === "MultiChoice")
                  )}
                </Field>
              );
              return standard?.addon ? (
                <div key={field} className="flex items-start gap-2">
                  {input}
                  <div className="pt-5">{standard.addon}</div>
                </div>
              ) : (
                input
              );
            })}
          </fieldset>
        );
      })}
    </div>
  );
}

function kindOf(field: CustomField): FieldKind {
  switch (field.type) {
    case "LongText":
      return "longText";
    case "Number":
      return "number";
    case "Money":
      return "money";
    case "Date":
      return "date";
    case "Boolean":
      return "boolean";
    case "Choice":
    case "MultiChoice":
      return "choice";
    default:
      return "text";
  }
}

/** Hands the `<Field>`'s id and ARIA wiring (set by cloneElement) on to the picker. */
function ReferenceField({
  control: Control,
  value,
  onChange,
  readOnly,
  ...aria
}: {
  control: ReferenceControl;
  value: string | null;
  onChange: (value: string | null) => void;
  readOnly: boolean;
  id?: string;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  return (
    <>
      {Control({
        id: aria.id ?? "",
        value,
        onChange,
        readOnly,
        "aria-invalid": aria["aria-invalid"],
        "aria-describedby": aria["aria-describedby"],
      })}
    </>
  );
}

function control(
  kind: FieldKind,
  value: unknown,
  set: (value: unknown) => void,
  readOnly: boolean,
  options: { value: string; label: string }[],
  m: { yes: string; no: string; choose: string },
  maxLength?: number,
  multiple = false,
) {
  switch (kind) {
    case "longText":
      return <Textarea value={(value as string) ?? ""} readOnly={readOnly} onChange={(e) => set(e.target.value)} />;
    case "number":
    case "money":
      return (
        <Input
          type="number"
          inputMode="decimal"
          step={kind === "money" ? "0.01" : "any"}
          value={value === null || value === undefined ? "" : String(value)}
          readOnly={readOnly}
          onChange={(e) => set(e.target.value === "" ? null : Number(e.target.value))}
        />
      );
    case "date":
      return (
        <DateInput value={(value as string) ?? ""} readOnly={readOnly} onChange={(e) => set(e.target.value || null)} />
      );
    case "boolean":
      return (
        <Select
          value={value === true ? "yes" : value === false ? "no" : ""}
          disabled={readOnly}
          onChange={(e) => set(e.target.value === "" ? null : e.target.value === "yes")}
        >
          <option value="">{m.choose}</option>
          <option value="yes">{m.yes}</option>
          <option value="no">{m.no}</option>
        </Select>
      );
    case "choice":
      return multiple ? (
        <Select
          multiple
          className="h-24"
          value={(value as string[]) ?? []}
          disabled={readOnly}
          onChange={(e) => set(Array.from(e.target.selectedOptions, (o) => o.value))}
        >
          {options.map((o) => (
            <option key={o.value} value={o.value}>
              {o.label}
            </option>
          ))}
        </Select>
      ) : (
        <Select value={(value as string) ?? ""} disabled={readOnly} onChange={(e) => set(e.target.value || null)}>
          <option value="">{m.choose}</option>
          {options.map((o) => (
            <option key={o.value} value={o.value}>
              {o.label}
            </option>
          ))}
        </Select>
      );
    default:
      return (
        <Input
          value={(value as string) ?? ""}
          readOnly={readOnly}
          maxLength={maxLength}
          onChange={(e) => set(e.target.value)}
        />
      );
  }
}
