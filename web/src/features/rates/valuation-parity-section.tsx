import { useState } from "react";

import { useAccess } from "@/auth/access";
import { ExportButton } from "@/components/list/sort-filter";
import { Button } from "@/components/ui/button";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";
import { useApi } from "@/useApi";

import { monthLabel } from "./api";

type ParityItem = {
  timeEntryId: string;
  outcome: string;
  legacyId: string | null;
  matter: string | null;
  professional: string | null;
  month: string;
  minutes: number;
  billingStatus: string;
  legacyRate: number | null;
  legacyValue: number | null;
  legacyCurrency: string | null;
  rate: number;
  value: number;
  currency: string | null;
};

type ParitySummary = {
  runId: string;
  outcomes: Record<string, number>;
  totals: { currency: string | null; legacy: number; ours: number }[];
  flagged: ParityItem[];
  next: string | null;
};

const OUTCOMES = [
  "equal",
  "valuation-rounding",
  "valuation-legacy-zero",
  "valuation-personal-rate-category",
  "valuation-billed-kept",
  "valuation-no-rate",
  "valuation-currency",
  "valuation-differs",
  "valuation-legacy-missing",
  "valuation-legacy-code-shared",
] as const;

const messages = defineMessages({
  "pt-BR": {
    title: "Valorização",
    intro:
      "O valor de cada lançamento trazido, calculado aqui com as tabelas, honorários e exceções migrados, comparado com o que o SISJURI guardava.",
    outcome: "Resultado",
    entries: "Lançamentos",
    totals: "Lançamentos não faturados, por moeda",
    currency: "Moeda",
    legacy: "Sistema anterior",
    ours: "LegalDesk",
    flagged: "A conferir",
    noFlagged: "Nenhum lançamento a conferir.",
    legacyId: "Lançamento",
    matter: "Caso",
    timekeeper: "Profissional",
    month: "Mês",
    rate: "Valor-hora",
    value: "Valor",
    more: "Mostrar mais",
    "outcome.equal": "Mesmo valor",
    "outcome.valuation-rounding": "Só arredondamento",
    "outcome.valuation-legacy-zero": "Zero no sistema anterior",
    "outcome.valuation-personal-rate-category": "Valor-hora próprio em outra categoria",
    "outcome.valuation-billed-kept": "Faturado, mantém o valor",
    "outcome.valuation-no-rate": "Sem valor na tabela",
    "outcome.valuation-currency": "Moeda diferente",
    "outcome.valuation-differs": "Valor diferente",
    "outcome.valuation-legacy-missing": "Sem valor no sistema anterior",
    "outcome.valuation-legacy-code-shared": "Código do sistema anterior repetido",
  },
  en: {
    title: "Time values",
    intro:
      "Each migrated entry's value, computed here from the migrated tables, matter rates and exceptions, compared with what SISJURI stored.",
    outcome: "Outcome",
    entries: "Entries",
    totals: "Unbilled entries, per currency",
    currency: "Currency",
    legacy: "Previous system",
    ours: "LegalDesk",
    flagged: "To check",
    noFlagged: "No entries to check.",
    legacyId: "Entry",
    matter: "Matter",
    timekeeper: "Timekeeper",
    month: "Month",
    rate: "Rate",
    value: "Value",
    more: "Show more",
    "outcome.equal": "Same value",
    "outcome.valuation-rounding": "Rounding only",
    "outcome.valuation-legacy-zero": "Zero in the previous system",
    "outcome.valuation-personal-rate-category": "Own rate under another classification",
    "outcome.valuation-billed-kept": "Billed, keeps its value",
    "outcome.valuation-no-rate": "No rate on the table",
    "outcome.valuation-currency": "Another currency",
    "outcome.valuation-differs": "Different value",
    "outcome.valuation-legacy-missing": "No value in the previous system",
    "outcome.valuation-legacy-code-shared": "Previous system code shared",
  },
  es: {
    title: "Valorización",
    intro:
      "El valor de cada registro traído, calculado aquí con los tarifarios, tarifas y excepciones migrados, comparado con el que guardaba SISJURI.",
    outcome: "Resultado",
    entries: "Registros",
    totals: "Registros no facturados, por moneda",
    currency: "Moneda",
    legacy: "Sistema anterior",
    ours: "LegalDesk",
    flagged: "A revisar",
    noFlagged: "Ningún registro a revisar.",
    legacyId: "Registro",
    matter: "Asunto",
    timekeeper: "Profesional",
    month: "Mes",
    rate: "Tarifa",
    value: "Valor",
    more: "Mostrar más",
    "outcome.equal": "Mismo valor",
    "outcome.valuation-rounding": "Solo redondeo",
    "outcome.valuation-legacy-zero": "Cero en el sistema anterior",
    "outcome.valuation-personal-rate-category": "Tarifa propia en otra categoría",
    "outcome.valuation-billed-kept": "Facturado, mantiene el valor",
    "outcome.valuation-no-rate": "Sin tarifa en el tarifario",
    "outcome.valuation-currency": "Otra moneda",
    "outcome.valuation-differs": "Valor distinto",
    "outcome.valuation-legacy-missing": "Sin valor en el sistema anterior",
    "outcome.valuation-legacy-code-shared": "Código del sistema anterior repetido",
  },
});

