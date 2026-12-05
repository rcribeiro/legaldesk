import { defineMessages, interpolate } from "../../i18n/locale.ts";

/**
 * The Pre-bills list's bulk *Emitir* on the *Encaminhadas* tab (docs/specs/invoices.md §3.4.5): the dialog with the refusals known
 * before the click, the queued issue, and how it ended (issued and refused, with each refusal's reason and its Pre-bills).
 * Read every text through {@link bulkIssueText}, which takes exactly the values its placeholders name (`bulkIssueParams`), so no
 * `{count}` is ever shown as it is (eyeball test of 2026-12-05).
 */
export const bulkIssueMessages = defineMessages({
  "pt-BR": {
    open: "Emitir…",
    openHelp:
      "Emite as minutas ou as faturas de todas as pré-faturas encaminhadas desta aba, com os filtros escolhidos.",
    noPermission: "Seu perfil não permite emitir minutas nem faturas",
    nothing: "Nenhuma pré-fatura encaminhada com estes filtros",
    title: "Emitir as pré-faturas encaminhadas",
    body: "Escolha o que emitir. Só as pré-faturas encaminhadas para isso e que atendem aos filtros da lista são emitidas, de uma vez, em segundo plano.",
    invoices: "Faturas: {count} pré-fatura(s) encaminhada(s) para faturar",
    drafts: "Minutas: {count} pré-fatura(s) encaminhada(s) para minuta",
    noInvoicePermission: "Seu perfil não permite emitir faturas",
    noDraftPermission: "Seu perfil não permite emitir minutas",
    confirmInvoices: "Emitir as faturas de {count} pré-fatura(s)",
    confirmDrafts: "Emitir as minutas de {count} pré-fatura(s)",
    cancel: "Voltar",
    close: "Fechar",
    checking: "Conferindo o que pode ser emitido…",
    checkFailed: "Não foi possível conferir as pré-faturas antes de emitir; a emissão diz o motivo de cada recusa.",
    willIssue: "{issue} de {total} pré-fatura(s) podem ser emitidas agora.",
    willRefuse:
      "{count} seriam recusadas, pelos motivos abaixo. Resolva antes ou emita as demais; as recusadas continuam encaminhadas.",
    noneWillIssue: "Nenhuma destas pré-faturas pode ser emitida agora: resolva os motivos acima.",
    refusalCount: "{count} pré-fatura(s): {reason}",
    started: "Emissão na fila para {count} pré-fatura(s). Você pode continuar trabalhando; o resultado aparece aqui.",
    running: "Emissão em andamento: {done} de {total} pré-fatura(s) processadas.",
    stalled:
      "A emissão ainda não começou: está na fila há mais de {seconds} segundos e nada foi emitido. O processamento em segundo plano pode estar parado; se continuar assim, avise o suporte.",
    finished: "Emissão concluída: {issued} pré-fatura(s) emitida(s), {refused} recusada(s).",
    finishedAll: "Emissão concluída: {issued} pré-fatura(s) emitida(s).",
    finishedNone: "Nada foi emitido: as {refused} pré-fatura(s) foram recusadas.",
    refusedBy: "Recusadas por motivo (abra a pré-fatura para resolver):",
    more: "e mais {count}",
    prebillNumber: "Pré-fatura {number}",
    countsChanged:
      "As pré-faturas encaminhadas mudaram desde que você abriu a lista. Atualizamos as contagens; confira e emita de novo.",
    tooMany:
      "São muitas pré-faturas de uma vez (no máximo 5.000). Filtre a lista, por exemplo por cliente ou lote, e emita por partes.",
    failed: "Não foi possível iniciar a emissão. Tente de novo.",
    alreadyIssuing:
      "Algumas dessas pré-faturas já estão sendo emitidas por outra emissão. Espere ela terminar e atualize a lista.",
    followLost:
      "Não conseguimos acompanhar a emissão; ela continua em segundo plano. Atualize a lista em alguns minutos para ver o resultado.",
  },
  en: {
    open: "Issue…",
    openHelp: "Issues the draft invoices or invoices of every pre-bill in this tab, with the chosen filters.",
    noPermission: "Your profile doesn't allow issuing draft invoices or invoices",
    nothing: "No pre-bills ready to issue match these filters",
    title: "Issue the pre-bills ready to issue",
    body: "Choose what to issue. Only the pre-bills ready for it that match the list's filters are issued, all at once, in the background.",
    invoices: "Invoices: {count} pre-bill(s) ready to invoice",
    drafts: "Draft invoices: {count} pre-bill(s) ready for draft invoice",
    noInvoicePermission: "Your profile doesn't allow issuing invoices",
    noDraftPermission: "Your profile doesn't allow issuing draft invoices",
    confirmInvoices: "Issue the invoices of {count} pre-bill(s)",
    confirmDrafts: "Issue the draft invoices of {count} pre-bill(s)",
    cancel: "Back",
    close: "Close",
    checking: "Checking what can be issued…",
    checkFailed: "The pre-bills couldn't be checked before issuing; the issue will give the reason for each refusal.",
    willIssue: "{issue} of {total} pre-bill(s) can be issued now.",
    willRefuse:
      "{count} would be refused, for the reasons below. Fix them first or issue the rest; the refused ones stay ready to issue.",
    noneWillIssue: "None of these pre-bills can be issued now: fix the reasons above.",
    refusalCount: "{count} pre-bill(s): {reason}",
    started: "Issue queued for {count} pre-bill(s). You can keep working; the result shows here.",
    running: "Issue in progress: {done} of {total} pre-bill(s) processed.",
    stalled:
      "The issue hasn't started: it has been queued for over {seconds} seconds and nothing was issued. Background processing may be stopped; if it stays like this, contact support.",
    finished: "Issue finished: {issued} pre-bill(s) issued, {refused} refused.",
    finishedAll: "Issue finished: {issued} pre-bill(s) issued.",
    finishedNone: "Nothing was issued: all {refused} pre-bill(s) were refused.",
    refusedBy: "Refused, by reason (open the pre-bill to fix it):",
    more: "and {count} more",
    prebillNumber: "Pre-bill {number}",
    countsChanged:
      "The pre-bills ready to issue changed since you opened the list. We updated the counts; check them and issue again.",
    tooMany:
      "That's too many pre-bills at once (at most 5,000). Filter the list, for example by client or batch, and issue in parts.",
    failed: "The issue couldn't be started. Try again.",
    alreadyIssuing:
      "Some of these pre-bills are already being issued by another issue. Wait for it to finish and refresh the list.",
    followLost:
      "We lost track of the issue; it goes on in the background. Refresh the list in a few minutes to see the result.",
  },
  es: {
    open: "Emitir…",
    openHelp:
      "Emite los borradores o las facturas de todas las prefacturas enviadas de esta pestaña, con los filtros elegidos.",
    noPermission: "Tu perfil no permite emitir borradores ni facturas",
    nothing: "Ninguna prefactura enviada con estos filtros",
    title: "Emitir las prefacturas enviadas",
    body: "Elige qué emitir. Solo se emiten las prefacturas enviadas para eso que cumplen los filtros de la lista, todas de una vez, en segundo plano.",
    invoices: "Facturas: {count} prefactura(s) enviada(s) a facturar",
    drafts: "Borradores: {count} prefactura(s) enviada(s) a borrador",
    noInvoicePermission: "Tu perfil no permite emitir facturas",
    noDraftPermission: "Tu perfil no permite emitir borradores",
    confirmInvoices: "Emitir las facturas de {count} prefactura(s)",
    confirmDrafts: "Emitir los borradores de {count} prefactura(s)",
    cancel: "Volver",
    close: "Cerrar",
    checking: "Revisando qué se puede emitir…",
    checkFailed: "No se pudieron revisar las prefacturas antes de emitir; la emisión dirá el motivo de cada rechazo.",
    willIssue: "{issue} de {total} prefactura(s) se pueden emitir ahora.",
    willRefuse:
      "{count} serían rechazadas, por los motivos de abajo. Resuélvelos antes o emite las demás; las rechazadas siguen enviadas.",
    noneWillIssue: "Ninguna de estas prefacturas se puede emitir ahora: resuelve los motivos de arriba.",
    refusalCount: "{count} prefactura(s): {reason}",
    started: "Emisión en cola para {count} prefactura(s). Puedes seguir trabajando; el resultado aparece aquí.",
    running: "Emisión en curso: {done} de {total} prefactura(s) procesadas.",
    stalled:
      "La emisión todavía no empezó: lleva más de {seconds} segundos en cola y no se emitió nada. El procesamiento en segundo plano puede estar detenido; si sigue así, avisa a soporte.",
    finished: "Emisión terminada: {issued} prefactura(s) emitida(s), {refused} rechazada(s).",
    finishedAll: "Emisión terminada: {issued} prefactura(s) emitida(s).",
    finishedNone: "No se emitió nada: las {refused} prefactura(s) fueron rechazadas.",
    refusedBy: "Rechazadas por motivo (abre la prefactura para resolverlo):",
    more: "y {count} más",
    prebillNumber: "Prefactura {number}",
    countsChanged:
      "Las prefacturas enviadas cambiaron desde que abriste la lista. Actualizamos las cantidades; revísalas y emite de nuevo.",
    tooMany:
      "Son demasiadas prefacturas de una vez (como máximo 5.000). Filtra la lista, por ejemplo por cliente o lote, y emite por partes.",
    failed: "No se pudo iniciar la emisión. Inténtalo de nuevo.",
    alreadyIssuing:
      "Algunas de estas prefacturas ya se están emitiendo en otra emisión. Espera a que termine y actualiza la lista.",
    followLost:
      "Perdimos el seguimiento de la emisión; sigue en segundo plano. Actualiza la lista en unos minutos para ver el resultado.",
  },
});

