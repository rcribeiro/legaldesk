import { defineMessages } from "@/i18n/locale";

/** The bell's text for `calendar.holidays` (the yearly reminder, ADR-0054 §11) and its name in Preferências › Notificações. */
export const holidayNotificationMessages = defineMessages({
  "pt-BR": {
    kindLabel: "Feriados do próximo ano",
    notifyMissing: "Os feriados de {year} ainda não estão cadastrados. Importe-os em Feriados do escritório.",
    notifyAdded:
      "Os {added} feriados nacionais de {year} foram incluídos. Inclua os estaduais, municipais e do escritório.",
  },
  en: {
    kindLabel: "Next year's holidays",
    notifyMissing: "The holidays of {year} aren't in yet. Import them under Firm holidays.",
    notifyAdded: "The {added} national holidays of {year} were added. Add the state, municipal and firm ones.",
  },
  es: {
    kindLabel: "Feriados del próximo año",
    notifyMissing: "Los feriados de {year} todavía no están registrados. Impórtalos en Feriados del estudio.",
    notifyAdded:
      "Se agregaron los {added} feriados nacionales de {year}. Agrega los estatales, municipales y del estudio.",
  },
});
