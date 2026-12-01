/**
 * The billing-clerk and administration Widgets (docs/specs/home-dashboard.md §4): "Horas não faturadas", "Pendências de
 * cadastro" and "Situação da migração". Registered with the Widget registry; imported once by the board. Wording:
 * docs/terminology.md (Unbilled = "Não faturado" / "Unbilled" / "No facturado"; Data Issue = "Pendência de cadastro" /
 * "Data issue" / "Pendiente de registro"; Readiness Scan = "Varredura de prontidão"; Pre-load = "Pré-carga").
 */
import { type BarData } from "@/components/charts/chart-data";
import { defineMessages, interpolate, type Locale } from "@/i18n/locale";

import { billingIssueMessages, describeCode } from "@/features/billing-issues/messages";
import { dataIssueMessages, describeIssue, entityLabel, issueKey } from "@/features/data-issues/messages";

import { KpiAndBars, MigrationStatus, type MigrationRun } from "./admin-widget-views";
import { registerWidgets } from "./widget-registry";

const admin = defineMessages({
  "pt-BR": {
    unbilledTitle: "Horas não faturadas",
    unbilledDescription:
      "As horas faturáveis de todos os profissionais que ainda não foram faturadas nem entraram numa pré-fatura, por cliente. Só horas: o valor depende das tabelas de honorários.",
    unbilledCaption: "em {count} casos",
    unbilledHeader: "Cliente",
    unbilledCount: "{count} casos",
    unbilledNone: "Nenhuma hora faturável à espera de faturamento.",
    issuesTitle: "Pendências de cadastro",
    issuesDescription: "As pendências de cadastro em aberto, por tipo. Clique num tipo para ver os registros.",
    issuesCaption: "pendências em aberto",
    issuesHeader: "Tipo",
    issuesCount: "{count} tipos",
    issuesNone: "Nenhuma pendência de cadastro em aberto.",
    billingIssuesTitle: "Pendências de faturamento",
    billingIssuesDescription:
      "O que impede o faturamento correto, por tipo: lançamentos sem regra de faturamento e, com a emissão de pré-faturas, o que impedir cada regra. Clique num tipo para ver a lista.",
    billingIssuesCaption: "pendências abertas",
    billingIssuesNone: "Nenhuma pendência de faturamento aberta.",
    migrationTitle: "Situação da migração",
    migrationDescription:
      "A última varredura de prontidão e a última pré-carga: quando rodaram, quantos registros foram migrados, quantos ficaram para trás e se o relatório foi aceito.",
    migrationNone: "Nenhuma varredura ou pré-carga foi executada ainda. A equipe de migração as executa.",
    migrationOpen: "Abrir o relatório",
    "kind:readiness-scan": "Varredura de prontidão",
    "kind:pre-load": "Pré-carga",
    "kind:delta": "Delta",
    "status:accepted": "Aceita",
    "status:ready-for-acceptance": "Pronta para aceite",
    "status:ready": "Sem problemas",
    "status:problems": "Com problemas",
    "status:newer-run": "Substituída por uma execução mais recente",
    "status:run-in-progress": "Execução mais recente em andamento",
    migrated: "{count} migrados",
    leftBehind: "{count} ficaram para trás",
    warnings: "{count} avisos",
    acceptedBy: "Aceita por {name} em {date}",
  },
  en: {
    unbilledTitle: "Unbilled time",
    unbilledDescription:
      "Every timekeeper's billable time that hasn't been billed or put on a pre-bill yet, by client. Hours only: the value depends on the rates.",
    unbilledCaption: "on {count} matters",
    unbilledHeader: "Client",
    unbilledCount: "{count} matters",
    unbilledNone: "No billable time waiting to be billed.",
    issuesTitle: "Data issues",
    issuesDescription: "Open data issues by type. Click a type to see its records.",
    issuesCaption: "open data issues",
    issuesHeader: "Type",
    issuesCount: "{count} types",
    issuesNone: "No open data issues.",
    billingIssuesTitle: "Billing issues",
    billingIssuesDescription:
      "What keeps work from being billed correctly, by type: entries with no billing arrangement and, once pre-bills are generated, what stops each arrangement. Click a type to see the list.",
    billingIssuesCaption: "open billing issues",
    billingIssuesNone: "No open billing issues.",
    migrationTitle: "Migration status",
    migrationDescription:
      "The latest readiness scan and the latest pre-load: when they ran, how many records were migrated, how many were left behind, and whether the report was accepted.",
    migrationNone: "No readiness scan or pre-load has run yet. The migration team runs them.",
    migrationOpen: "Open the report",
    "kind:readiness-scan": "Readiness scan",
    "kind:pre-load": "Pre-load",
    "kind:delta": "Delta",
    "status:accepted": "Accepted",
    "status:ready-for-acceptance": "Ready for acceptance",
    "status:ready": "No problems",
    "status:problems": "Has problems",
    "status:newer-run": "Replaced by a newer run",
    "status:run-in-progress": "A newer run is in progress",
    migrated: "{count} migrated",
    leftBehind: "{count} left behind",
    warnings: "{count} warnings",
    acceptedBy: "Accepted by {name} on {date}",
  },
  es: {
    unbilledTitle: "Horas no facturadas",
    unbilledDescription:
      "Las horas facturables de todos los profesionales que aún no se facturaron ni entraron en una prefactura, por cliente. Solo horas: el valor depende de las tarifas.",
    unbilledCaption: "en {count} asuntos",
    unbilledHeader: "Cliente",
    unbilledCount: "{count} asuntos",
    unbilledNone: "Ninguna hora facturable a la espera de facturación.",
    issuesTitle: "Pendientes de registro",
    issuesDescription: "Los pendientes de registro abiertos, por tipo. Haz clic en un tipo para ver los registros.",
    issuesCaption: "pendientes abiertos",
    issuesHeader: "Tipo",
    issuesCount: "{count} tipos",
    issuesNone: "Ningún pendiente de registro abierto.",
    billingIssuesTitle: "Pendientes de facturación",
    billingIssuesDescription:
      "Lo que impide facturar correctamente, por tipo: registros sin acuerdo de facturación y, con la emisión de prefacturas, lo que impida cada acuerdo. Haz clic en un tipo para ver la lista.",
    billingIssuesCaption: "pendientes abiertos",
    billingIssuesNone: "Ningún pendiente de facturación abierto.",
    migrationTitle: "Estado de la migración",
    migrationDescription:
      "El último análisis de preparación y la última precarga: cuándo se ejecutaron, cuántos registros se migraron, cuántos quedaron pendientes y si se aceptó el informe.",
    migrationNone: "Aún no se ejecutó ningún análisis de preparación ni precarga. Los ejecuta el equipo de migración.",
    migrationOpen: "Abrir el informe",
    "kind:readiness-scan": "Análisis de preparación",
    "kind:pre-load": "Precarga",
    "kind:delta": "Delta",
    "status:accepted": "Aceptada",
    "status:ready-for-acceptance": "Lista para aceptar",
    "status:ready": "Sin problemas",
    "status:problems": "Con problemas",
    "status:newer-run": "Reemplazada por una ejecución más reciente",
    "status:run-in-progress": "Hay una ejecución más reciente en curso",
    migrated: "{count} migrados",
    leftBehind: "{count} quedaron pendientes",
    warnings: "{count} avisos",
    acceptedBy: "Aceptada por {name} el {date}",
  },
});

