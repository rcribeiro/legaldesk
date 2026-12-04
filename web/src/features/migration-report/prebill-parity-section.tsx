import { useState } from "react";

import { useAccess } from "@/auth/access";
import { ExportButton } from "@/components/list/sort-filter";
import { Button } from "@/components/ui/button";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";
import { useApi } from "@/useApi";

type Item = {
  id: string;
  unitKey: string;
  number: number;
  kind: "Open" | "Invoiced";
  situation: string | null;
  month: string | null;
  clientCode: string | null;
  currency: string | null;
  outcome: string;
  reason: string | null;
  legacyTotal: number | null;
  ourTotal: number | null;
  lines: number;
  differingLines: number;
  termsDiffer: boolean | null;
  groupingDiffers: boolean | null;
};

type Summary = {
  runId: string;
  outcomes: { kind: string; outcome: string; reason: string | null; count: number }[];
  checks: { termsDiffer: number; groupingDiffers: number };
  totals: { kind: string; currency: string | null; legacy: number | null; ours: number | null }[];
  flagged: Item[];
  next: number | null;
};

type Detail = {
  unit: Item;
  amounts: {
    level: "Matter" | "Payor";
    legacyKey: string;
    legacyGross: number | null;
    ourGross: number | null;
    legacyDiscounts: number | null;
    ourDiscounts: number | null;
    predicted: boolean;
  }[];
  lines: {
    legacyId: string;
    timeEntryId: string | null;
    legacyValue: number | null;
    ourValue: number | null;
    outcome: string;
  }[];
};

