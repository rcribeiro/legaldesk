import type { Arrangement, BillingStop } from "./api";

export const STOP_KINDS = ["fees", "services", "expenses", "successFees"] as const;
export type StopKind = (typeof STOP_KINDS)[number];
export type StopRows = Record<StopKind, { on: boolean; reason: string }>;

/** Each kind's label, the Item Kind's own message. */
export const STOP_LABEL = {
  fees: "kind.Fees",
  services: "kind.Services",
  expenses: "kind.Expenses",
  successFees: "kind.SuccessFees",
} as const satisfies Record<StopKind, string>;

export const emptyStops = (): StopRows => ({
  fees: { on: false, reason: "" },
  services: { on: false, reason: "" },
  expenses: { on: false, reason: "" },
  successFees: { on: false, reason: "" },
});

export const stopsOf = (a: Arrangement): StopRows => {
  const rows = emptyStops();
  for (const kind of STOP_KINDS) {
    const reason = a.billingStopped?.[kind] ?? null;
    rows[kind] = { on: reason !== null, reason: reason ?? "" };
  }
  return rows;
};

/** The request's billingStopped: a stopped kind sends its reason ("" lets the server say a reason is required). */
export const stopsBody = (rows: StopRows): BillingStop => ({
  fees: rows.fees.on ? rows.fees.reason.trim() : null,
  services: rows.services.on ? rows.services.reason.trim() : null,
  expenses: rows.expenses.on ? rows.expenses.reason.trim() : null,
  successFees: rows.successFees.on ? rows.successFees.reason.trim() : null,
});
