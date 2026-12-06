import { defineMessages } from "@/i18n/locale";

/**
 * Why a reissue or a cancel of Invoices was refused (docs/specs/invoices.md §3.7.5): one text per code the API answers with, in pt-BR,
 * en and es. `InvoiceCancelMessagesTests` checks every code of `InvoiceCancelService.Codes` is here in each language.
 */
export const cancelMessages = defineMessages({
  "pt-BR": {
    "problem.payor-removed":
      "O pagador não está mais na regra de faturamento. Use Cancelar e liberar lançamentos e gere uma nova pré-fatura.",
    "problem.payor-person-changed":
      "O pagador agora é outra pessoa. Use Cancelar e liberar lançamentos e gere uma nova pré-fatura.",
    "problem.payor-without-address": "O pagador não tem endereço. Cadastre um e tente de novo.",
    "problem.due-date-before-issue": "O vencimento não pode ser antes da emissão (hoje).",
    "problem.carried-balance-used":
      "Pré-faturas posteriores já usaram o saldo que esta deixou para a próxima (pré-faturas {prebills}). Cancele-as antes.",
    "problem.items-still-marking":
      "Os lançamentos da pré-fatura ainda estão sendo atualizados. Tente em alguns minutos.",
    "problem.invalid-state": "A fatura ou a pré-fatura mudou de situação. Recarregue a página.",
    "problem.busy": "Outra pessoa está salvando esta pré-fatura. Tente de novo.",
    "problem.stale": "A fatura mudou desde que você abriu a página. Recarregue e tente de novo.",
    "problem.clock-ahead": "O relógio do servidor está adiantado; a fatura não foi reemitida. Avise o suporte.",
    "problem.issue-date-changed": "A data de emissão mudou durante a reemissão. Tente de novo.",
    "problem.no-series": "O escritório de faturamento não tem série de faturas ativa.",
    "problem.invoice-exists": "Este pagador já tem uma fatura emitida para esta pré-fatura.",
    "problem.other": "A ação não foi concluída ({code}).",
    "problem.invoice-has-receipts": "A fatura tem recebimentos registrados e não pode ser cancelada.",
    "problem.invoice-has-service-tax-invoice": "A fatura tem uma NFS-e válida. Cancele a NFS-e antes.",
    andMore: "e mais {n}",
    "problem.carried-balance-used.unnamed":
      "O saldo que esta pré-fatura deixou para a próxima já foi usado por faturas emitidas. Cancele-as antes.",
  },
  en: {
    "problem.payor-removed":
      "The payor is no longer on the billing arrangement. Use Cancel and release entries, then generate a new pre-bill.",
    "problem.payor-person-changed":
      "The payor is now another person. Use Cancel and release entries, then generate a new pre-bill.",
    "problem.payor-without-address": "The payor has no address. Add one and try again.",
    "problem.due-date-before-issue": "The due date can't be before the invoice date (today).",
    "problem.carried-balance-used":
      "Later pre-bills already used the balance this one carried forward (pre-bills {prebills}). Cancel them first.",
    "problem.items-still-marking": "The pre-bill's entries are still being updated. Try again in a few minutes.",
    "problem.invalid-state": "The invoice or the pre-bill changed status. Reload the page.",
    "problem.busy": "Someone else is saving this pre-bill. Try again.",
    "problem.stale": "The invoice changed since you opened the page. Reload and try again.",
    "problem.clock-ahead": "The server's clock is ahead; the invoice was not reissued. Contact support.",
    "problem.issue-date-changed": "The invoice date changed while reissuing. Try again.",
    "problem.no-series": "The billing office has no active invoice series.",
    "problem.invoice-exists": "This payor already has an issued invoice for this pre-bill.",
    "problem.other": "The action was not completed ({code}).",
    "problem.invoice-has-receipts": "The invoice has payments recorded and can't be canceled.",
    "problem.invoice-has-service-tax-invoice": "The invoice has a valid service tax invoice (NFS-e). Cancel it first.",
    andMore: "and {n} more",
    "problem.carried-balance-used.unnamed":
      "Issued invoices already used the balance this pre-bill carried forward. Cancel them first.",
  },
  es: {
    "problem.payor-removed":
      "El pagador ya no está en la regla de facturación. Usa Anular y liberar registros y genera una nueva prefactura.",
    "problem.payor-person-changed":
      "El pagador ahora es otra persona. Usa Anular y liberar registros y genera una nueva prefactura.",
    "problem.payor-without-address": "El pagador no tiene dirección. Regístrala e inténtalo de nuevo.",
    "problem.due-date-before-issue": "El vencimiento no puede ser anterior a la emisión (hoy).",
    "problem.carried-balance-used":
      "Prefacturas posteriores ya usaron el saldo que esta dejó para la siguiente (prefacturas {prebills}). Anúlalas antes.",
    "problem.items-still-marking":
      "Los registros de la prefactura aún se están actualizando. Inténtalo en unos minutos.",
    "problem.invalid-state": "La factura o la prefactura cambió de situación. Recarga la página.",
    "problem.busy": "Otra persona está guardando esta prefactura. Inténtalo de nuevo.",
    "problem.stale": "La factura cambió desde que abriste la página. Recarga e inténtalo de nuevo.",
    "problem.clock-ahead": "El reloj del servidor está adelantado; la factura no se reemitió. Avisa a soporte.",
    "problem.issue-date-changed": "La fecha de emisión cambió durante la reemisión. Inténtalo de nuevo.",
    "problem.no-series": "La oficina de facturación no tiene una serie de facturas activa.",
    "problem.invoice-exists": "Este pagador ya tiene una factura emitida para esta prefactura.",
    "problem.other": "La acción no se completó ({code}).",
    "problem.invoice-has-receipts": "La factura tiene cobros registrados y no se puede anular.",
    "problem.invoice-has-service-tax-invoice": "La factura tiene una NFS-e válida. Anúlala antes.",
    andMore: "y {n} más",
    "problem.carried-balance-used.unnamed":
      "Facturas emitidas ya usaron el saldo que esta prefactura dejó para la siguiente. Anúlalas antes.",
  },
});
