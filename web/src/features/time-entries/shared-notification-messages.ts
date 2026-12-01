import { defineMessages } from "@/i18n/locale";

/** The bell's text for `time-entries.shared` and its name in Preferências › Notificações (kept small: the bell is in the entry bundle). */
export const sharedNotificationMessages = defineMessages({
  "pt-BR": {
    kindLabel: "Lançamentos vinculados a você",
    notify: "{who} vinculou a você um lançamento de horas de {day}.",
  },
  en: {
    kindLabel: "Time entries shared with you",
    notify: "{who} shared a time entry of {day} with you.",
  },
  es: {
    kindLabel: "Registros de horas compartidos contigo",
    notify: "{who} compartió contigo un registro de horas del {day}.",
  },
});
