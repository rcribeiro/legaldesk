import { defineMessages } from "@/i18n/locale";

/**
 * The billing office of a Pre-bill and its Invoice Numbering Series (docs/specs/invoices.md §3.3, §3.4.5 "Known refusals"): where the
 * header names it, and how the issue actions say an office has no active series for the document, with the way to create one.
 */
export const officeMessages = defineMessages({
  "pt-BR": {
    billingOffice: "Escritório faturador",
    billingOfficeHelp:
      "O escritório de onde saem as minutas e as faturas desta pré-fatura: cada documento é numerado na série desse escritório. Um pagador com escritório faturador próprio é numerado na série do escritório dele.",
    "document.Draft": "minutas",
    "document.Invoice": "faturas",
    noSeries: "O escritório {office} não tem série ativa de {document}.",
    noSeriesIssue: "Não dá para emitir: o escritório {office} não tem série ativa de {document}.",
    createSeries: "Criar a série deste escritório",
    createSeriesHelp:
      "Abre Administração › Séries de faturas já filtrada por este escritório, com a nova série preenchida.",
    askAdmin: "Peça a quem administra Administração › Séries de faturas para criá-la.",
    office: "Escritório",
  },
  en: {
    billingOffice: "Billing office",
    billingOfficeHelp:
      "The office this pre-bill's draft invoices and invoices are issued from: each document is numbered in that office's series. A payor with its own billing office is numbered in that office's series.",
    "document.Draft": "draft invoices",
    "document.Invoice": "invoices",
    noSeries: "The {office} office has no active {document} series.",
    noSeriesIssue: "Can't issue: the {office} office has no active {document} series.",
    createSeries: "Create this office's series",
    createSeriesHelp:
      "Opens Administration › Invoice number series filtered by this office, with the new series filled in.",
    askAdmin: "Ask whoever manages Administration › Invoice number series to create it.",
    office: "Office",
  },
  es: {
    billingOffice: "Oficina de facturación",
    billingOfficeHelp:
      "La oficina desde la que se emiten los borradores y las facturas de esta prefactura: cada documento se numera en la serie de esa oficina. Un pagador con oficina de facturación propia se numera en la serie de su oficina.",
    "document.Draft": "borradores",
    "document.Invoice": "facturas",
    noSeries: "La oficina {office} no tiene serie activa de {document}.",
    noSeriesIssue: "No se puede emitir: la oficina {office} no tiene serie activa de {document}.",
    createSeries: "Crear la serie de esta oficina",
    createSeriesHelp:
      "Abre Administración › Series de facturas filtrada por esta oficina, con la nueva serie completada.",
    askAdmin: "Pide a quien administra Administración › Series de facturas que la cree.",
    office: "Oficina",
  },
});
