/**
 * Applies a Layout's Conditions to one record: which fields are visible, required and read-only. Twin of the server's
 * ILayoutRules (LayoutRules.cs); tests/conformance/layouts.json keeps them identical. The server re-checks on save.
 * - A hidden section hides its fields; a hidden field is never required.
 * - Required = a required Custom Field, or requiredWhen holds.
 * - Fields the record lacks are null, so `matter.closingDate != null` works.
 * - A Condition that fails at runtime falls back to the default (visible, not required, editable).
 */
import { ExpressionError, evaluateCondition } from "./expressions.ts";
import type { ConfigurationDocument, EntityField, FieldState, Layout, LayoutUser } from "./types.ts";

export type LayoutContext = {
  configuration: ConfigurationDocument;
  layout: Layout;
  entity: { name: string; standardFields: EntityField[] };
  /** Standard field values by name, plus `custom`: Custom Field values by key. */
  record: Record<string, unknown>;
  user: LayoutUser;
  /** Today in the Tenant's time zone, yyyy-MM-dd. */
  today: string;
};

function variables(context: LayoutContext): Record<string, unknown> {
  const record: Record<string, unknown> = {};
  for (const field of context.entity.standardFields) record[field.name] = context.record[field.name] ?? null;
  const given = (context.record.custom ?? {}) as Record<string, unknown>;
  record.custom = Object.fromEntries(
    context.configuration.customFields
      .filter((f) => f.entity === context.entity.name)
      .map((f) => [f.key, given[f.key] ?? null]),
  );
  return { [context.entity.name]: record, user: context.user, today: context.today };
}

function holds(
  condition: string | null | undefined,
  vars: Record<string, unknown>,
  fallback: boolean,
  absent: boolean,
): boolean {
  if (!condition?.trim()) return absent;
  try {
    return evaluateCondition(condition, vars);
  } catch (e) {
    if (e instanceof ExpressionError) return fallback;
    throw e;
  }
}

/** The state of every field placed in the Layout, keyed by field (`status`, `custom.courtRegion`). */
export function evaluateLayout(context: LayoutContext): Record<string, FieldState> {
  const vars = variables(context);
  const required = new Set(
    context.configuration.customFields
      .filter((f) => f.entity === context.entity.name && f.required)
      .map((f) => `custom.${f.key}`),
  );
  const states: Record<string, FieldState> = {};
  for (const section of context.layout.sections) {
    const sectionVisible = holds(section.visibleWhen, vars, true, true);
    for (const field of section.fields) {
      const visible = sectionVisible && holds(field.visibleWhen, vars, true, true);
      states[field.field] = {
        visible,
        required: visible && (required.has(field.field) || holds(field.requiredWhen, vars, false, false)),
        readOnly: visible && holds(field.readOnlyWhen, vars, false, false),
      };
    }
  }
  return states;
}

const valueOf = (record: Record<string, unknown>, field: string) =>
  field.startsWith("custom.") ? ((record.custom ?? {}) as Record<string, unknown>)[field.slice(7)] : record[field];

const isEmpty = (v: unknown) =>
  v === null || v === undefined || (typeof v === "string" && v.trim() === "") || (Array.isArray(v) && v.length === 0);

/** Visible required fields that are empty: what blocks saving the record. */
export function missingRequired(context: LayoutContext): string[] {
  return Object.entries(evaluateLayout(context))
    .filter(([field, s]) => s.required && isEmpty(valueOf(context.record, field)))
    .map(([field]) => field);
}
