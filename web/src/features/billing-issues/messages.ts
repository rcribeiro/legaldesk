import type { ItemKind } from "@/features/billing-arrangements/api";
import { defineMessages, interpolate } from "@/i18n/locale";

/**
 * Billing Issues (glossary; ADR-0045 §11, docs/specs/billing-arrangements.md §13): pt-BR "Pendências de faturamento", en
 * "Billing issues", es "Pendientes de facturación". Every code of spec §13 has its name, what it means and where to fix it
 * ("Onde corrigir"); the codes Pre-bill emission will raise are here already, so the list, its chips and the Home Dashboard
 * name them the day they appear.
 */
export const BILLING_ISSUE_CODES = [
  "not-covered",
  "arrangement-repaired",
  "child-not-on-parent",
  "missing-rate",
  "missing-professional-period",
  "missing-rate-table",
  "rate-table-currency",
  "missing-exchange-rate",
  "discounts-exceed-amount",
  "arrangement-not-ready",
  "no-billing-office",
  "fixed-fee-incomplete",
  "missing-correction-index",
  "valuation-pending",
  "prebill-not-reconciled",
  "time-not-reviewed",
  "instalment-not-approved",
  "billing-method-not-available",
  "minimum-many-periods",
  "deferred-outside-period",
  "cap-exhausted",
  "cap-consumption-unknown",
  "cap-ledger-mismatch",
  "currency-not-iso",
  "payor-split-mismatch",
] as const;

export type BillingIssueCode = (typeof BILLING_ISSUE_CODES)[number];

export type BillingIssueState = "Open" | "Resolved" | "Dismissed";

export type BillingIssue = {
  id: string;
  code: string;
  state: BillingIssueState;
  itemKind: ItemKind;
  month: string;
  items: number;
  matter: { id: string; code: string; title: string } | null;
  client: { id: string; code: string; name: string } | null;
  arrangement: { id: string; code: string; name: string; active: boolean } | null;
  batchId: string | null;
  openedBy: string;
  openedAt: string;
  closedBy: string | null;
  closedAt: string | null;
  dismissReason: string | null;
};

export type BillingIssuePage = {
  items: BillingIssue[];
  /** Total, counts and codes come with the first page only (no `after`). */
  total: number | null;
  next: string | null;
  pageSize: number;
  counts: { open: number; resolved: number; dismissed: number; all: number } | null;
  codes: { code: string; count: number }[] | null;
};

export type BillingIssueEvent = {
  kind: "Raised" | "Resolved" | "Dismissed" | "Reopened" | "Recurred";
  at: string;
  by: string;
  reason: string | null;
  items: number | null;
};

/** The "Onde corrigir" link of an issue, when its screen exists; null when the code names a screen still to come. */
export function fixLink(issue: Pick<BillingIssue, "code" | "matter" | "arrangement">): string | null {
  switch (issue.code) {
    case "not-covered":
    case "child-not-on-parent":
      return issue.matter ? `/matters/${issue.matter.id}` : null;
    case "arrangement-repaired":
    case "discounts-exceed-amount":
    case "arrangement-not-ready":
    case "no-billing-office":
    case "fixed-fee-incomplete":
    case "instalment-not-approved":
    case "currency-not-iso":
      return issue.arrangement ? `/billing-arrangements/${issue.arrangement.id}` : null;
    case "missing-exchange-rate":
    case "missing-correction-index":
      return "/indicators";
    case "time-not-reviewed":
      return issue.matter ? `/time-entries/matter-review/${issue.matter.id}` : null;
    default:
      return null;
  }
}

