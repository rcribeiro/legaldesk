import { defineMessages } from "@/i18n/locale";

/** The Month Calendar (docs/specs/timesheet-productivity.md §3.7). */
export const monthMessages = defineMessages({
  "pt-BR": {
    month: "Mês",
    previous: "Mês anterior",
    next: "Próximo mês",
    ofTarget: "{share}% da meta de {target}",
    approved: "aprovado",
    rejected: "com lançamento recusado",
    pending: "pendente de revisão",
    legend:
      "A barra mostra quanto da meta de horas do dia foi lançado: vermelha abaixo de 26%, amarela abaixo de 76%, verde até 100%, azul acima. Ícones: aprovado, pendente, recusado.",
  },
  en: {
    month: "Month",
    previous: "Previous month",
    next: "Next month",
    ofTarget: "{share}% of the {target} target",
    approved: "approved",
    rejected: "has a rejected entry",
    pending: "pending approval",
    legend:
      "The bar shows how much of the day's target hours was recorded: red under 26%, yellow under 76%, green up to 100%, blue above. Icons: approved, pending, rejected.",
  },
  es: {
    month: "Mes",
    previous: "Mes anterior",
    next: "Mes siguiente",
    ofTarget: "{share}% de la meta de {target}",
    approved: "aprobado",
    rejected: "con un registro rechazado",
    pending: "pendiente de aprobación",
    legend:
      "La barra muestra cuánto de la meta de horas del día se registró: roja bajo 26%, amarilla bajo 76%, verde hasta 100%, azul arriba. Íconos: aprobado, pendiente, rechazado.",
  },
});
