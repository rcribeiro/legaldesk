import type { LineHistoryChange } from "./api.ts";
import type { PanelMessages } from "./panel-messages.ts";

/**
 * How a line's history reads in the detail panel (docs/specs/prebill-review-ux-v2.md §2.4): the action, the act it came from, the field
 * and each value. Pure, so it runs in `node --test`; the server sends the values and the names of the ids they hold.
 */

export function actionLabel(p: PanelMessages, action: string): string {
  const key = `action.${action}` as keyof PanelMessages;
  return key in p ? p[key] : action;
}

export function sourceLabel(p: PanelMessages, source: string): string {
  if (source.startsWith("prebill-conclude")) return p["source.conclude"];
  const key = `source.${source}` as keyof PanelMessages;
  return key in p ? p[key] : "";
}

export function fieldLabel(p: PanelMessages, field: string): string {
  const key = `field.${field}` as keyof PanelMessages;
  return key in p ? p[key] : field;
}

/** How a changed value reads: a name for an id, hours for minutes (null: it followed the Worked Time), a day, a yes/no. */
export function historyValue(
  change: LineHistoryChange,
  side: "before" | "after",
  f: {
    p: PanelMessages;
    hours: (m: number) => string;
    date: (iso: string) => string;
    billable: string;
    nonBillable: string;
  },
): string {
  const value = change[side];
  const label = side === "before" ? change.beforeLabel : change.afterLabel;
  if (label) return label;
  switch (change.field) {
    case "billableMinutes":
    case "productiveMinutes":
      return typeof value === "number" ? f.hours(value) : f.p.followsWorked;
    case "billable":
      return value === true ? f.billable : value === false ? f.nonBillable : f.p.blank;
    case "workedOn":
      return typeof value === "string" ? f.date(value.slice(0, 10)) : f.p.blank;
    case "billingReviewStatus":
      return value === "Reviewed" ? f.p.reviewed : value === "Pending" ? f.p.pending : String(value ?? f.p.blank);
    default:
      return value === null || value === undefined || value === "" ? f.p.blank : String(value);
  }
}
