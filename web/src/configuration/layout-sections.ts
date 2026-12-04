import type { FieldState, Layout, LocalizedText } from "./types.ts";

/** Whether a field takes both columns of its section: long text and lists always; others when their definition says so. */
export function spansFull(kind: string, field?: { span?: "full" }, multiple = false): boolean {
  return kind === "longText" || multiple || field?.span === "full";
}

/**
 * The Layout's sections that show for this record (a hidden section, or one with no visible field the page renders, is left
 * out): what a
 * record page's section jump lists, in the Layout's order (ADR-0019: the Tenant's Layout decides them).
 */
export function layoutSections(
  layout: Layout,
  states: Record<string, FieldState>,
  /** Whether the page can render a field (a standard field it declares, or a Custom Field of the entity). */
  renders: (field: string) => boolean = () => true,
): { key: string; label: LocalizedText }[] {
  return layout.sections
    .filter((s) => s.fields.some((f) => states[f.field]?.visible !== false && renders(f.field)))
    .map((s) => ({ key: s.key, label: s.label }));
}
