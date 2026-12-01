import { useState } from "react";

import type { PickerOption } from "@/components/record-picker";
import { Button } from "@/components/ui/button";
import { Field } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { MonthInput } from "@/components/ui/month-input";
import { firmMonth } from "@/features/billing-arrangements/firm-month";
import { ProfessionalPicker } from "@/features/professionals/professional-picker";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";
import { useApi } from "@/useApi";

import { adjustmentText } from "./api";
import { ruleMessages } from "./rule-messages";

type Step = {
  step: string;
  sourceId: string | null;
  scope: "RateTable" | "Client" | "Matter" | null;
  source: string | null;
  adjustment: "Fixed" | "AddAmount" | "AddPercent" | "UseCategoryRate" | null;
  amount: number | null;
  percent: number | null;
  combine: "Stack" | "Replace" | null;
  before: number | null;
  after: number | null;
  detail: string | null;
};

type Explanation = {
  initials: string | null;
  category: string | null;
  invoiceCategory: string | null;
  rate: number;
  currency: string | null;
  minutes: number;
  value: number;
  problem: string | null;
  steps: Step[];
};

const messages = defineMessages({
  "pt-BR": {
    explain: "Explicar valor",
    explainHelp: "Mostra como o valor-hora de um profissional neste caso é calculado num mês, passo a passo.",
    professional: "Profissional",
    month: "Mês",
    run: "Explicar",
    close: "Fechar",
    step: "Passo",
    before: "Antes",
    after: "Depois",
    result: "Valor-hora: {rate} · categoria {category}",
    printed: "Na fatura: categoria {category}",
    "step.base": "Valor da categoria na tabela",
    "step.table-personal-rate": "Valor-hora próprio do profissional na tabela",
    "step.flat-tariff": "Valor-hora único do caso",
    "step.category-rule": "Exceção de categoria",
    "step.professional-rule": "Exceção do profissional",
    "step.use-category-rate": "Usar o valor da categoria",
    "step.skipped-currency": "Exceção em outra moeda (não aplicada)",
    "step.maximum": "Valor-hora máximo do caso",
    "step.floor": "Valor negativo vira zero",
    "step.value": "Valor de uma hora",
    "problem.no-rate-terms": "O caso não tem tabela de honorários neste mês: as horas ficam sem valor.",
    "problem.no-table-version": "A tabela não tem valores para este mês: as horas ficam sem valor.",
    "problem.no-category": "O profissional não tem categoria neste mês.",
    "problem.no-rate-for-category":
      "A categoria do profissional não tem valor nesta tabela: as horas ficam com valor zero.",
    "problem.unknown-matter": "Caso não encontrado.",
    client: "cliente",
  },
  en: {
    explain: "Explain rate",
    explainHelp: "Shows how a timekeeper's hourly rate on this matter is computed in a month, step by step.",
    professional: "Timekeeper",
    month: "Month",
    run: "Explain",
    close: "Close",
    step: "Step",
    before: "Before",
    after: "After",
    result: "Hourly rate: {rate} · classification {category}",
    printed: "On the bill: classification {category}",
    "step.base": "Classification rate on the table",
    "step.table-personal-rate": "The timekeeper's own rate on the table",
    "step.flat-tariff": "Matter's flat hourly rate",
    "step.category-rule": "Classification exception",
    "step.professional-rule": "Timekeeper exception",
    "step.use-category-rate": "Use the classification rate",
    "step.skipped-currency": "Exception in another currency (not applied)",
    "step.maximum": "Matter's maximum hourly rate",
    "step.floor": "A negative rate becomes zero",
    "step.value": "Value of one hour",
    "problem.no-rate-terms": "The matter has no rate table this month: its time has no value.",
    "problem.no-table-version": "The table has no rates for this month: the time has no value.",
    "problem.no-category": "The timekeeper has no classification this month.",
    "problem.no-rate-for-category":
      "The timekeeper's classification has no rate on this table: the time is valued at zero.",
    "problem.unknown-matter": "Matter not found.",
    client: "client",
  },
  es: {
    explain: "Explicar tarifa",
    explainHelp: "Muestra cómo se calcula la tarifa horaria de un profesional en este asunto en un mes, paso a paso.",
    professional: "Profesional",
    month: "Mes",
    run: "Explicar",
    close: "Cerrar",
    step: "Paso",
    before: "Antes",
    after: "Después",
    result: "Tarifa horaria: {rate} · categoría {category}",
    printed: "En la factura: categoría {category}",
    "step.base": "Tarifa de la categoría en el tarifario",
    "step.table-personal-rate": "Tarifa propia del profesional en el tarifario",
    "step.flat-tariff": "Tarifa horaria única del asunto",
    "step.category-rule": "Excepción de categoría",
    "step.professional-rule": "Excepción del profesional",
    "step.use-category-rate": "Usar la tarifa de la categoría",
    "step.skipped-currency": "Excepción en otra moneda (no aplicada)",
    "step.maximum": "Tarifa horaria máxima del asunto",
    "step.floor": "Una tarifa negativa pasa a cero",
    "step.value": "Valor de una hora",
    "problem.no-rate-terms": "El asunto no tiene tarifario este mes: sus horas no tienen valor.",
    "problem.no-table-version": "El tarifario no tiene tarifas para este mes: las horas no tienen valor.",
    "problem.no-category": "El profesional no tiene categoría este mes.",
    "problem.no-rate-for-category":
      "La categoría del profesional no tiene tarifa en este tarifario: las horas quedan con valor cero.",
    "problem.unknown-matter": "Asunto no encontrado.",
    client: "cliente",
  },
});

