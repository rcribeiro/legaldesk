import { defineMessages } from "@/i18n/locale";

/** Invoice settings (docs/specs/invoices.md §3.1, §3.5). */
export const invoiceSettingsMessages = defineMessages({
  "pt-BR": {
    title: "Faturas",
    dueDays: "Vencimento padrão em reais (dias após a emissão)",
    dueDaysForeign: "Vencimento padrão em moeda estrangeira (dias após a emissão)",
    dueDaysHelp:
      "Vale para o pagador sem condição de vencimento própria, da regra ou do cliente: a fatura vence tantos dias corridos depois da emissão, no próximo dia útil.",
    save: "Salvar faturas",
    saved: "Configurações salvas.",
    invalidDays: "Digite um número inteiro de dias, de 0 a 365.",
  },
  en: {
    title: "Invoices",
    dueDays: "Default due date in reais (days after invoice date)",
    dueDaysForeign: "Default due date in a foreign currency (days after invoice date)",
    dueDaysHelp:
      "Applies to a payor with no payment terms of its own, the arrangement's or the client's: the invoice is due this many calendar days after the invoice date, on the next business day.",
    save: "Save invoice settings",
    saved: "Settings saved.",
    invalidDays: "Type a whole number of days, from 0 to 365.",
  },
  es: {
    title: "Facturas",
    dueDays: "Vencimiento estándar en reales (días después de la emisión)",
    dueDaysForeign: "Vencimiento estándar en moneda extranjera (días después de la emisión)",
    dueDaysHelp:
      "Vale para el pagador sin condiciones de pago propias, del acuerdo o del cliente: la factura vence esa cantidad de días corridos después de la emisión, el siguiente día hábil.",
    save: "Guardar facturas",
    saved: "Configuración guardada.",
    invalidDays: "Escribe un número entero de días, de 0 a 365.",
  },
});
