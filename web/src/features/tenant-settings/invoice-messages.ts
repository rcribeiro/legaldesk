import { defineMessages } from "@/i18n/locale";

/** Invoice settings (docs/specs/invoices.md §3.1, §3.5). */
export const invoiceSettingsMessages = defineMessages({
  "pt-BR": {
    title: "Faturas",
    dueDays: "Vencimento padrão em reais (dias após a emissão)",
    dueDaysForeign: "Vencimento padrão em moeda estrangeira (dias após a emissão)",
    dueDaysHelp:
      "Vale para o pagador sem condição de vencimento própria, da regra ou do cliente: a fatura vence tantos dias corridos depois da emissão, no próximo dia útil.",
    moveToBusinessDay: "Levar o vencimento que cair em fim de semana ou feriado para o próximo dia útil",
    moveToBusinessDayHelp:
      "Vale para o vencimento achado por um dia do mês ou dia da semana da condição de vencimento: se cair em sábado, domingo ou feriado do escritório faturador, passa para o próximo dia útil. Desmarcado, ele fica na data achada, como no SISJURI.",
    rateAge: "Avisar ao emitir quando a cotação tiver mais de (dias)",
    rateAgeHelp:
      "A janela de emissão de minutas avisa quando uma cotação congelada na pré-fatura é mais antiga que isso. 0 desliga o aviso; a emissão nunca é bloqueada por ele.",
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
    moveToBusinessDay: "Move a due date that falls on a weekend or holiday to the next business day",
    moveToBusinessDayHelp:
      "Applies to a due date found by a day of the month or a weekday of the payment terms: if it falls on a Saturday, Sunday or holiday of the billing office, it moves to the next business day. Unchecked, it stays on the date found, as in the previous system.",
    rateAge: "Warn at issue when an exchange rate is older than (days)",
    rateAgeHelp:
      "The issue dialog warns when a rate frozen on the pre-bill is older than this. 0 turns the warning off; it never blocks the issue.",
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
    moveToBusinessDay: "Pasar el vencimiento que cae en fin de semana o feriado al siguiente día hábil",
    moveToBusinessDayHelp:
      "Vale para el vencimiento hallado por un día del mes o día de la semana de las condiciones de pago: si cae en sábado, domingo o feriado de la oficina de facturación, pasa al siguiente día hábil. Desmarcado, queda en la fecha hallada, como en el sistema anterior.",
    rateAge: "Avisar al emitir cuando el tipo de cambio tenga más de (días)",
    rateAgeHelp:
      "La ventana de emisión de borradores avisa cuando un tipo de cambio congelado en la prefactura es más antiguo. 0 apaga el aviso; nunca bloquea la emisión.",
    save: "Guardar facturas",
    saved: "Configuración guardada.",
    invalidDays: "Escribe un número entero de días, de 0 a 365.",
  },
});