const messages = defineMessages({
  "pt-BR": {
    title: "Pré-faturas",
    intro:
      "Cada pré-fatura do SISJURI aberta hoje, e cada uma faturada nos últimos 12 meses, recalculada aqui com os mesmos lançamentos e termos, e comparada por caso, pagador e total.",
    capsNote:
      "Pré-faturas com limite: o corte ou o uso do saldo é tomado do próprio SISJURI, e só a conta a partir dele é conferida (divisão entre casos, descontos, pagadores). Uma conferência à parte refaz o limite de cada caso a partir do cadastro e das faturas do SISJURI na data da pré-fatura e compara o corte das duas regras; o resultado aparece nos avisos e pendências da etapa (o limite cortado por caso, o saldo não usado em faturas de vários pagadores).",
    outcome: "Resultado",
    open: "Abertas",
    invoiced: "Faturadas",
    checks: "Cadastro migrado",
    termsDiffer: "Desconto do caso diferente na regra migrada",
    groupingDiffers: "Casos da pré-fatura em regras diferentes",
    totals: "Totais das pré-faturas conferidas, por moeda",
    currency: "Moeda",
    legacy: "Sistema anterior",
    ours: "LegalDesk",
    flagged: "A conferir",
    noFlagged: "Nenhuma pré-fatura a conferir.",
    prebill: "Pré-fatura",
    client: "Cliente",
    lines: "Lançamentos diferentes",
    details: "Detalhes",
    hide: "Ocultar",
    matter: "Caso",
    payor: "Pagador",
    gross: "Honorários",
    discounts: "Descontos",
    predicted: "previsto pela regra do SISJURI",
    entry: "Lançamento",
    value: "Valor",
    more: "Mostrar mais",
    "outcome.equal": "Mesmos valores",
    "outcome.out-of-scope": "Fora da conferência",
    "outcome.prebill-payor-cent": "Centavo entre pagadores",
    "outcome.prebill-discount-remainder": "Centavo do desconto distribuído",
    "outcome.prebill-legacy-value-typed": "Honorários digitados na emissão",
    "outcome.prebill-terms-changed": "Desconto padrão mudou depois",
    "outcome.prebill-valuation-explained": "Só valores das horas, já explicados",
    "outcome.prebill-valuation-flagged": "Valores das horas a conferir",
    "outcome.prebill-group-differs": "Total do caso diferente dos lançamentos",
    "outcome.prebill-cap-per-caso": "Limite dividido de outro jeito entre os casos",
    "outcome.prebill-review-edit-not-synced": "Revisão do LegalDesk 12 não sincronizada",
    "outcome.prebill-item-missing": "Lançamento não trazido",
    "outcome.prebill-correction-not-applied": "Parcela sem a correção que a regra calcula",
    "outcome.prebill-correction-missing-month": "Correção com mês sem índice",
    "outcome.prebill-differs": "Valores diferentes",
  },
  en: {
    title: "Prebills",
    intro:
      "Every SISJURI prebill open today, and every one invoiced in the last 12 months, recomputed here on the same entries and terms, and compared per matter, payor and total.",
    capsNote:
      "Prebills with a fee cap: the amount cut or drawn from the carried-over amount is taken from SISJURI itself, and only the arithmetic from there is checked (split among matters, discounts, payors). A separate check rebuilds each matter's cap from SISJURI's setup and invoices as of the prebill's date and compares what the two rules cut; its results show among the step's warnings and issues (a cap applied per matter, a carried-over amount not drawn on multi-payor invoices).",
    outcome: "Outcome",
    open: "Open",
    invoiced: "Invoiced",
    checks: "Migrated setup",
    termsDiffer: "Matter discount differs on the migrated arrangement",
    groupingDiffers: "Prebill's matters on different arrangements",
    totals: "Totals of the prebills checked, per currency",
    currency: "Currency",
    legacy: "Previous system",
    ours: "LegalDesk",
    flagged: "To check",
    noFlagged: "No prebills to check.",
    prebill: "Prebill",
    client: "Client",
    lines: "Differing entries",
    details: "Details",
    hide: "Hide",
    matter: "Matter",
    payor: "Payor",
    gross: "Fees",
    discounts: "Discounts",
    predicted: "predicted by SISJURI's rule",
    entry: "Entry",
    value: "Value",
    more: "Show more",
    "outcome.equal": "Same amounts",
    "outcome.out-of-scope": "Not checked",
    "outcome.prebill-payor-cent": "A cent between payors",
    "outcome.prebill-discount-remainder": "A cent of a spread discount",
    "outcome.prebill-legacy-value-typed": "Fees typed at billing",
    "outcome.prebill-terms-changed": "Standard discount changed since",
    "outcome.prebill-valuation-explained": "Time values only, already explained",
    "outcome.prebill-valuation-flagged": "Time values to check",
    "outcome.prebill-group-differs": "Matter total differs from its entries",
    "outcome.prebill-cap-per-caso": "Fee cap split differently among the matters",
    "outcome.prebill-review-edit-not-synced": "LegalDesk 12 review not synced",
    "outcome.prebill-item-missing": "Entry not brought over",
    "outcome.prebill-correction-not-applied": "Installment without the adjustment the arrangement computes",
    "outcome.prebill-correction-missing-month": "Adjustment with a month without an index",
    "outcome.prebill-differs": "Different amounts",
  },
  es: {
    title: "Prefacturas",
    intro:
      "Cada prefactura de SISJURI abierta hoy, y cada una facturada en los últimos 12 meses, recalculada aquí con los mismos registros y términos, y comparada por asunto, pagador y total.",
    capsNote:
      "Prefacturas con tope: el monto cortado o usado del saldo se toma del propio SISJURI, y solo se controla la cuenta a partir de él (reparto entre asuntos, descuentos, pagadores). Un control aparte rehace el tope de cada asunto desde la configuración y las facturas de SISJURI a la fecha de la prefactura y compara lo que cortan las dos reglas; el resultado aparece en los avisos y pendientes de la etapa (el tope aplicado por asunto, el saldo no usado en facturas de varios pagadores).",
    outcome: "Resultado",
    open: "Abiertas",
    invoiced: "Facturadas",
    checks: "Configuración migrada",
    termsDiffer: "Descuento del asunto distinto en el acuerdo migrado",
    groupingDiffers: "Asuntos de la prefactura en acuerdos distintos",
    totals: "Totales de las prefacturas controladas, por moneda",
    currency: "Moneda",
    legacy: "Sistema anterior",
    ours: "LegalDesk",
    flagged: "A revisar",
    noFlagged: "Ninguna prefactura a revisar.",
    prebill: "Prefactura",
    client: "Cliente",
    lines: "Registros distintos",
    details: "Detalles",
    hide: "Ocultar",
    matter: "Asunto",
    payor: "Pagador",
    gross: "Honorarios",
    discounts: "Descuentos",
    predicted: "previsto por la regla de SISJURI",
    entry: "Registro",
    value: "Valor",
    more: "Mostrar más",
    "outcome.equal": "Mismos montos",
    "outcome.out-of-scope": "Fuera del control",
    "outcome.prebill-payor-cent": "Un centavo entre pagadores",
    "outcome.prebill-discount-remainder": "Un centavo del descuento distribuido",
    "outcome.prebill-legacy-value-typed": "Honorarios digitados al facturar",
    "outcome.prebill-terms-changed": "El descuento estándar cambió después",
    "outcome.prebill-valuation-explained": "Solo valores de las horas, ya explicados",
    "outcome.prebill-valuation-flagged": "Valores de las horas a revisar",
    "outcome.prebill-group-differs": "Total del asunto distinto de sus registros",
    "outcome.prebill-cap-per-caso": "Tope repartido de otra forma entre los asuntos",
    "outcome.prebill-review-edit-not-synced": "Revisión de LegalDesk 12 no sincronizada",
    "outcome.prebill-item-missing": "Registro no traído",
    "outcome.prebill-correction-not-applied": "Cuota sin la actualización que calcula el acuerdo",
    "outcome.prebill-correction-missing-month": "Actualización con un mes sin índice",
    "outcome.prebill-differs": "Montos distintos",
  },
});

