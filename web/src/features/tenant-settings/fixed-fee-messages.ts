import { defineMessages } from "@/i18n/locale";

/** Flat-fee billing settings (ADR-0055). Wording per docs/terminology.md: Parcela / Installment / Cuota. */
export const fixedFeeSettingsMessages = defineMessages({
  "pt-BR": {
    title: "Honorário fixo",
    leadDays: "Antecedência das parcelas em reais (dias)",
    leadDaysForeign: "Antecedência das parcelas em moeda estrangeira (dias)",
    leadDaysHelp:
      "Uma parcela entra na pré-fatura quando vence até tantos dias depois da data final do período faturado. Com 10 dias, uma parcela que vence em 05/12 entra no faturamento de novembro. Um cliente pode ter antecedência própria, na ficha do cliente.",
    consumesTime: "Lançamentos do período da parcela vão com ela",
    consumesTimeHelp:
      'Numa regra de honorário fixo, os lançamentos faturáveis do período de referência de uma parcela faturada aparecem com ela, a 0,00 ("Incluído no honorário fixo"), e ficam faturados. Desmarcado, ficam pendentes de faturamento.',
    save: "Salvar honorário fixo",
    saved: "Configurações salvas.",
    invalidDays: "Digite um número inteiro de dias, de 0 a 365.",
  },
  en: {
    title: "Flat fee",
    leadDays: "Installment lead time in reais (days)",
    leadDaysForeign: "Installment lead time in a foreign currency (days)",
    leadDaysHelp:
      "An installment goes on the prebill when it is due up to this many days after the end of the period billed. With 10 days, an installment due on 12/05 is billed with November. A client can have its own lead time, on the client's page.",
    consumesTime: "Time entries of the installment's period are billed with it",
    consumesTimeHelp:
      'On a flat-fee arrangement, the billable time entries dated in a billed installment\'s reference period are listed with it at 0.00 ("Included in the flat fee") and become billed. Unticked, they stay unbilled.',
    save: "Save flat fee settings",
    saved: "Settings saved.",
    invalidDays: "Type a whole number of days, from 0 to 365.",
  },
  es: {
    title: "Honorario fijo",
    leadDays: "Anticipación de las cuotas en reales (días)",
    leadDaysForeign: "Anticipación de las cuotas en moneda extranjera (días)",
    leadDaysHelp:
      "Una cuota entra en la prefactura cuando vence hasta tantos días después del fin del período facturado. Con 10 días, una cuota que vence el 05/12 se factura con noviembre. Un cliente puede tener anticipación propia, en la ficha del cliente.",
    consumesTime: "Los registros del período de la cuota van con ella",
    consumesTimeHelp:
      'En un acuerdo de honorario fijo, los registros facturables del período de referencia de una cuota facturada aparecen con ella a 0,00 ("Incluido en el honorario fijo") y quedan facturados. Desmarcado, quedan pendientes de facturación.',
    save: "Guardar honorario fijo",
    saved: "Configuración guardada.",
    invalidDays: "Escribe un número entero de días, de 0 a 365.",
  },
});
