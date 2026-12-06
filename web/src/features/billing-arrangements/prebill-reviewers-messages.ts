import { defineMessages } from "@/i18n/locale";

/** The arrangement's Pre-bill Reviewers (ADR-0060 §2.3; docs/specs/billing-arrangements.md §1.4). */
export const prebillReviewersMessages = defineMessages({
  "pt-BR": {
    title: "Revisores da pré-fatura",
    help: "Revisam o caso desta regra na pré-fatura quando ninguém do caso (nem do caso pai) pode revisar pré-faturas. Substituem o fluxo do caso, na ordem da lista; não são uma revisão final depois dele. Só profissionais ativos cujo perfil pode revisar pré-faturas, até 10.",
    empty:
      "Nenhum revisor. Sem eles, um caso sem ninguém que possa revisar vai para o sócio responsável do cliente e, depois, para o revisor padrão do escritório. Adicione alguém pela busca acima.",
    add: "Adicionar revisor",
    search: "Buscar por sigla ou nome",
    order: "Revisores da pré-fatura, na ordem",
    moveUp: "Subir {name} na ordem",
    moveDown: "Descer {name} na ordem",
    remove: "Tirar {name} dos revisores da pré-fatura",
    moved: "{name}: {position}º de {count}",
    mayNotReview: "Não pode revisar pré-faturas",
    mayNotReviewHelp:
      "Perdeu a permissão ou saiu do escritório: fica na lista, mas é pulado na geração. Tire-o ou troque-o.",
    full: "A regra já tem 10 revisores da pré-fatura, o máximo.",
    save: "Salvar revisores",
    saved: "Revisores da pré-fatura salvos.",
    noChanges: "Nada mudou na lista.",
    refused: "{name}: {reason}",
    readOnly: "Só quem pode editar regras de faturamento muda esta lista.",
    inactive: "A regra está inativa e não gera pré-faturas: reative-a para mudar esta lista.",
    "reviewer-not-permitted":
      "Este profissional não pode revisar pré-faturas: precisa estar ativo e ter um perfil com Revisar pré-faturas.",
    "duplicate-reviewer": "Este profissional já está na lista.",
    "too-many-reviewers": "No máximo 10 revisores da pré-fatura por regra.",
  },
  en: {
    title: "Pre-bill reviewers",
    help: "They review this arrangement's matters on the pre-bill when nobody on the matter (or its parent) may review pre-bills. They replace the matter's flow, in list order; they are not a final review after it. Only active timekeepers whose profile may review pre-bills, up to 10.",
    empty:
      "No reviewers. Without them, a matter nobody may review goes to the client's responsible attorney and then to the firm's default reviewer. Add someone with the search above.",
    add: "Add reviewer",
    search: "Search by initials or name",
    order: "Pre-bill reviewers, in order",
    moveUp: "Move {name} up",
    moveDown: "Move {name} down",
    remove: "Remove {name} from the pre-bill reviewers",
    moved: "{name}: {position} of {count}",
    mayNotReview: "May not review pre-bills",
    mayNotReviewHelp:
      "Lost the permission or left the firm: stays on the list but is skipped at generation. Remove or replace them.",
    full: "The arrangement already has 10 pre-bill reviewers, the maximum.",
    save: "Save reviewers",
    saved: "Pre-bill reviewers saved.",
    noChanges: "Nothing changed on the list.",
    refused: "{name}: {reason}",
    readOnly: "Only those who may edit billing arrangements change this list.",
    inactive: "This arrangement is inactive and generates no pre-bills: reactivate it to change this list.",
    "reviewer-not-permitted":
      "This timekeeper may not review pre-bills: they must be active and have a profile that reviews pre-bills.",
    "duplicate-reviewer": "This timekeeper is already on the list.",
    "too-many-reviewers": "At most 10 pre-bill reviewers per arrangement.",
  },
  es: {
    title: "Revisores de la prefactura",
    help: "Revisan el asunto de este acuerdo en la prefactura cuando nadie del asunto (ni del asunto padre) puede revisar prefacturas. Reemplazan el flujo del asunto, en el orden de la lista; no son una revisión final después de él. Solo profesionales activos cuyo perfil puede revisar prefacturas, hasta 10.",
    empty:
      "Ningún revisor. Sin ellos, un asunto que nadie puede revisar va al socio responsable del cliente y luego al revisor predeterminado del estudio. Agrega a alguien con la búsqueda de arriba.",
    add: "Agregar revisor",
    search: "Buscar por sigla o nombre",
    order: "Revisores de la prefactura, en orden",
    moveUp: "Subir a {name} en el orden",
    moveDown: "Bajar a {name} en el orden",
    remove: "Quitar a {name} de los revisores de la prefactura",
    moved: "{name}: {position}.º de {count}",
    mayNotReview: "No puede revisar prefacturas",
    mayNotReviewHelp:
      "Perdió el permiso o dejó el estudio: sigue en la lista, pero se omite al generar. Quítalo o cámbialo.",
    full: "El acuerdo ya tiene 10 revisores de la prefactura, el máximo.",
    save: "Guardar revisores",
    saved: "Revisores de la prefactura guardados.",
    noChanges: "Nada cambió en la lista.",
    refused: "{name}: {reason}",
    readOnly: "Solo quien puede editar acuerdos de facturación cambia esta lista.",
    inactive: "El acuerdo está inactivo y no genera prefacturas: reactívalo para cambiar esta lista.",
    "reviewer-not-permitted":
      "Este profesional no puede revisar prefacturas: debe estar activo y tener un perfil que revise prefacturas.",
    "duplicate-reviewer": "Este profesional ya está en la lista.",
    "too-many-reviewers": "Como máximo 10 revisores de la prefactura por acuerdo.",
  },
});