type AdminMessages = (typeof admin)["pt-BR"];

const both = <K extends keyof AdminMessages>(key: K) => ({
  "pt-BR": admin["pt-BR"][key],
  en: admin.en[key],
  es: admin.es[key],
});

/**
 * The server's bars are per record type and wording (codes that share one, like the "truncated-*" codes, are already one bar
 * with one link); the browser names them as the Data Issues screen does, and joins any that still share a wording.
 */
function issueBars(data: BarData, locale: Locale): BarData {
  const m = dataIssueMessages[locale];
  const joined = new Map<string, BarData["categories"][number]>();
  for (const c of data.categories) {
    if (c.key === "__others__") {
      joined.set(c.key, c);
      continue;
    }
    const [entity = "", code = ""] = c.key.split(":");
    const key = `${entity}:${issueKey(code)}`;
    const label = `${entityLabel(m, entity)} · ${describeIssue(m, code).label}`;
    const seen = joined.get(key);
    joined.set(key, seen ? { ...seen, value: seen.value + c.value } : { ...c, key, label });
  }
  return { ...data, categories: [...joined.values()] };
}

registerWidgets({
  "time.unbilled": {
    title: both("unbilledTitle"),
    description: both("unbilledDescription"),
    hasTable: true,
    render: (args) => {
      const m = admin[args.locale];
      const data = args.data as BarData;
      return (
        <KpiAndBars
          args={args}
          caption={interpolate(m.unbilledCaption, { count: args.count(data.count ?? 0) })}
          header={m.unbilledHeader}
          countLabel={(n) => interpolate(m.unbilledCount, { count: args.count(n) })}
        />
      );
    },
    empty: ({ data, locale }) => ((data as BarData).total === 0 ? { message: admin[locale].unbilledNone } : null),
  },
  "admin.data-issues": {
    title: both("issuesTitle"),
    description: both("issuesDescription"),
    hasTable: true,
    render: (args) => {
      const m = admin[args.locale];
      return (
        <KpiAndBars
          args={{ ...args, data: issueBars(args.data as BarData, args.locale) }}
          caption={m.issuesCaption}
          header={m.issuesHeader}
          countLabel={(n) => interpolate(m.issuesCount, { count: args.count(n) })}
        />
      );
    },
    empty: ({ data, locale }) => ((data as BarData).total === 0 ? { message: admin[locale].issuesNone } : null),
  },
  "billing.billing-issues": {
    title: both("billingIssuesTitle"),
    description: both("billingIssuesDescription"),
    hasTable: true,
    render: (args) => {
      const m = admin[args.locale];
      const names = billingIssueMessages[args.locale];
      const data = args.data as BarData;
      return (
        <KpiAndBars
          args={{
            ...args,
            data: {
              ...data,
              categories: data.categories.map((c) =>
                c.key === "__others__" ? c : { ...c, label: describeCode(names, c.key).label },
              ),
            },
          }}
          caption={m.billingIssuesCaption}
          header={m.issuesHeader}
          countLabel={(n) => interpolate(m.issuesCount, { count: args.count(n) })}
        />
      );
    },
    empty: ({ data, locale }) => ((data as BarData).total === 0 ? { message: admin[locale].billingIssuesNone } : null),
  },
  "admin.migration-status": {
    title: both("migrationTitle"),
    description: both("migrationDescription"),
    hasTable: false,
    render: ({ data, locale, count }) => (
      <MigrationStatus
        runs={(data as { runs: MigrationRun[] }).runs}
        locale={locale}
        count={count}
        messages={admin[locale]}
      />
    ),
    empty: ({ data, locale }) =>
      (data as { runs: MigrationRun[] }).runs.length === 0
        ? {
            message: admin[locale].migrationNone,
            action: { label: admin[locale].migrationOpen, to: "/migration-report" },
          }
        : null,
  },
});
