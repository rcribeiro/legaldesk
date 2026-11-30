import { defineMessages } from "@/i18n/locale";

/** The Cut-off (glossary): pt-BR "Corte de timesheet", en "Timesheet cut-off", es "Cierre de horas" (ADR-0042). */
export const cutoffMessages = defineMessages({
  "pt-BR": {
    title: "Corte de timesheet",
    intro:
      "Fecha os dias passados para lançamentos. Ligue um ou mais tipos de corte: um dia fica fechado quando qualquer um deles o fechou. Ninguém lança, altera ou exclui horas de um dia fechado, a não ser os perfis com a exceção Pode lançar em período fechado.",
    monthly: "Corte mensal",
    monthlyHelp: "Cada mês fecha depois do seu último dia, mais a tolerância.",
    semiMonthly: "Corte quinzenal",
    semiMonthlyHelp: "Os dias 1 a 15 e 16 ao fim do mês fecham separadamente, cada quinzena com a tolerância.",
    dayOfMonth: "Corte no dia",
    dayOfMonthHelp:
      "Os períodos terminam neste dia de cada mês (ou no último dia, se o mês for mais curto). Por exemplo, com 25: de 26/10 a 25/11.",
    weekly: "Corte semanal",
    weeklyHelp:
      "A semana começa no dia escolhido e termina na véspera do próximo; ela fecha no dia escolhido, mais a tolerância. Por exemplo, com segunda-feira: de segunda a domingo.",
    rolling: "Corte por dias úteis",
    rollingHelp:
      "Um dia fecha quando fica este número de dias úteis no passado. Por exemplo, com 3, numa quarta-feira já não se lança na sexta-feira anterior. Em branco, desligado.",
    rollingInvalid: "Informe um número inteiro de 1 a 60, ou deixe em branco.",
    grace: "Prazo para corrigir recusados (dias úteis)",
    graceHelp:
      "Por quantos dias úteis depois da recusa o profissional pode corrigir um lançamento recusado, mesmo em período fechado. Com 0, até o fim do dia da recusa.",
    graceInvalid: "Informe um número inteiro de 0 a 30.",
    toleranceDays: "Tolerância (dias úteis)",
    toleranceDaysHelp:
      "Quantos dias úteis o período fica aberto depois do seu último dia. 0 fecha no fim do último dia.",
    toleranceDaysInvalid: "Informe um número inteiro de 0 a 30.",
    weeklyToleranceDaysHelp:
      "Contada a partir do dia do corte: 0 fecha no próprio dia (mesmo num fim de semana ou feriado), 1 no dia útil seguinte, e assim por diante.",
    weeklyToleranceTimeHelp: "Horário em que a semana fecha nesse dia. Em branco, à 00:00 (no início do dia).",
    toleranceTime: "Até às",
    toleranceTimeHelp: "Horário em que o período fecha no último dia de tolerância. Em branco, no fim do dia.",
    off: "Desligado",
    "weekday.monday": "Segunda-feira",
    "weekday.tuesday": "Terça-feira",
    "weekday.wednesday": "Quarta-feira",
    "weekday.thursday": "Quinta-feira",
    "weekday.friday": "Sexta-feira",
    "weekday.saturday": "Sábado",
    "weekday.sunday": "Domingo",
    save: "Salvar corte",
    saved: "Corte de timesheet salvo (versão {version}).",
  },
  en: {
    title: "Timesheet cut-off",
    intro:
      "Closes past days to time entry. Turn on one or more kinds of close: a day is closed once any of them has closed it. Nobody records, changes or deletes time on a closed day, except roles with the exception May record time in a closed period.",
    monthly: "Monthly close",
    monthlyHelp: "Each month closes after its last day, plus the grace period.",
    semiMonthly: "Semi-monthly close",
    semiMonthlyHelp: "The 1st to the 15th and the 16th to month-end close separately, each with the grace period.",
    dayOfMonth: "Close on day",
    dayOfMonthHelp:
      "Periods end on this day of each month (or its last day, if the month is shorter). For example, with 25: 10/26 to 11/25.",
    weekly: "Weekly close",
    weeklyHelp:
      "The week starts on the day you choose and ends the day before the next one. For example, Monday: Monday to Sunday.",
    rolling: "Rolling close (business days)",
    rollingHelp:
      "A day closes once it is this many business days in the past. For example, with 3, on a Wednesday you can no longer record the Friday before. Leave it empty to turn it off.",
    rollingInvalid: "Enter a whole number from 1 to 60, or leave it empty.",
    grace: "Days to fix rejected entries (business days)",
    graceHelp:
      "For how many business days after a rejection the timekeeper can fix a rejected entry, even in a closed period. With 0, until the end of the rejection day.",
    graceInvalid: "Enter a whole number from 0 to 30.",
    toleranceDays: "Grace period (business days)",
    toleranceDaysHelp:
      "How many business days the period stays open after its last day. 0 closes it at the end of its last day.",
    toleranceDaysInvalid: "Enter a whole number from 0 to 30.",
    weeklyToleranceDaysHelp:
      "Counted from the closing day: 0 closes on that day itself (even on a weekend or holiday), 1 on the next business day, and so on.",
    weeklyToleranceTimeHelp: "The time the week closes on that day. Empty: 00:00 (the start of the day).",
    toleranceTime: "Until",
    toleranceTimeHelp: "The time the period closes on the grace period's last day. Empty: the end of that day.",
    off: "Off",
    "weekday.monday": "Monday",
    "weekday.tuesday": "Tuesday",
    "weekday.wednesday": "Wednesday",
    "weekday.thursday": "Thursday",
    "weekday.friday": "Friday",
    "weekday.saturday": "Saturday",
    "weekday.sunday": "Sunday",
    save: "Save cut-off",
    saved: "Timesheet cut-off saved (version {version}).",
  },
  es: {
    title: "Cierre de horas",
    intro:
      "Cierra los días pasados para registrar horas. Activa uno o más tipos de cierre: un día queda cerrado cuando cualquiera de ellos lo cerró. Nadie registra, cambia ni elimina horas de un día cerrado, salvo los perfiles con la excepción Puede registrar en un período cerrado.",
    monthly: "Cierre mensual",
    monthlyHelp: "Cada mes cierra después de su último día, más la tolerancia.",
    semiMonthly: "Cierre quincenal",
    semiMonthlyHelp: "Los días 1 al 15 y 16 a fin de mes cierran por separado, cada quincena con la tolerancia.",
    dayOfMonth: "Cierre el día",
    dayOfMonthHelp:
      "Los períodos terminan este día de cada mes (o el último día, si el mes es más corto). Por ejemplo, con 25: del 26/10 al 25/11.",
    weekly: "Cierre semanal",
    weeklyHelp:
      "La semana empieza el día que elijas y termina la víspera del siguiente. Por ejemplo, con lunes: de lunes a domingo.",
    rolling: "Cierre móvil (días hábiles)",
    rollingHelp:
      "Un día cierra cuando queda esta cantidad de días hábiles en el pasado. Por ejemplo, con 3, un miércoles ya no se registra el viernes anterior. Vacío, desactivado.",
    rollingInvalid: "Ingresa un número entero de 1 a 60, o déjalo vacío.",
    grace: "Días para corregir rechazados (días hábiles)",
    graceHelp:
      "Durante cuántos días hábiles después del rechazo el profesional puede corregir un registro rechazado, incluso en un período cerrado. Con 0, hasta el fin del día del rechazo.",
    graceInvalid: "Ingresa un número entero de 0 a 30.",
    toleranceDays: "Tolerancia (días hábiles)",
    toleranceDaysHelp:
      "Cuántos días hábiles el período sigue abierto después de su último día. 0 lo cierra al final del último día.",
    toleranceDaysInvalid: "Ingresa un número entero de 0 a 30.",
    weeklyToleranceDaysHelp:
      "Se cuenta desde el día del cierre: 0 cierra ese mismo día (aunque sea fin de semana o feriado), 1 el día hábil siguiente, y así sucesivamente.",
    weeklyToleranceTimeHelp: "La hora en que cierra la semana ese día. Vacío: a las 00:00 (al inicio del día).",
    toleranceTime: "Hasta las",
    toleranceTimeHelp: "La hora en que cierra el período el último día de tolerancia. Vacío: al final de ese día.",
    off: "Desactivado",
    "weekday.monday": "Lunes",
    "weekday.tuesday": "Martes",
    "weekday.wednesday": "Miércoles",
    "weekday.thursday": "Jueves",
    "weekday.friday": "Viernes",
    "weekday.saturday": "Sábado",
    "weekday.sunday": "Domingo",
    save: "Guardar cierre",
    saved: "Cierre de horas guardado (versión {version}).",
  },
});
