import { defineMessages } from "@/i18n/locale";

/** The bell's text for `time-entries.shared` and its name in Preferências › Notificações (kept small: the bell is in the entry bundle). */
export const sharedNotificationMessages = defineMessages({
  "pt-BR": {
    kindLabel: "Lançamentos vinculados a você",
    notify: "{who} vinculou a você um lançamento de horas de {day}.",
    syncLabel: "Alterações que não chegaram a um lançamento vinculado",
    syncNotify: "Sua alteração no lançamento de {day} não chegou ao lançamento de {who}, que ficou como estava.",
  },
  en: {
    kindLabel: "Time entries shared with you",
    notify: "{who} shared a time entry of {day} with you.",
    syncLabel: "Changes that didn't reach a shared entry",
    syncNotify: "Your change to the entry of {day} didn't reach {who}'s entry, which kept its values.",
  },
  es: {
    kindLabel: "Registros de horas compartidos contigo",
    notify: "{who} compartió contigo un registro de horas del {day}.",
    syncLabel: "Cambios que no llegaron a un registro compartido",
    syncNotify: "Tu cambio en el registro del {day} no llegó al registro de {who}, que quedó como estaba.",
  },
});
