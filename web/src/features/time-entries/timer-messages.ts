import { defineMessages } from "@/i18n/locale";

/** The header Timer (eager): only what the button and its accessible name need. Wording: docs/terminology.md "Timer". */
export const timerButtonMessages = defineMessages({
  "pt-BR": { timers: "Cronômetros", running: "Cronômetro rodando: {time}", none: "Cronômetros (nenhum rodando)" },
  en: { timers: "Timers", running: "Timer running: {time}", none: "Timers (none running)" },
  es: { timers: "Cronómetros", running: "Cronómetro en marcha: {time}", none: "Cronómetros (ninguno en marcha)" },
});
