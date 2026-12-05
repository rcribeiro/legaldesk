import { defineMessages } from "@/i18n/locale";

/** An issue that hasn't ended (issue-wait.ts): queued since when, running, and why it may not start. */
export const issueWaitMessages = defineMessages({
  "pt-BR": {
    queuedSince: "Emissão na fila desde {time}",
    running: "Emitindo…",
    silent:
      "O processamento em segundo plano não dá sinal desde {time}: a emissão continua na fila e nada foi emitido. Peça ao administrador do sistema para verificá-lo; a emissão começa sozinha quando ele voltar.",
    silentNever:
      "O processamento em segundo plano não deu sinal: a emissão continua na fila e nada foi emitido. Peça ao administrador do sistema para verificá-lo; a emissão começa sozinha quando ele voltar.",
    busy: "A emissão está na fila há mais de 2 minutos: o processamento em segundo plano está ocupado com outras tarefas e começa esta assim que puder.",
    pendingQueued: "Esta pré-fatura já tem uma emissão na fila desde {time}; espere ela terminar.",
    pendingRunning: "Esta pré-fatura já está sendo emitida; espere terminar.",
  },
  en: {
    queuedSince: "Issue queued since {time}",
    running: "Issuing…",
    silent:
      "Background processing hasn't responded since {time}: the issue is still queued and nothing was issued. Ask your system administrator to check it; the issue starts on its own once it's back.",
    silentNever:
      "Background processing hasn't responded: the issue is still queued and nothing was issued. Ask your system administrator to check it; the issue starts on its own once it's back.",
    busy: "The issue has been queued for over 2 minutes: background processing is busy with other work and will start it as soon as it can.",
    pendingQueued: "This pre-bill already has an issue queued since {time}; wait for it to finish.",
    pendingRunning: "This pre-bill is already being issued; wait for it to finish.",
  },
  es: {
    queuedSince: "Emisión en cola desde las {time}",
    running: "Emitiendo…",
    silent:
      "El procesamiento en segundo plano no responde desde {time}: la emisión sigue en cola y no se emitió nada. Pide al administrador del sistema que lo revise; la emisión empieza sola cuando vuelva.",
    silentNever:
      "El procesamiento en segundo plano no respondió: la emisión sigue en cola y no se emitió nada. Pide al administrador del sistema que lo revise; la emisión empieza sola cuando vuelva.",
    busy: "La emisión lleva más de 2 minutos en cola: el procesamiento en segundo plano está ocupado con otras tareas y la empezará en cuanto pueda.",
    pendingQueued: "Esta prefactura ya tiene una emisión en cola desde las {time}; espera a que termine.",
    pendingRunning: "Esta prefactura ya se está emitiendo; espera a que termine.",
  },
});
