import { defineMessages } from "@/i18n/locale";

/** The Pre-bills list's bulk *Emitir* on the *Encaminhadas* tab (docs/specs/invoices.md §3.4.5). */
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
    started: "Emissão iniciada para {count} pré-fatura(s). Você pode continuar trabalhando; o resultado aparece aqui.",
    finished:
      "Emissão concluída: {issued} pré-fatura(s) emitida(s), {refused} recusada(s). Abra a pré-fatura recusada para ver o motivo.",
    finishedAll: "Emissão concluída: {issued} pré-fatura(s) emitida(s).",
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
    started: "Issue started for {count} pre-bill(s). You can keep working; the result shows here.",
    finished: "Issue finished: {issued} pre-bill(s) issued, {refused} refused. Open a refused pre-bill to see why.",
    finishedAll: "Issue finished: {issued} pre-bill(s) issued.",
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
    started: "Emisión iniciada para {count} prefactura(s). Puedes seguir trabajando; el resultado aparece aquí.",
    finished:
      "Emisión terminada: {issued} prefactura(s) emitida(s), {refused} rechazada(s). Abre una prefactura rechazada para ver el motivo.",
    finishedAll: "Emisión terminada: {issued} prefactura(s) emitida(s).",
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
