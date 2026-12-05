import assert from "node:assert/strict";
import { test } from "node:test";

import type { LineHistoryChange } from "./api.ts";
import { actionLabel, fieldLabel, historyValue, sourceLabel } from "./line-history.ts";
import type { PanelMessages } from "./panel-messages.ts";

const p = {
  followsWorked: "o trabalhado",
  blank: "(vazio)",
  reviewed: "Revisado",
  pending: "Pendente",
  "action.set-billable-time": "Tempo revisado alterado",
  "source.edit-total": "por Editar total",
  "source.conclude": "ao concluir o caso",
  "field.billableMinutes": "Tempo revisado",
} as unknown as PanelMessages;
const f = {
  p,
  hours: (m: number) => `${(m / 60).toFixed(2)} h`,
  date: (iso: string) => iso.split("-").reverse().join("/"),
  billable: "cobrável",
  nonBillable: "não cobrável",
};
const change = (over: Partial<LineHistoryChange>): LineHistoryChange => ({
  field: "narrative",
  before: null,
  after: null,
  beforeLabel: null,
  afterLabel: null,
  ...over,
});

test("a time reads in hours, and null as following the worked time", () => {
  const c = change({ field: "billableMinutes", before: null, after: 30 });
  assert.equal(historyValue(c, "before", f), "o trabalhado");
  assert.equal(historyValue(c, "after", f), "0.50 h");
});

test("an id reads by the name the server sent; a day, a flag and a review status in words", () => {
  assert.equal(
    historyValue(change({ field: "billedAsProfessionalId", before: "x", beforeLabel: "CF · Carlos" }), "before", f),
    "CF · Carlos",
  );
  assert.equal(historyValue(change({ field: "workedOn", after: "2026-10-20" }), "after", f), "20/10/2026");
  assert.equal(historyValue(change({ field: "billable", before: true, after: false }), "after", f), "não cobrável");
  assert.equal(historyValue(change({ field: "billingReviewStatus", after: "Reviewed" }), "after", f), "Revisado");
  assert.equal(historyValue(change({ field: "narrative", before: "" }), "before", f), "(vazio)");
});

test("actions, sources and fields fall back to what the server sent when the screen doesn't name them", () => {
  assert.equal(actionLabel(p, "set-billable-time"), "Tempo revisado alterado");
  assert.equal(actionLabel(p, "something-new"), "something-new");
  assert.equal(sourceLabel(p, "edit-total"), "por Editar total");
  assert.equal(sourceLabel(p, "prebill-conclude:12"), "ao concluir o caso");
  assert.equal(sourceLabel(p, "unknown"), "");
  assert.equal(fieldLabel(p, "billableMinutes"), "Tempo revisado");
  assert.equal(fieldLabel(p, "other"), "other");
});