/**
 * "Explicar valor" on a Matter's Honorários card (ADR-0039 §10): for a Professional and a month, each step of the rate with the
 * table, rule or tariff that produced it. Computed live by the server; shown only with `rates.view` and `billing.view-amounts`.
 */
export function ExplainRate({ matterId }: { matterId: string }) {
  const { m, format, number, money } = useI18n(messages);
  const { m: rm } = useI18n(ruleMessages);
  const [open, setOpen] = useState(false);
  const [professional, setProfessional] = useState<PickerOption | null>(null);
  const [month, setMonth] = useState(firmMonth());
  const [asked, setAsked] = useState<string | null>(null);
  const result = useApi<Explanation>(asked);

  if (!open) {
    return (
      <div>
        <Button variant="outline" size="sm" onClick={() => setOpen(true)} data-tour="explain-rate">
          <Icon name="calculate" /> {m.explain}
        </Button>
      </div>
    );
  }

  const fmt = (v: number | null, currency: string | null) =>
    v === null ? "–" : currency ? money(v, currency) : number(v, 2);
  const stepLabel = (s: Step) => {
    const key = `step.${s.step}` as keyof typeof m;
    const name = key in m ? m[key] : s.step;
    const source = s.scope === "Client" ? m.client : s.source;
    const rule = s.adjustment
      ? ` (${adjustmentText({ ...s, adjustment: s.adjustment, currency: null }, number, rm.useCategory)})`
      : "";
    return `${name}${rule}${source ? ` · ${source}` : ""}`;
  };

  return (
    <section
      className="flex flex-col gap-3 rounded-sm border p-3"
      aria-labelledby="explain-heading"
      data-tour="explain-rate"
    >
      <h3 id="explain-heading" className="text-sm font-semibold">
        {m.explain}
      </h3>
      <p className="text-xs text-muted-foreground">{m.explainHelp}</p>
      <form
        className="flex flex-wrap items-end gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (professional && month)
            setAsked(`/api/rates/explain?matterId=${matterId}&professionalId=${professional.id}&month=${month}`);
        }}
      >
        <Field id="explain-professional" label={m.professional} className="min-w-64">
          <ProfessionalPicker value={professional} onPick={setProfessional} />
        </Field>
        <Field id="explain-month" label={m.month}>
          <MonthInput value={month} onChange={(e) => setMonth(e.target.value)} />
        </Field>
        <Button type="submit" disabled={!professional || !month}>
          {m.run}
        </Button>
        <Button
          type="button"
          variant="ghost"
          onClick={() => {
            setOpen(false);
            setAsked(null);
          }}
        >
          {m.close}
        </Button>
      </form>
      {result.status === "error" && asked && (
        <p role="alert" className="text-sm text-destructive">
          {result.message}
        </p>
      )}
      {result.status === "ok" && asked && (
        <div className="flex flex-col gap-2" role="status">
          {result.data.problem && (
            <p className="text-sm text-warning">
              {(m as Record<string, string>)[`problem.${result.data.problem}`] ?? result.data.problem}
            </p>
          )}
          <Table>
            <thead>
              <tr>
                <Th>{m.step}</Th>
                <Th className="text-right">{m.before}</Th>
                <Th className="text-right">{m.after}</Th>
              </tr>
            </thead>
            <tbody>
              {result.data.steps
                .filter((s) => s.step !== "value")
                .map((s, i) => (
                  <tr key={i}>
                    <Td>{stepLabel(s)}</Td>
                    <Td className="text-right tabular-nums">{fmt(s.before, result.data.currency)}</Td>
                    <Td className="text-right tabular-nums">{fmt(s.after, result.data.currency)}</Td>
                  </tr>
                ))}
            </tbody>
          </Table>
          <p className="text-sm font-semibold">
            {format(m.result, {
              rate: fmt(result.data.rate, result.data.currency),
              category: result.data.category ?? "–",
            })}
          </p>
          {result.data.invoiceCategory && (
            <p className="text-xs text-muted-foreground">
              {format(m.printed, { category: result.data.invoiceCategory })}
            </p>
          )}
        </div>
      )}
    </section>
  );
}
