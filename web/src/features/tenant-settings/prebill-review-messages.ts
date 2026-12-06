import { defineMessages } from "@/i18n/locale";

/** The Default Pre-bill Reviewer (ADR-0060; docs/specs/prebill-review.md §3.2.1). */
export const prebillReviewSettingsMessages = defineMessages({
  "pt-BR": {
    title: "Revisão de pré-faturas",
    defaultReviewer: "Revisor padrão de pré-faturas",
    defaultReviewerHelp:
      "Revisa o caso da pré-fatura quando ninguém mais pode: nem o revisor do caso, o sócio responsável e os outros revisores, nem o caso pai, nem os revisores da pré-fatura da regra, nem o sócio responsável do cliente. Só aparecem profissionais ativos cujo perfil pode revisar pré-faturas.",
    requiredWhy:
      "Obrigatório antes da primeira pré-fatura: sem ele, a geração de pré-faturas é recusada, para que nenhum caso fique sem alguém que possa revisá-lo.",
    search: "Buscar por sigla ou nome",
    save: "Salvar revisão de pré-faturas",
    saved: "Revisor padrão salvo.",
    required: "Escolha um profissional.",
  },
  en: {
    title: "Pre-bill review",
    defaultReviewer: "Default pre-bill reviewer",
    defaultReviewerHelp:
      "Reviews a matter on a pre-bill when nobody else may: not the matter reviewer, the responsible attorney or the additional reviewers, not the parent matter, not the arrangement's pre-bill reviewers, and not the client's responsible attorney. Only active timekeepers whose profile may review pre-bills are listed.",
    requiredWhy:
      "Required before the first pre-bill: without it, pre-bill generation is refused, so that no matter is left without someone who may review it.",
    search: "Search by initials or name",
    save: "Save pre-bill review",
    saved: "Default reviewer saved.",
    required: "Choose a timekeeper.",
  },
  es: {
    title: "Revisión de prefacturas",
    defaultReviewer: "Revisor predeterminado de prefacturas",
    defaultReviewerHelp:
      "Revisa el asunto de la prefactura cuando nadie más puede: ni el revisor del asunto, el socio responsable y los otros revisores, ni el asunto padre, ni los revisores de la prefactura del acuerdo, ni el socio responsable del cliente. Solo aparecen profesionales activos cuyo perfil puede revisar prefacturas.",
    requiredWhy:
      "Obligatorio antes de la primera prefactura: sin él, la generación de prefacturas se rechaza, para que ningún asunto quede sin alguien que pueda revisarlo.",
    search: "Buscar por sigla o nombre",
    save: "Guardar revisión de prefacturas",
    saved: "Revisor predeterminado guardado.",
    required: "Elige un profesional.",
  },
});
