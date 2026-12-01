import { defineMessages } from "@/i18n/locale";

/** The header Timer (eager): only what the button and its accessible name need. Wording: docs/terminology.md "Timer". */
export const timerButtonMessages = defineMessages({
  "pt-BR": {
    timers: "Cronômetros",
    running: "Cronômetro rodando desde {since}",
    none: "Cronômetros (nenhum rodando)",
    conflict: "O cronômetro mudou em outra aba ou aparelho; a lista foi atualizada.",
    gone: "Esse cronômetro não existe mais.",
    tooMany: "Você já tem o número máximo de cronômetros; salve ou exclua um antes.",
    failed: "Não foi possível: {reason}",
    started: "Cronômetro iniciado.",
    paused: "Cronômetro pausado.",
    idleDiscarded: "O tempo ausente foi descartado.",
    idleSplit: "O tempo ausente foi para um cronômetro novo, pausado.",
  },
  en: {
    timers: "Timers",
    running: "Timer running since {since}",
    none: "Timers (none running)",
    conflict: "The timer changed in another tab or device; the list was refreshed.",
    gone: "That timer no longer exists.",
    tooMany: "You already have the most timers allowed; save or delete one first.",
    failed: "Couldn't do it: {reason}",
    started: "Timer started.",
    paused: "Timer paused.",
    idleDiscarded: "The time away was discarded.",
    idleSplit: "The time away went to a new, paused timer.",
  },
  es: {
    timers: "Cronómetros",
    running: "Cronómetro en marcha desde las {since}",
    none: "Cronómetros (ninguno en marcha)",
    conflict: "El cronómetro cambió en otra pestaña o dispositivo; la lista se actualizó.",
    gone: "Ese cronómetro ya no existe.",
    tooMany: "Ya tienes el máximo de cronómetros; guarda o elimina uno antes.",
    failed: "No se pudo: {reason}",
    started: "Cronómetro iniciado.",
    paused: "Cronómetro pausado.",
    idleDiscarded: "El tiempo ausente se descartó.",
    idleSplit: "El tiempo ausente pasó a un cronómetro nuevo, pausado.",
  },
});