export type BulkIssueMessages = (typeof bulkIssueMessages)["pt-BR"];

/** The values each text takes: every placeholder of every language, and nothing else (checked by bulk-issue-messages.test.ts). */
export const bulkIssueParams = {
  open: [],
  openHelp: [],
  noPermission: [],
  nothing: [],
  title: [],
  body: [],
  invoices: ["count"],
  drafts: ["count"],
  noInvoicePermission: [],
  noDraftPermission: [],
  confirmInvoices: ["count"],
  confirmDrafts: ["count"],
  cancel: [],
  close: [],
  checking: [],
  checkFailed: [],
  willIssue: ["issue", "total"],
  willRefuse: ["count"],
  noneWillIssue: [],
  refusalCount: ["count", "reason"],
  started: ["count"],
  running: ["done", "total"],
  stalled: ["seconds"],
  finished: ["issued", "refused"],
  finishedAll: ["issued"],
  finishedNone: ["refused"],
  refusedBy: [],
  more: ["count"],
  prebillNumber: ["number"],
  countsChanged: [],
  tooMany: [],
  failed: [],
  alreadyIssuing: [],
  followLost: [],
} as const satisfies Record<keyof BulkIssueMessages, readonly string[]>;

type Params = typeof bulkIssueParams;

/** A bulk issue text with exactly the values its placeholders need (TypeScript refuses a missing or misnamed one). */
export function bulkIssueText<K extends keyof Params>(
  m: BulkIssueMessages,
  key: K,
  ...values: Params[K] extends readonly [] ? [] : [Record<Params[K][number], string>]
): string {
  return interpolate(m[key], (values[0] ?? {}) as Record<string, string>);
}
