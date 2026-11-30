import { defineMessages } from "@/i18n/locale";

/** The bell's text for `time-entries.rejected` and its name in Preferências › Notificações. */
export const approvalNotificationMessages = defineMessages({
  "pt-BR": {
    kindLabel: "Lançamentos de horas recusados",
    notifyOne: "Um lançamento de horas seu foi recusado. Corrija-o até {date}.",
    notifyMany: "{count} lançamentos de horas seus foram recusados. Corrija-os até {date}.",
  },
  en: {
    kindLabel: "Rejected time entries",
    notifyOne: "One of your time entries was rejected. Fix it by {date}.",
    notifyMany: "{count} of your time entries were rejected. Fix them by {date}.",
  },
  es: {
    kindLabel: "Registros de horas rechazados",
    notifyOne: "Rechazaron uno de tus registros de horas. Corrígelo hasta el {date}.",
    notifyMany: "Rechazaron {count} de tus registros de horas. Corrígelos hasta el {date}.",
  },
});