export const billingIssueMessages = defineMessages({
  "pt-BR": {
    title: "Pendências de faturamento",
    intro:
      "O que impede o faturamento correto de um caso ou de uma regra de faturamento. Corrija a causa em Onde corrigir: a pendência se resolve sozinha. Se não for para faturar, descarte-a informando o motivo.",
    byType: "Por tipo",
    tabOpen: "Abertas",
    tabResolved: "Resolvidas",
    tabDismissed: "Descartadas",
    tabAll: "Todas",
    issue: "Pendência",
    client: "Cliente",
    matter: "Caso",
    arrangement: "Regra de faturamento",
    itemKind: "Tipo de lançamento",
    month: "Mês",
    items: "Lançamentos",
    openedOn: "Aberta em",
    openedBy: "Aberta por",
    state: "Situação",
    batch: "Lote",
    batchUnavailable: "indisponível",
    whereToFix: "Onde corrigir",
    stateOpen: "Aberta",
    stateResolved: "Resolvida",
    stateDismissed: "Descartada",
    closedInfo: "{state} por {by} em {date}",
    dismissedReason: "Motivo: {reason}",
    system: "verificação automática",
    actionFix: "Corrigir",
    actionRecheck: "Verificar de novo",
    actionDismiss: "Descartar",
    actionReopen: "Reabrir",
    actionHistory: "Histórico",
    noFixScreen: "A tela para corrigir esta pendência ainda não existe; veja Onde corrigir.",
    onlyOpen: "Somente pendências abertas podem ser descartadas.",
    onlyDismissed: "Somente pendências descartadas podem ser reabertas.",
    onlyNotCovered:
      "Só as pendências de lançamentos sem regra são verificadas de novo; as demais, ao reprocessar o lote.",
    notPermittedDismiss: "Seu perfil ativo não pode descartar nem reabrir pendências.",
    dismissTitle: "Descartar a pendência?",
    dismissBody:
      "Ela sai da aba Abertas e fica no histórico com o seu motivo. Se algum lançamento for incluído ou alterado depois, ela é reaberta; se uma regra passar a cobrir o mês, ela é resolvida.",
    reopenTitle: "Reabrir a pendência?",
    reopenBody: "Ela volta para a aba Abertas. Se a causa já tiver sido corrigida, a próxima verificação a resolve.",
    reason: "Motivo",
    reasonHelp: "Por exemplo: Cliente pediu para não faturar este mês.",
    reasonOptional: "Motivo (opcional)",
    confirmDismiss: "Descartar",
    confirmReopen: "Reabrir",
    cancel: "Cancelar",
    close: "Fechar",
    dismissed: "Pendência descartada.",
    reopened: "Pendência reaberta.",
    rechecked: "Verificação concluída: {open} continuam abertas.",
    recheckedResolved: "Verificação concluída: a pendência foi resolvida.",
    changed: "Esta pendência mudou desde que a lista foi carregada. A lista foi atualizada; tente de novo.",
    actionError: "Não foi possível concluir agora. Tente novamente em instantes.",
    historyTitle: "Histórico da pendência",
    historyEmpty: "Sem histórico.",
    "event.Raised": "Aberta",
    "event.Resolved": "Resolvida",
    "event.Dismissed": "Descartada",
    "event.Reopened": "Reaberta",
    "event.Recurred": "Reaberta pela verificação",
    eventItems: "{count} lançamentos",
    emptyTitle: "Nenhuma pendência de faturamento",
    emptyBody: "Tudo o que foi lançado tem uma regra de faturamento. Quando algo impedir o faturamento, aparece aqui.",
    emptyFiltered: "Nenhuma pendência com estes filtros.",
    loadError: "Não foi possível carregar as pendências.",
    newer: "Mais recentes",
    older: "Mais antigas",
    pages: "Páginas",
    clientFilter: "Cliente",
    removeFilter: "Remover filtro {name}",
    "code.not-covered": "Lançamentos sem regra de faturamento",
    "help.not-covered": "{count} lançamentos de {kind} em {month} que nenhuma regra fatura. Não serão faturados.",
    "fix.not-covered": "No caso, cartão Faturamento › Trocar regra…",
    "code.arrangement-repaired": "Regra criada automaticamente",
    "help.arrangement-repaired":
      "O caso estava sem regra de faturamento; o LegalDesk criou a regra própria dele. Revise-a e salve.",
    "fix.arrangement-repaired": "A regra de faturamento",
    "code.child-not-on-parent": "Caso filho fora da regra do caso principal",
    "help.child-not-on-parent":
      "Um caso filho é faturado pelas regras do caso principal, mas este tipo de lançamento não pôde ser movido para a regra do caso principal (por exemplo, porque o mês já está numa pré-fatura). Troque a regra no cartão Faturamento do caso principal ou do caso filho.",
    "fix.child-not-on-parent": "O cartão Faturamento do caso",
    "code.missing-rate": "Categoria sem valor na tabela",
    "help.missing-rate": "Uma categoria de profissional não tem valor na tabela de honorários do caso para o mês.",
    "fix.missing-rate": "Tabela de honorários, mês e categoria",
    "code.missing-professional-period": "Profissional sem período",
    "help.missing-professional-period": "O profissional não tem categoria definida para o mês dos lançamentos.",
    "fix.missing-professional-period": "O cadastro do profissional",
    "code.missing-rate-table": "Caso sem tabela de honorários",
    "help.missing-rate-table": "O caso não tem tabela de honorários para o mês.",
    "fix.missing-rate-table": "Os termos de honorários do caso",
    "code.rate-table-currency": "Tabelas em moedas diferentes",
    "help.rate-table-currency": "As horas do caso usam tabelas de honorários em mais de uma moeda.",
    "fix.rate-table-currency": "Os termos de honorários do caso",
    "code.missing-exchange-rate": "Câmbio não cadastrado",
    "help.missing-exchange-rate": "Falta a taxa de câmbio de uma conversão que a pré-fatura precisa.",
    "fix.missing-exchange-rate": "Cotações de moedas",
    "code.discounts-exceed-amount": "Descontos acima do valor",
    "help.discounts-exceed-amount": "Os descontos da regra são maiores que o valor ao qual se aplicam.",
    "fix.discounts-exceed-amount": "A regra de faturamento, aba Descontos",
    "code.arrangement-not-ready": "Regra incompleta",
    "help.arrangement-not-ready": "A regra de faturamento ainda não está pronta para faturar.",
    "fix.arrangement-not-ready": "A regra de faturamento (os campos que faltam)",
    "code.no-billing-office": "Regra sem escritório faturador",
    "help.no-billing-office":
      "A regra não tem escritório faturador: a pré-fatura não é gerada, porque as faturas são numeradas na série do escritório faturador.",
    "fix.no-billing-office": "A regra de faturamento, campo Escritório faturador",
    "code.fixed-fee-incomplete": "Honorário fixo incompleto",
    "help.fixed-fee-incomplete": "Uma parcela de honorário fixo venceu, mas faltam dados das condições do fixo.",
    "fix.fixed-fee-incomplete": "A regra de faturamento, aba Honorário fixo",
    "code.missing-correction-index": "Índice de correção sem valor",
    "help.missing-correction-index": "O índice de correção não tem valor para um mês necessário.",
    "fix.missing-correction-index": "Os valores do índice",
    "code.valuation-pending": "Valores dos lançamentos em atualização",
    "help.valuation-pending":
      "Uma alteração de valor-hora ainda estava sendo aplicada aos lançamentos deste caso quando a pré-fatura foi gerada; ela não foi gerada com valores antigos.",
    "fix.valuation-pending": "Gerar a pré-fatura de novo em alguns minutos",
    "code.time-not-reviewed": "Horas aguardando revisão por caso",
    "help.time-not-reviewed":
      "O escritório pediu para segurar a pré-fatura até as horas serem revisadas por caso, e este caso ainda tem lançamentos pendentes de revisão.",
    "fix.time-not-reviewed": "Revisão por caso, filtrada pelo caso",
    "code.instalment-not-approved": "Parcela sem aprovação",
    "help.instalment-not-approved":
      "A regra exige aprovar as parcelas antes de faturar, e uma parcela que vence no período ainda não foi aprovada.",
    "fix.instalment-not-approved": "Regra de faturamento, aba Honorário fixo",
    "code.billing-method-not-available": "Forma de cobrança ainda não disponível",
    "help.billing-method-not-available":
      "A geração de pré-faturas atende cobrança por hora (com ou sem limite), honorário fixo parcelado, misto e valor mínimo, sem correção; esta regra usa outra forma.",
    "fix.billing-method-not-available": "Gere a pré-fatura desta regra fora do lote ou descarte a pendência",
    "code.minimum-many-periods": "Muitos períodos de valor mínimo de uma vez",
    "help.minimum-many-periods":
      "Mais de três períodos de valor mínimo terminaram e não foram cobrados, provavelmente porque a referência inicial do fixo está no passado. Nada é cobrado até você confirmar a cobrança de todos ou mudar a referência inicial.",
    "fix.minimum-many-periods": "Regra de faturamento: Cobrar os períodos, ou mude a referência inicial",
    "code.deferred-outside-period": "Lançamento acumulado fora dos períodos de valor mínimo",
    "help.deferred-outside-period":
      "Um lançamento acumulado para esta pré-fatura é de um mês anterior ao primeiro período de valor mínimo (ou de excedente) da regra, e nenhum período pode cobrá-lo. Nada é cobrado até você decidir: mude a referência inicial da regra para incluir o mês, ou tire o acúmulo do lançamento.",
    "fix.deferred-outside-period": "Regra de faturamento: referência inicial; ou o lançamento acumulado",
    "code.cap-exhausted": "Limite do contrato esgotado",
    "help.cap-exhausted":
      "Já foi faturado (ou está em pré-faturas abertas) todo o limite geral desta regra, e o escritório não emite pré-fatura com o limite esgotado. As horas continuam a faturar. Aumente o limite na regra, cancele uma pré-fatura que reservou parte dele, ou ligue em Configurações a emissão com limite esgotado (a pré-fatura sai zerada).",
    "fix.cap-exhausted": "Regra de faturamento, limite geral; ou Configurações › Limites",
    "code.cap-consumption-unknown": "Consumo do limite trazido do sistema anterior a conferir",
    "help.cap-consumption-unknown":
      "O limite geral desta regra veio do sistema anterior, mas o quanto dele já foi faturado lá ainda não foi trazido. Sem isso, a pré-fatura poderia cobrar acima do limite, e a regra não é faturada. A próxima carga do sistema anterior traz esse valor.",
    "fix.cap-consumption-unknown": "Peça a quem cuida da migração para rodar a carga de novo",
    "code.cap-ledger-mismatch": "Saldos do limite não conferem",
    "help.cap-ledger-mismatch":
      "A conferência de toda noite somou os movimentos do limite desta regra e o resultado não bate com o consumido ou com o saldo a faturar que a regra mostra. Nada foi corrigido sozinho, e as pré-faturas seguem usando os valores da regra. Avise o suporte, com o número da regra.",
    "fix.cap-ledger-mismatch": "Fale com o suporte",
    "code.currency-not-iso": "Moeda trazida sem código ISO a confirmar",
    "help.currency-not-iso":
      "A moeda desta regra, ou de uma tabela de honorários que os casos dela usam, veio do sistema anterior sem código ISO 4217, e a carga guardou a moeda padrão do escritório só para não perder o registro. Até alguém confirmar a moeda, a regra não é faturada. Na regra, escolha a moeda ou marque Confirmar moeda e salve; na tabela, use Confirmar moeda.",
    "fix.currency-not-iso": "A moeda da regra ou da tabela de honorários",
    "code.payor-split-mismatch": "Parte de cada pagador não confere",
    "help.payor-split-mismatch":
      "Esta pré-fatura foi gerada antes de a parte de cada pagador passar a ser calculada na hora, e o cálculo não deu exatamente os valores gravados na geração. Nada foi mudado: a pré-fatura continua mostrando os valores gravados. Avise o suporte, com o número da pré-fatura.",
    "fix.payor-split-mismatch": "Fale com o suporte",
    "code.prebill-not-reconciled": "Pré-fatura não conferiu",
    "help.prebill-not-reconciled":
      "Antes de gravar a pré-fatura, a conferência dos totais (lançamentos, casos, descontos e pagadores) não fechou, e nada foi gravado.",
    "fix.prebill-not-reconciled": "Fale com o suporte; depois, reprocesse",
  },
  en: {
    title: "Billing issues",
    intro:
      "What keeps a matter or a billing arrangement from being billed correctly. Fix the cause under Where to fix: the issue resolves on its own. If it isn't to be billed, dismiss it with a reason.",
    byType: "By type",
    tabOpen: "Open",
    tabResolved: "Resolved",
    tabDismissed: "Dismissed",
    tabAll: "All",
    issue: "Issue",
    client: "Client",
    matter: "Matter",
    arrangement: "Billing arrangement",
    itemKind: "Item kind",
    month: "Month",
    items: "Entries",
    openedOn: "Raised on",
    openedBy: "Raised by",
    state: "Status",
    batch: "Batch",
    batchUnavailable: "not available",
    whereToFix: "Where to fix",
    stateOpen: "Open",
    stateResolved: "Resolved",
    stateDismissed: "Dismissed",
    closedInfo: "{state} by {by} on {date}",
    dismissedReason: "Reason: {reason}",
    system: "automatic check",
    actionFix: "Fix",
    actionRecheck: "Check again",
    actionDismiss: "Dismiss",
    actionReopen: "Reopen",
    actionHistory: "History",
    noFixScreen: "The screen to fix this issue doesn't exist yet; see Where to fix.",
    onlyOpen: "Only open issues can be dismissed.",
    onlyDismissed: "Only dismissed issues can be reopened.",
    onlyNotCovered:
      "Only issues about entries with no arrangement are checked again here; the others when the batch is reprocessed.",
    notPermittedDismiss: "Your active profile can't dismiss or reopen issues.",
    dismissTitle: "Dismiss this issue?",
    dismissBody:
      "It leaves the Open tab and stays in the history with your reason. If any entry is added or changed afterwards, it reopens; if an arrangement comes to cover the month, it's resolved.",
    reopenTitle: "Reopen this issue?",
    reopenBody: "It goes back to the Open tab. If the cause has been fixed already, the next check resolves it.",
    reason: "Reason",
    reasonHelp: "For example: The client asked not to be billed this month.",
    reasonOptional: "Reason (optional)",
    confirmDismiss: "Dismiss",
    confirmReopen: "Reopen",
    cancel: "Cancel",
    close: "Close",
    dismissed: "Issue dismissed.",
    reopened: "Issue reopened.",
    rechecked: "Check finished: {open} are still open.",
    recheckedResolved: "Check finished: the issue was resolved.",
    changed: "This issue changed since the list was loaded. The list was refreshed; try again.",
    actionError: "That couldn't be done right now. Try again in a moment.",
    historyTitle: "Issue history",
    historyEmpty: "No history.",
    "event.Raised": "Raised",
    "event.Resolved": "Resolved",
    "event.Dismissed": "Dismissed",
    "event.Reopened": "Reopened",
    "event.Recurred": "Reopened by the check",
    eventItems: "{count} entries",
    emptyTitle: "No billing issues",
    emptyBody:
      "Everything recorded has a billing arrangement. When something keeps work from being billed, it shows up here.",
    emptyFiltered: "No issues match these filters.",
    loadError: "The issues couldn't be loaded.",
    newer: "Newer",
    older: "Older",
    pages: "Pages",
    clientFilter: "Client",
    removeFilter: "Remove filter {name}",
    "code.not-covered": "Entries with no billing arrangement",
    "help.not-covered": "{count} {kind} entries in {month} that no arrangement bills. They won't be billed.",
    "fix.not-covered": "On the matter, Billing card › Change arrangement…",
    "code.arrangement-repaired": "Arrangement created automatically",
    "help.arrangement-repaired":
      "The matter had no billing arrangement; LegalDesk created its own one. Review it and save.",
    "fix.arrangement-repaired": "The billing arrangement",
    "code.child-not-on-parent": "Child matter off the parent's arrangement",
    "help.child-not-on-parent":
      "A child matter is billed by its parent matter's arrangements, but this kind of item couldn't be moved to the parent's arrangement (for example, because the month is already on a pre-bill). Change the arrangement on the Billing card of the parent or the child matter.",
    "fix.child-not-on-parent": "The matter's Billing card",
    "code.missing-rate": "Category with no rate",
    "help.missing-rate": "A timekeeper category has no rate in the matter's rate table for the month.",
    "fix.missing-rate": "Rate table, month and category",
    "code.missing-professional-period": "Timekeeper with no period",
    "help.missing-professional-period": "The timekeeper has no category for the month of the entries.",
    "fix.missing-professional-period": "The timekeeper's record",
    "code.missing-rate-table": "Matter with no rate table",
    "help.missing-rate-table": "The matter has no rate table for the month.",
    "fix.missing-rate-table": "The matter's rate terms",
    "code.rate-table-currency": "Rate tables in different currencies",
    "help.rate-table-currency": "The matter's time uses rate tables in more than one currency.",
    "fix.rate-table-currency": "The matter's rate terms",
    "code.missing-exchange-rate": "Missing exchange rate",
    "help.missing-exchange-rate": "An exchange rate the pre-bill needs is missing.",
    "fix.missing-exchange-rate": "Exchange rates",
    "code.discounts-exceed-amount": "Discounts above the amount",
    "help.discounts-exceed-amount": "The arrangement's discounts are larger than the amount they apply to.",
    "fix.discounts-exceed-amount": "The billing arrangement, Discounts tab",
    "code.arrangement-not-ready": "Incomplete arrangement",
    "help.arrangement-not-ready": "The billing arrangement isn't ready to bill yet.",
    "fix.arrangement-not-ready": "The billing arrangement (the missing fields)",
    "code.no-billing-office": "Arrangement without a billing office",
    "help.no-billing-office":
      "The arrangement has no billing office: no pre-bill is generated, because invoices are numbered in the billing office's series.",
    "fix.no-billing-office": "The billing arrangement, Billing office field",
    "code.fixed-fee-incomplete": "Incomplete flat fee",
    "help.fixed-fee-incomplete": "A flat-fee installment is due, but the flat-fee terms are missing data.",
    "fix.fixed-fee-incomplete": "The billing arrangement, Flat fee tab",
    "code.missing-correction-index": "Missing adjustment index value",
    "help.missing-correction-index": "The adjustment index has no value for a month it needs.",
    "fix.missing-correction-index": "The index's values",
    "code.valuation-pending": "Time entry values still updating",
    "help.valuation-pending":
      "A rate change was still being applied to this matter's time entries when the pre-bill was generated, so it wasn't generated with outdated values.",
    "fix.valuation-pending": "Generate the pre-bill again in a few minutes",
    "code.time-not-reviewed": "Time waiting for matter review",
    "help.time-not-reviewed":
      "The firm holds prebills until time is reviewed by matter, and this matter still has entries waiting for review.",
    "fix.time-not-reviewed": "Matter review, filtered by the matter",
    "code.instalment-not-approved": "Installment not approved",
    "help.instalment-not-approved":
      "The arrangement requires installments to be approved before billing, and one due in the period isn't approved yet.",
    "fix.instalment-not-approved": "Billing arrangement, Flat fee tab",
    "code.billing-method-not-available": "Billing method not available yet",
    "help.billing-method-not-available":
      "Prebill generation handles hourly billing (capped or not), flat fees in installments, mixed fees and minimum fees, without adjustment; this arrangement uses another method.",
    "fix.billing-method-not-available": "Bill this arrangement outside the batch, or dismiss the issue",
    "code.minimum-many-periods": "Many minimum fee periods at once",
    "help.minimum-many-periods":
      "More than three minimum fee periods have ended without being billed, probably because the flat fee's reference start is in the past. Nothing is billed until you confirm billing them all or change the reference start.",
    "fix.minimum-many-periods": "Billing arrangement: Bill the periods, or change the reference start",
    "code.deferred-outside-period": "Held entry outside the minimum fee periods",
    "help.deferred-outside-period":
      "An entry held for this prebill is from a month before the arrangement's first minimum fee (or excess) period, so no period can bill it. Nothing is billed until you decide: move the arrangement's reference start to include that month, or release the hold on the entry.",
    "fix.deferred-outside-period": "Billing arrangement: reference start; or the held entry",
    "code.cap-exhausted": "Fee cap used up",
    "help.cap-exhausted":
      "This arrangement's overall fee cap has been fully billed (or is held by open prebills), and the firm doesn't generate prebills once a cap is used up. The time stays unbilled. Raise the cap on the arrangement, cancel a prebill that holds part of it, or turn on billing at a used-up cap in Settings (the prebill comes out at zero).",
    "fix.cap-exhausted": "Billing arrangement, overall cap; or Settings › Fee caps",
    "code.cap-consumption-unknown": "Fee cap usage from the previous system to check",
    "help.cap-consumption-unknown":
      "This arrangement's overall fee cap came from the previous system, but how much of it was already billed there hasn't been brought over yet. Without it, the prebill could bill above the cap, so the arrangement isn't billed. The next load from the previous system brings that amount.",
    "fix.cap-consumption-unknown": "Ask whoever runs the migration to run the load again",
    "code.cap-ledger-mismatch": "Fee cap amounts don't add up",
    "help.cap-ledger-mismatch":
      "The nightly check added up this arrangement's fee cap movements and the result doesn't match the amount used or the carried-over amount the arrangement shows. Nothing was corrected on its own, and prebills keep using the arrangement's amounts. Tell support, with the arrangement's number.",
    "fix.cap-ledger-mismatch": "Contact support",
    "code.currency-not-iso": "Migrated currency with no ISO code to confirm",
    "help.currency-not-iso":
      "This arrangement's currency, or that of a rate table its matters use, came from the previous system with no ISO 4217 code, and the pre-load kept the firm's default currency only so the record wasn't lost. Until someone confirms the currency, the arrangement isn't billed. On the arrangement, choose the currency or check Confirm currency and save; on the table, use Confirm currency.",
    "fix.currency-not-iso": "The arrangement's or rate table's currency",
    "code.payor-split-mismatch": "Payors' parts don't match",
    "help.payor-split-mismatch":
      "This pre-bill was generated before each payor's part started being computed when shown, and the computation didn't give exactly the amounts stored at generation. Nothing was changed: the pre-bill keeps showing the stored amounts. Tell support, with the pre-bill's number.",
    "fix.payor-split-mismatch": "Contact support",
    "code.prebill-not-reconciled": "Prebill didn't reconcile",
    "help.prebill-not-reconciled":
      "Before saving the prebill, the check of its totals (entries, matters, discounts and payors) didn't add up, so nothing was saved.",
    "fix.prebill-not-reconciled": "Contact support, then reprocess",
  },
  es: {
    title: "Pendientes de facturación",
    intro:
      "Lo que impide facturar correctamente un asunto o un acuerdo de facturación. Corrige la causa en Dónde corregir: el pendiente se resuelve solo. Si no se debe facturar, descártalo indicando el motivo.",
    byType: "Por tipo",
    tabOpen: "Abiertos",
    tabResolved: "Resueltos",
    tabDismissed: "Descartados",
    tabAll: "Todos",
    issue: "Pendiente",
    client: "Cliente",
    matter: "Asunto",
    arrangement: "Acuerdo de facturación",
    itemKind: "Tipo de registro",
    month: "Mes",
    items: "Registros",
    openedOn: "Abierto el",
    openedBy: "Abierto por",
    state: "Estado",
    batch: "Lote",
    batchUnavailable: "no disponible",
    whereToFix: "Dónde corregir",
    stateOpen: "Abierto",
    stateResolved: "Resuelto",
    stateDismissed: "Descartado",
    closedInfo: "{state} por {by} el {date}",
    dismissedReason: "Motivo: {reason}",
    system: "verificación automática",
    actionFix: "Corregir",
    actionRecheck: "Verificar de nuevo",
    actionDismiss: "Descartar",
    actionReopen: "Reabrir",
    actionHistory: "Historial",
    noFixScreen: "La pantalla para corregir este pendiente todavía no existe; mira Dónde corregir.",
    onlyOpen: "Solo se pueden descartar pendientes abiertos.",
    onlyDismissed: "Solo se pueden reabrir pendientes descartados.",
    onlyNotCovered:
      "Aquí solo se verifican de nuevo los pendientes de registros sin acuerdo; los demás, al reprocesar el lote.",
    notPermittedDismiss: "Tu perfil activo no puede descartar ni reabrir pendientes.",
    dismissTitle: "¿Descartar el pendiente?",
    dismissBody:
      "Sale de la pestaña Abiertos y queda en el historial con tu motivo. Si después se agrega o modifica algún registro, se reabre; si un acuerdo pasa a cubrir el mes, se resuelve.",
    reopenTitle: "¿Reabrir el pendiente?",
    reopenBody: "Vuelve a la pestaña Abiertos. Si la causa ya se corrigió, la próxima verificación lo resuelve.",
    reason: "Motivo",
    reasonHelp: "Por ejemplo: El cliente pidió no facturar este mes.",
    reasonOptional: "Motivo (opcional)",
    confirmDismiss: "Descartar",
    confirmReopen: "Reabrir",
    cancel: "Cancelar",
    close: "Cerrar",
    dismissed: "Pendiente descartado.",
    reopened: "Pendiente reabierto.",
    rechecked: "Verificación terminada: {open} siguen abiertos.",
    recheckedResolved: "Verificación terminada: el pendiente se resolvió.",
    changed: "Este pendiente cambió desde que se cargó la lista. La lista se actualizó; inténtalo de nuevo.",
    actionError: "No se pudo completar ahora. Inténtalo de nuevo en unos instantes.",
    historyTitle: "Historial del pendiente",
    historyEmpty: "Sin historial.",
    "event.Raised": "Abierto",
    "event.Resolved": "Resuelto",
    "event.Dismissed": "Descartado",
    "event.Reopened": "Reabierto",
    "event.Recurred": "Reabierto por la verificación",
    eventItems: "{count} registros",
    emptyTitle: "Ningún pendiente de facturación",
    emptyBody: "Todo lo registrado tiene un acuerdo de facturación. Cuando algo impida facturar, aparece aquí.",
    emptyFiltered: "Ningún pendiente con estos filtros.",
    loadError: "No se pudieron cargar los pendientes.",
    newer: "Más recientes",
    older: "Más antiguos",
    pages: "Páginas",
    clientFilter: "Cliente",
    removeFilter: "Quitar filtro {name}",
    "code.not-covered": "Registros sin acuerdo de facturación",
    "help.not-covered": "{count} registros de {kind} en {month} que ningún acuerdo factura. No se facturarán.",
    "fix.not-covered": "En el asunto, tarjeta Facturación › Cambiar acuerdo…",
    "code.arrangement-repaired": "Acuerdo creado automáticamente",
    "help.arrangement-repaired":
      "El asunto no tenía acuerdo de facturación; LegalDesk creó el suyo propio. Revísalo y guárdalo.",
    "fix.arrangement-repaired": "El acuerdo de facturación",
    "code.child-not-on-parent": "Asunto hijo fuera del acuerdo del principal",
    "help.child-not-on-parent":
      "Un asunto hijo se factura con los acuerdos del asunto principal, pero este tipo de registro no se pudo mover al acuerdo del principal (por ejemplo, porque el mes ya está en una prefactura). Cambia el acuerdo en la tarjeta Facturación del asunto principal o del hijo.",
    "fix.child-not-on-parent": "La tarjeta Facturación del asunto",
    "code.missing-rate": "Categoría sin tarifa",
    "help.missing-rate":
      "Una categoría de profesional no tiene tarifa en la tabla de honorarios del asunto para el mes.",
    "fix.missing-rate": "Tabla de honorarios, mes y categoría",
    "code.missing-professional-period": "Profesional sin período",
    "help.missing-professional-period": "El profesional no tiene categoría para el mes de los registros.",
    "fix.missing-professional-period": "El registro del profesional",
    "code.missing-rate-table": "Asunto sin tabla de honorarios",
    "help.missing-rate-table": "El asunto no tiene tabla de honorarios para el mes.",
    "fix.missing-rate-table": "Las condiciones de honorarios del asunto",
    "code.rate-table-currency": "Tablas en monedas distintas",
    "help.rate-table-currency": "Las horas del asunto usan tablas de honorarios en más de una moneda.",
    "fix.rate-table-currency": "Las condiciones de honorarios del asunto",
    "code.missing-exchange-rate": "Falta el tipo de cambio",
    "help.missing-exchange-rate": "Falta un tipo de cambio que la prefactura necesita.",
    "fix.missing-exchange-rate": "Tipos de cambio",
    "code.discounts-exceed-amount": "Descuentos mayores que el monto",
    "help.discounts-exceed-amount": "Los descuentos del acuerdo superan el monto al que se aplican.",
    "fix.discounts-exceed-amount": "El acuerdo de facturación, pestaña Descuentos",
    "code.arrangement-not-ready": "Acuerdo incompleto",
    "help.arrangement-not-ready": "El acuerdo de facturación todavía no está listo para facturar.",
    "fix.arrangement-not-ready": "El acuerdo de facturación (los campos que faltan)",
    "code.no-billing-office": "Acuerdo sin oficina de facturación",
    "help.no-billing-office":
      "El acuerdo no tiene oficina de facturación: no se genera la prefactura, porque las facturas se numeran en la serie de la oficina de facturación.",
    "fix.no-billing-office": "El acuerdo de facturación, campo Oficina de facturación",
    "code.fixed-fee-incomplete": "Honorario fijo incompleto",
    "help.fixed-fee-incomplete": "Venció una cuota de honorario fijo, pero faltan datos de sus condiciones.",
    "fix.fixed-fee-incomplete": "El acuerdo de facturación, pestaña Honorario fijo",
    "code.missing-correction-index": "Índice de reajuste sin valor",
    "help.missing-correction-index": "El índice de ajuste no tiene valor para un mes que se necesita.",
    "fix.missing-correction-index": "Los valores del índice",
    "code.valuation-pending": "Valores de los registros en actualización",
    "help.valuation-pending":
      "Un cambio de tarifa horaria todavía se estaba aplicando a los registros de este asunto cuando se generó la prefactura; no se generó con valores desactualizados.",
    "fix.valuation-pending": "Generar la prefactura de nuevo en unos minutos",
    "code.time-not-reviewed": "Horas esperando revisión por asunto",
    "help.time-not-reviewed":
      "El despacho retiene las prefacturas hasta que las horas se revisen por asunto, y este asunto aún tiene registros pendientes de revisión.",
    "fix.time-not-reviewed": "Revisión por asunto, filtrada por el asunto",
    "code.instalment-not-approved": "Cuota sin aprobar",
    "help.instalment-not-approved":
      "El acuerdo exige aprobar las cuotas antes de facturar, y una cuota que vence en el período aún no se aprobó.",
    "fix.instalment-not-approved": "Acuerdo de facturación, pestaña Honorario fijo",
    "code.billing-method-not-available": "Forma de cobro aún no disponible",
    "help.billing-method-not-available":
      "La generación de prefacturas atiende el cobro por hora (con o sin tope), el honorario fijo en cuotas, el mixto y el valor mínimo, sin ajuste; este acuerdo usa otra forma.",
    "fix.billing-method-not-available": "Factura este acuerdo fuera del lote o descarta la pendiente",
    "code.minimum-many-periods": "Muchos períodos de valor mínimo a la vez",
    "help.minimum-many-periods":
      "Más de tres períodos de valor mínimo terminaron sin cobrarse, probablemente porque la referencia inicial del fijo está en el pasado. No se cobra nada hasta que confirmes el cobro de todos o cambies la referencia inicial.",
    "fix.minimum-many-periods": "Acuerdo de facturación: Cobrar los períodos, o cambia la referencia inicial",
    "code.deferred-outside-period": "Registro diferido fuera de los períodos de valor mínimo",
    "help.deferred-outside-period":
      "Un registro diferido para esta prefactura es de un mes anterior al primer período de valor mínimo (o de excedente) del acuerdo, y ningún período puede cobrarlo. No se cobra nada hasta que decidas: cambia la referencia inicial del acuerdo para incluir ese mes, o quita el diferimiento del registro.",
    "fix.deferred-outside-period": "Acuerdo de facturación: referencia inicial; o el registro diferido",
    "code.cap-exhausted": "Tope del contrato agotado",
    "help.cap-exhausted":
      "Ya se facturó (o está en prefacturas abiertas) todo el tope general de este acuerdo, y el estudio no emite prefacturas con el tope agotado. Las horas siguen por facturar. Aumenta el tope en el acuerdo, anula una prefactura que reservó parte de él o activa en Configuración la emisión con tope agotado (la prefactura sale en cero).",
    "fix.cap-exhausted": "Acuerdo de facturación, tope general; o Configuración › Topes",
    "code.cap-consumption-unknown": "Consumo del tope traído del sistema anterior por revisar",
    "help.cap-consumption-unknown":
      "El tope general de este acuerdo vino del sistema anterior, pero lo que ya se facturó allí todavía no se trajo. Sin eso, la prefactura podría cobrar por encima del tope, y el acuerdo no se factura. La próxima carga del sistema anterior trae ese monto.",
    "fix.cap-consumption-unknown": "Pide a quien se encarga de la migración que vuelva a ejecutar la carga",
    "code.cap-ledger-mismatch": "Los saldos del tope no cuadran",
    "help.cap-ledger-mismatch":
      "La revisión de cada noche sumó los movimientos del tope de este acuerdo y el resultado no coincide con lo consumido o con el saldo a facturar que muestra el acuerdo. No se corrigió nada solo, y las prefacturas siguen usando los montos del acuerdo. Avisa a soporte, con el número del acuerdo.",
    "fix.cap-ledger-mismatch": "Contacta a soporte",
    "code.currency-not-iso": "Moneda migrada sin código ISO por confirmar",
    "help.currency-not-iso":
      "La moneda de este acuerdo, o la de un tarifario que usan sus asuntos, vino del sistema anterior sin código ISO 4217, y la carga guardó la moneda predeterminada del estudio solo para no perder el registro. Hasta que alguien confirme la moneda, el acuerdo no se factura. En el acuerdo, elige la moneda o marca Confirmar moneda y guarda; en el tarifario, usa Confirmar moneda.",
    "fix.currency-not-iso": "La moneda del acuerdo o del tarifario",
    "code.payor-split-mismatch": "La parte de cada pagador no cuadra",
    "help.payor-split-mismatch":
      "Esta prefactura se generó antes de que la parte de cada pagador se calculara al mostrarla, y el cálculo no dio exactamente los importes grabados en la generación. No se cambió nada: la prefactura sigue mostrando los importes grabados. Avisa a soporte, con el número de la prefactura.",
    "fix.payor-split-mismatch": "Contacta a soporte",
    "code.prebill-not-reconciled": "La prefactura no cuadró",
    "help.prebill-not-reconciled":
      "Antes de guardar la prefactura, la revisión de sus totales (registros, asuntos, descuentos y pagadores) no cuadró, y no se guardó nada.",
    "fix.prebill-not-reconciled": "Contacta a soporte y luego reprocesa",
  },
});

type Messages = (typeof billingIssueMessages)["pt-BR"];

const isKnown = (code: string): code is BillingIssueCode => (BILLING_ISSUE_CODES as readonly string[]).includes(code);

/** A code's name, what it means for this issue and where to fix it; an unknown code (a newer server) shows as itself. */
export function describeCode(
  m: Messages,
  code: string,
  detail?: { count: string; kind: string; month: string },
): { label: string; help: string; fix: string } {
  if (!isKnown(code)) return { label: code, help: "", fix: "" };
  const help = m[`help.${code}`];
  return {
    label: m[`code.${code}`],
    help: detail ? interpolate(help, detail) : help,
    fix: m[`fix.${code}`],
  };
}