/**
 * The Migration Report's "Valorização" section (docs/specs/rates-and-valuation.md, Valuation Parity Run): outcomes, Unbilled totals per
 * currency and the entries to check, with their CSV. Money: shown only with `billing.view-amounts` (the server checks it too).
 */
export function ValuationParitySection({ runId }: { runId: string }) {
  const { can } = useAccess();
  if (!can("billing.view-amounts")) return null;
  return <Parity runId={runId} />;
}

function Parity({ runId }: { runId: string }) {
  const { m, count, number, money } = useI18n(messages);
  const [after, setAfter] = useState<string | null>(null);
  const [more, setMore] = useState<ParityItem[]>([]);
  const summary = useApi<ParitySummary>(`/api/migration/valuation-parity?runId=${runId}`);
  const page = useApi<ParitySummary>(after ? `/api/migration/valuation-parity?runId=${runId}&after=${after}` : null);
  if (summary.status !== "ok") return null;
  const data = summary.data;
  const current = page.status === "ok" && after ? page.data.flagged : [];
  const flagged = [...data.flagged, ...more, ...current];
  const next = page.status === "ok" && after ? page.data.next : data.next;
  const amount = (v: number | null, c: string | null) =>
    v === null ? "–" : c && /^[A-Z]{3}$/.test(c) ? money(v, c) : number(v, 2);

  return (
    <section className="flex flex-col gap-3" aria-labelledby="valuation-parity-heading" data-tour="report-valuation">
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="valuation-parity-heading" className="mr-auto text-lg font-semibold">
          {m.title}
        </h2>
        <ExportButton list="valuation-parity" query={`runId=${runId}`} count={null} />
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      <Table>
        <thead>
          <tr>
            <Th>{m.outcome}</Th>
            <Th className="text-right">{m.entries}</Th>
          </tr>
        </thead>
        <tbody>
          {OUTCOMES.filter((o) => data.outcomes[o]).map((o) => (
            <tr key={o}>
              <Td>{m[`outcome.${o}`]}</Td>
              <Td className="text-right tabular-nums">{count(data.outcomes[o] ?? 0)}</Td>
            </tr>
          ))}
        </tbody>
      </Table>
      <h3 className="text-sm font-semibold">{m.totals}</h3>
      <Table>
        <thead>
          <tr>
            <Th>{m.currency}</Th>
            <Th className="text-right">{m.legacy}</Th>
            <Th className="text-right">{m.ours}</Th>
          </tr>
        </thead>
        <tbody>
          {data.totals.map((t) => (
            <tr key={t.currency ?? "-"}>
              <Td className="font-mono">{t.currency ?? "–"}</Td>
              <Td className="text-right tabular-nums">{amount(t.legacy, t.currency)}</Td>
              <Td className="text-right tabular-nums">{amount(t.ours, t.currency)}</Td>
            </tr>
          ))}
        </tbody>
      </Table>
      <h3 className="text-sm font-semibold">{m.flagged}</h3>
      {flagged.length === 0 ? (
        <p className="text-sm text-muted-foreground">{m.noFlagged}</p>
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.outcome}</Th>
              <Th>{m.legacyId}</Th>
              <Th>{m.matter}</Th>
              <Th>{m.timekeeper}</Th>
              <Th>{m.month}</Th>
              <Th className="text-right">
                {m.legacy} ({m.rate} · {m.value})
              </Th>
              <Th className="text-right">
                {m.ours} ({m.rate} · {m.value})
              </Th>
            </tr>
          </thead>
          <tbody>
            {flagged.map((i) => (
              <tr key={i.timeEntryId}>
                <Td>{(m as Record<string, string>)[`outcome.${i.outcome}`] ?? i.outcome}</Td>
                <Td className="font-mono">{i.legacyId}</Td>
                <Td className="font-mono">{i.matter}</Td>
                <Td className="font-mono">{i.professional}</Td>
                <Td>{monthLabel(i.month)}</Td>
                <Td className="text-right tabular-nums">
                  {amount(i.legacyRate, i.legacyCurrency)} · {amount(i.legacyValue, i.legacyCurrency)}
                </Td>
                <Td className="text-right tabular-nums">
                  {amount(i.rate, i.currency)} · {amount(i.value, i.currency)}
                </Td>
              </tr>
            ))}
          </tbody>
        </Table>
      )}
      {next && (
        <div className="print:hidden">
          <Button
            variant="ghost"
            onClick={() => {
              setMore((x) => [...x, ...current]);
              setAfter(next);
            }}
          >
            {m.more}
          </Button>
        </div>
      )}
    </section>
  );
}
