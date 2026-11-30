import { defineMessages } from "@/i18n/locale";

/** Administração › Configurações › Numeração (ADR-0049, docs/specs/matter-numbering.md). Spanish: asunto, tú. */
export const numberingMessages = defineMessages({
  "pt-BR": {
    title: "Numeração",
    scope: "Numeração dos casos",
    scopeClient: "Por cliente (cada cliente começa em 1)",
    scopeTenant: "Única para todo o escritório",
    scopeHelp: "Vale para os casos novos; os números que já existem não mudam.",
    format: "Formato do código do caso",
    formatHelp:
      "Use {client} (código do cliente), {number} ou {number:N} (número com N dígitos, completado com zeros), separadores / - . _ e letras.",
    example: "Exemplo: {example}",
    manual: "Permitir digitar o código",
    manualHelp:
      "Ao cadastrar um cliente ou caso, o código pode ser digitado; em branco, recebe o próximo da sequência.",
    rewriting: "Atualizando códigos: {done} de {total}.",
    save: "Salvar numeração",
    saved: "Numeração salva (versão {version}). Os códigos dos casos existentes são atualizados em segundo plano.",
    needsClient: "O formato precisa identificar o cliente quando a numeração é por cliente.",
  },
  en: {
    title: "Numbering",
    scope: "Matter numbering",
    scopeClient: "Per client (each client starts at 1)",
    scopeTenant: "One sequence for the whole firm",
    scopeHelp: "Applies to new matters; existing numbers don't change.",
    format: "Matter number format",
    formatHelp:
      "Use {client} (the client number), {number} or {number:N} (the number with N digits, zero-padded), the separators / - . _ and letters.",
    example: "Example: {example}",
    manual: "Allow typed numbers",
    manualHelp: "When adding a client or matter, its number may be typed; left blank, it takes the next in sequence.",
    rewriting: "Updating matter numbers: {done} of {total}.",
    save: "Save numbering",
    saved: "Numbering saved (version {version}). Existing matters' numbers are updated in the background.",
    needsClient: "With numbering per client, the format must identify the client.",
  },
  es: {
    title: "Numeración",
    scope: "Numeración de asuntos",
    scopeClient: "Por cliente (cada cliente empieza en 1)",
    scopeTenant: "Única para todo el estudio",
    scopeHelp: "Vale para los asuntos nuevos; los números existentes no cambian.",
    format: "Formato del código del asunto",
    formatHelp:
      "Usa {client} (código del cliente), {number} o {number:N} (número con N dígitos, completado con ceros), separadores / - . _ y letras.",
    example: "Ejemplo: {example}",
    manual: "Permitir escribir el código",
    manualHelp:
      "Al registrar un cliente o asunto, el código se puede escribir; en blanco, recibe el siguiente de la secuencia.",
    rewriting: "Actualizando códigos: {done} de {total}.",
    save: "Guardar numeración",
    saved:
      "Numeración guardada (versión {version}). Los códigos de los asuntos existentes se actualizan en segundo plano.",
    needsClient: "El formato debe identificar al cliente cuando la numeración es por cliente.",
  },
});