/**
 * The Migration Report's "Pré-faturas" section (docs/specs/prebill-emission.md §7.1): outcomes per kind, the migrated-setup checks,
 * totals per currency and the prebills to check, each opening its matters, payors and differing entries. Every reader of the
 * report sees counts and keys; amounts (null from the server otherwise) and the CSV only with `billing.view-amounts`.
 */
export function PrebillParitySection({ runId }: { runId: string }) {
  const { can } = useAccess();
  const amounts = can("billing.view-amounts");
  const { m, count, number, money } = useI18n(messages);
  const [after, setAfter] = useState<number | null>(null);
  const [more, setMore] = useState<Item[]>([]);
  const [open, setOpen] = useState<string | null>(null);
  const summary = useApi<Summary>(`/api/migration/prebill-parity?runId=${runId}`);
  const page = useApi<Summary>(after ? `/api/migration/prebill-parity?runId=${runId}&after=${after}` : null);
  if (summary.status !== "ok") return null;
  const data = summary.data;
  const current = page.status === "ok" && after ? page.data.flagged : [];
  const flagged = [...data.flagged, ...more, ...current];
  const next = page.status === "ok" && after ? page.data.next : data.next;
  const amount = (v: number | null, c: string | null) =>
    v === null ? "–" : c && /^[A-Z]{3}$/.test(c) ? money(v, c) : number(v, 2);
  const label = (o: string) => (m as Record<string, string>)[`outcome.${o}`] ?? o;
  const rows = [...new Set(data.outcomes.map((o) => o.outcome))];
  const countOf = (outcome: string, kind: string) =>
    data.outcomes.filter((o) => o.outcome === outcome && o.kind === kind).reduce((s, o) => s + o.count, 0);

  return (
    <section className="flex flex-col gap-3" aria-labelledby="prebill-parity-heading" data-tour="report-prebills">
      <div className="flex flex-wrap items-center gap-2">
        <h2 id="prebill-parity-heading" className="mr-auto text-lg font-semibold">
          {m.title}
        </h2>
        {amounts && <ExportButton list="prebill-parity" query={`runId=${runId}`} count={null} />}
      </div>
      <p className="text-sm text-muted-foreground">{m.intro}</p>
      <p className="text-sm text-muted-foreground">{m.capsNote}</p>
      <Table>
        <thead>
          <tr>
            <Th>{m.outcome}</Th>
            <Th className="text-right">{m.open}</Th>
            <Th className="text-right">{m.invoiced}</Th>
          </tr>
        </thead>
        <tbody>
          {rows.map((o) => (
            <tr key={o}>
              <Td>{label(o)}</Td>
              <Td className="text-right tabular-nums">{count(countOf(o, "Open"))}</Td>
              <Td className="text-right tabular-nums">{count(countOf(o, "Invoiced"))}</Td>
            </tr>
          ))}
        </tbody>
      </Table>
      <h3 className="text-sm font-semibold">{m.checks}</h3>
      <ul className="text-sm">
        <li>
          {m.termsDiffer}: <span className="tabular-nums">{count(data.checks.termsDiffer)}</span>
        </li>
        <li>
          {m.groupingDiffers}: <span className="tabular-nums">{count(data.checks.groupingDiffers)}</span>
        </li>
      </ul>
      <h3 className="text-sm font-semibold">{m.totals}</h3>
      <Table>
        <thead>
          <tr>
            <Th>{m.currency}</Th>
            <Th />
            <Th className="text-right">{m.legacy}</Th>
            <Th className="text-right">{m.ours}</Th>
          </tr>
        </thead>
        <tbody>
          {data.totals.map((t) => (
            <tr key={`${t.kind}-${t.currency ?? "-"}`}>
              <Td className="font-mono">{t.currency ?? "–"}</Td>
              <Td>{t.kind === "Open" ? m.open : m.invoiced}</Td>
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
              <Th>{m.prebill}</Th>
              <Th>{m.client}</Th>
              <Th className="text-right">{m.legacy}</Th>
              <Th className="text-right">{m.ours}</Th>
              <Th className="text-right">{m.lines}</Th>
              <Th />
            </tr>
          </thead>
          <tbody>
            {flagged.map((i) => (
              <UnitRows
                key={i.id}
                item={i}
                open={open === i.id}
                onToggle={() => setOpen(open === i.id ? null : i.id)}
                label={label}
                amount={amount}
                m={m}
              />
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

type Texts = (typeof messages)["en"];

function UnitRows({
  item,
  open,
  onToggle,
  label,
  amount,
  m,
}: {
  item: Item;
  open: boolean;
  onToggle: () => void;
  label: (o: string) => string;
  amount: (v: number | null, c: string | null) => string;
  m: Texts;
}) {
  return (
    <>
      <tr>
        <Td>{label(item.outcome)}</Td>
        <Td className="font-mono">{item.number}</Td>
        <Td className="font-mono">{item.clientCode}</Td>
        <Td className="text-right tabular-nums">{amount(item.legacyTotal, item.currency)}</Td>
        <Td className="text-right tabular-nums">{amount(item.ourTotal, item.currency)}</Td>
        <Td className="text-right tabular-nums">{item.differingLines}</Td>
        <Td className="print:hidden">
          <Button variant="ghost" size="sm" aria-expanded={open} onClick={onToggle}>
            {open ? m.hide : m.details}
          </Button>
        </Td>
      </tr>
      {open && (
        <tr>
          <Td colSpan={7}>
            <UnitDetail id={item.id} currency={item.currency} label={label} amount={amount} m={m} />
          </Td>
        </tr>
      )}
    </>
  );
}

function UnitDetail({
  id,
  currency,
  label,
  amount,
  m,
}: {
  id: string;
  currency: string | null;
  label: (o: string) => string;
  amount: (v: number | null, c: string | null) => string;
  m: Texts;
}) {
  const detail = useApi<Detail>(`/api/migration/prebill-parity/units/${id}`);
  if (detail.status !== "ok") return null;
  return (
    <div className="flex flex-col gap-2">
      <Table>
        <thead>
          <tr>
            <Th />
            <Th className="text-right">
              {m.legacy} ({m.gross} · {m.discounts})
            </Th>
            <Th className="text-right">
              {m.ours} ({m.gross} · {m.discounts})
            </Th>
          </tr>
        </thead>
        <tbody>
          {detail.data.amounts.map((a) => (
            <tr key={`${a.level}-${a.legacyKey}`}>
              <Td>
                {a.level === "Matter" ? m.matter : m.payor} <span className="font-mono">{a.legacyKey}</span>
                {a.predicted && <span className="text-muted-foreground"> ({m.predicted})</span>}
              </Td>
              <Td className="text-right tabular-nums">
                {amount(a.legacyGross, currency)} · {amount(a.legacyDiscounts, currency)}
              </Td>
              <Td className="text-right tabular-nums">
                {amount(a.ourGross, currency)} · {amount(a.ourDiscounts, currency)}
              </Td>
            </tr>
          ))}
        </tbody>
      </Table>
      {detail.data.lines.length > 0 && (
        <Table>
          <thead>
            <tr>
              <Th>{m.entry}</Th>
              <Th>{m.outcome}</Th>
              <Th className="text-right">
                {m.legacy} ({m.value})
              </Th>
              <Th className="text-right">
                {m.ours} ({m.value})
              </Th>
            </tr>
          </thead>
          <tbody>
            {detail.data.lines.map((l) => (
              <tr key={l.legacyId}>
                <Td className="font-mono">{l.legacyId}</Td>
                <Td>{label(l.outcome)}</Td>
                <Td className="text-right tabular-nums">{amount(l.legacyValue, currency)}</Td>
                <Td className="text-right tabular-nums">{amount(l.ourValue, currency)}</Td>
              </tr>
            ))}
          </tbody>
        </Table>
      )}
    </div>
  );
}
