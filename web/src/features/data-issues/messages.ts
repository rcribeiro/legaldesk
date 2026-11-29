import { defineMessages } from "@/i18n/locale";

/**
 * Data Issues (glossary; ADR-0028): pt-BR "Pendências de cadastro", en "Data issues", es "Pendientes de registro".
 * Each code has a short label and what the User should do; the codes come from docs/specs/migration-clients-matters.md.
 */
export const dataIssueMessages = defineMessages({
  "pt-BR": {
    mergeRecords: "Unificar cadastros",
    title: "Pendências de cadastro",
    intro:
      "Registros trazidos do sistema anterior com dados a revisar. Corrija o registro — a pendência se resolve ao salvar — ou aceite-o como está, informando o motivo.",
    export: "Exportar",
    exportFailed: "Não foi possível exportar agora. Tente novamente em instantes.",
    byType: "Por tipo",
    entity: "Cadastro",
    code: "Pendência",
    record: "Registro",
    legacyValue: "Valor no sistema anterior",
    since: "Desde",
    status: "Situação",
    open: "Em aberto",
    resolved: "Resolvida",
    accepted: "Aceita",
    openRecord: "Abrir registro",
    accept: "Aceitar como está",
    acceptOnlyOpen: "Somente pendências em aberto podem ser aceitas.",
    noLink: "Este registro não tem tela própria.",
    reason: "motivo",
    confirm: "Confirmar",
    cancel: "Cancelar",
    acceptedMessage: "Pendência aceita. Ela continua no histórico, com o motivo.",
    acceptFailed: "Não foi possível aceitar a pendência: {message}",
    emptyTitle: "Nenhuma pendência de cadastro",
    emptyBody: "Quando houver dados migrados a revisar, eles aparecem aqui.",
    noticeTitle: "{count} pendência(s) de cadastro",
    noticeIntro:
      "Este registro veio do sistema anterior com dados a revisar. Ao corrigir e salvar, as pendências se resolvem.",
    issuesCount: "{count} pendência(s)",
    withIssues: "Com pendências",
    issuesFilter: "Pendências",
    person: "Pessoa",
    client: "Cliente",
    matter: "Caso",
    "invalid-tax-id": "CPF/CNPJ inválido",
    "invalid-tax-id.help": "O CPF/CNPJ do sistema anterior não é válido e ficou em branco. Informe o correto e salve.",
    "missing-tax-id": "Sem CPF/CNPJ",
    "missing-tax-id.help": "O sistema anterior não tinha CPF/CNPJ para esta pessoa. Informe-o e salve.",
    "missing-name": "Sem nome",
    "missing-name.help": "O nome ficou como “(sem nome)”. Informe o nome e salve.",
    truncated: "Texto cortado",
    "truncated.help": "Um texto era maior que o permitido e foi cortado. Confira o valor original e salve.",
    "invalid-email": "E-mail inválido",
    "invalid-email.help": "O e-mail do sistema anterior não é válido e ficou em branco. Informe o correto e salve.",
    "unknown-country": "País não reconhecido",
    "unknown-country.help": "O país de um endereço não foi reconhecido e ficou como Brasil. Confira e salve.",
    "unknown-municipality": "Município não reconhecido",
    "unknown-municipality.help":
      "A cidade de um endereço brasileiro não corresponde a nenhum município do IBGE e ficou como texto. Escolha o município na lista e salve.",
    "address-without-street": "Endereço sem logradouro",
    "address-without-street.help":
      "Um endereço sem logradouro não foi trazido. Cadastre-o de novo, se ainda for usado, e salve.",
    "main-address-not-found": "Endereço principal não encontrado",
    "main-address-not-found.help":
      "O endereço principal indicado no sistema anterior não foi encontrado; o primeiro endereço ficou como principal. Confira e salve.",
    "possible-duplicate": "Possível duplicidade",
    "possible-duplicate.help":
      "Outra pessoa tem o mesmo CPF/CNPJ. Se for a mesma, una os cadastros; se não for, corrija o CPF/CNPJ e salve.",
    "close-date-inferred": "Data de encerramento estimada",
    "close-date-inferred.help":
      "O sistema anterior não tinha a data de encerramento; foi usada a do último caso encerrado (ou a de abertura). Para corrigir, reabra e encerre com a data certa.",
    "duplicate-title": "Título repetido",
    "duplicate-title.help":
      "Outro caso do cliente tinha o mesmo título; o número do caso foi acrescentado. Ajuste o título e salve.",
    "invalid-parent": "Caso principal não vinculado",
    "invalid-parent.help":
      "O caso principal do sistema anterior não pôde ser vinculado. Escolha-o, se houver, e salve.",
    "payor-fallback-to-client": "Pagador substituído pelo cliente",
    "payor-fallback-to-client.help":
      "O pagador do sistema anterior não pôde ser trazido; o próprio cliente ficou como pagador. Confira e salve.",
    "payor-address": "Endereço de cobrança não encontrado",
    "payor-address.help":
      "O endereço de cobrança do pagador não foi encontrado; foi usado o endereço principal. Confira e salve.",
  },
  en: {
    mergeRecords: "Merge records",
    title: "Data issues",
    intro:
      "Records brought over from the legacy system whose data needs a review. Fix the record — the issue resolves when you save — or accept it as is, with a reason.",
    export: "Export",
    exportFailed: "The export didn't work this time. Try again in a moment.",
    byType: "By type",
    entity: "Record type",
    code: "Issue",
    record: "Record",
    legacyValue: "Value in the legacy system",
    since: "Since",
    status: "Status",
    open: "Open",
    resolved: "Resolved",
    accepted: "Accepted",
    openRecord: "Open record",
    accept: "Accept as is",
    acceptOnlyOpen: "Only open issues can be accepted.",
    noLink: "This record has no screen of its own.",
    reason: "reason",
    confirm: "Confirm",
    cancel: "Cancel",
    acceptedMessage: "Issue accepted. It stays in the history, with the reason.",
    acceptFailed: "The issue couldn't be accepted: {message}",
    emptyTitle: "No data issues",
    emptyBody: "When migrated data needs a review, it shows up here.",
    noticeTitle: "{count} data issue(s)",
    noticeIntro:
      "This record came from the legacy system with data to review. Fix it and save, and the issues resolve.",
    issuesCount: "{count} data issue(s)",
    withIssues: "With data issues",
    issuesFilter: "Data issues",
    person: "Person",
    client: "Client",
    matter: "Matter",
    "invalid-tax-id": "Invalid CPF/CNPJ",
    "invalid-tax-id.help":
      "The CPF/CNPJ from the legacy system isn't valid and was left blank. Enter the correct one and save.",
    "missing-tax-id": "Missing CPF/CNPJ",
    "missing-tax-id.help": "The legacy system had no CPF/CNPJ for this person. Enter it and save.",
    "missing-name": "Missing name",
    "missing-name.help": "The name was set to “(sem nome)”. Enter the name and save.",
    truncated: "Text shortened",
    "truncated.help": "A value was longer than allowed and was shortened. Check the original value and save.",
    "invalid-email": "Invalid email",
    "invalid-email.help":
      "The email from the legacy system isn't valid and was left blank. Enter the correct one and save.",
    "unknown-country": "Country not recognized",
    "unknown-country.help": "An address's country wasn't recognized and was set to Brazil. Check it and save.",
    "unknown-municipality": "Municipality not recognized",
    "unknown-municipality.help":
      "A Brazilian address's city matches no IBGE municipality and was kept as text. Pick the municipality from the list and save.",
    "address-without-street": "Address without a street",
    "address-without-street.help":
      "An address without a street wasn't brought over. Add it again if it's still used, and save.",
    "main-address-not-found": "Main address not found",
    "main-address-not-found.help":
      "The main address set in the legacy system wasn't found; the first address became the main one. Check it and save.",
    "possible-duplicate": "Possible duplicate",
    "possible-duplicate.help":
      "Another person has the same CPF/CNPJ. If it's the same person, merge the records; if not, correct the CPF/CNPJ and save.",
    "close-date-inferred": "Estimated close date",
    "close-date-inferred.help":
      "The legacy system had no close date, so the last closed matter's date (or the open date) was used. To correct it, reopen and close with the right date.",
    "duplicate-title": "Duplicate title",
    "duplicate-title.help":
      "Another of the client's matters had the same title, so the matter number was added. Adjust the title and save.",
    "invalid-parent": "Parent matter not linked",
    "invalid-parent.help":
      "The parent matter from the legacy system couldn't be linked. Choose it, if there is one, and save.",
    "payor-fallback-to-client": "Payor replaced by the client",
    "payor-fallback-to-client.help":
      "The payor from the legacy system couldn't be brought over, so the client became the payor. Check it and save.",
    "payor-address": "Billing address not found",
    "payor-address.help": "The payor's billing address wasn't found, so its main address was used. Check it and save.",
  },
  es: {
    mergeRecords: "Unificar registros",
    title: "Pendientes de registro",
    intro:
      "Registros traídos del sistema anterior con datos para revisar. Corrija el registro — el pendiente se resuelve al guardar — o acéptelo como está, con un motivo.",
    export: "Exportar",
    exportFailed: "No se pudo exportar ahora. Intente de nuevo en un momento.",
    byType: "Por tipo",
    entity: "Tipo de registro",
    code: "Pendiente",
    record: "Registro",
    legacyValue: "Valor en el sistema anterior",
    since: "Desde",
    status: "Estado",
    open: "Abierto",
    resolved: "Resuelto",
    accepted: "Aceptado",
    openRecord: "Abrir registro",
    accept: "Aceptar como está",
    acceptOnlyOpen: "Solo se pueden aceptar pendientes abiertos.",
    noLink: "Este registro no tiene pantalla propia.",
    reason: "motivo",
    confirm: "Confirmar",
    cancel: "Cancelar",
    acceptedMessage: "Pendiente aceptado. Queda en el historial, con el motivo.",
    acceptFailed: "No se pudo aceptar el pendiente: {message}",
    emptyTitle: "No hay pendientes de registro",
    emptyBody: "Cuando haya datos migrados para revisar, aparecerán aquí.",
    noticeTitle: "{count} pendiente(s) de registro",
    noticeIntro:
      "Este registro vino del sistema anterior con datos para revisar. Al corregir y guardar, los pendientes se resuelven.",
    issuesCount: "{count} pendiente(s)",
    withIssues: "Con pendientes",
    issuesFilter: "Pendientes",
    person: "Persona",
    client: "Cliente",
    matter: "Caso",
    "invalid-tax-id": "CPF/CNPJ inválido",
    "invalid-tax-id.help":
      "El CPF/CNPJ del sistema anterior no es válido y quedó en blanco. Ingrese el correcto y guarde.",
    "missing-tax-id": "Sin CPF/CNPJ",
    "missing-tax-id.help": "El sistema anterior no tenía CPF/CNPJ para esta persona. Ingréselo y guarde.",
    "missing-name": "Sin nombre",
    "missing-name.help": "El nombre quedó como “(sem nome)”. Ingrese el nombre y guarde.",
    truncated: "Texto recortado",
    "truncated.help": "Un texto era más largo de lo permitido y se recortó. Revise el valor original y guarde.",
    "invalid-email": "Correo electrónico inválido",
    "invalid-email.help":
      "El correo del sistema anterior no es válido y quedó en blanco. Ingrese el correcto y guarde.",
    "unknown-country": "País no reconocido",
    "unknown-country.help": "El país de una dirección no se reconoció y quedó como Brasil. Revíselo y guarde.",
    "unknown-municipality": "Municipio no reconocido",
    "unknown-municipality.help":
      "La ciudad de una dirección brasileña no corresponde a ningún municipio del IBGE y quedó como texto. Elija el municipio de la lista y guarde.",
    "address-without-street": "Dirección sin calle",
    "address-without-street.help":
      "Una dirección sin calle no se trajo. Regístrela de nuevo si todavía se usa, y guarde.",
    "main-address-not-found": "Dirección principal no encontrada",
    "main-address-not-found.help":
      "No se encontró la dirección principal indicada en el sistema anterior; la primera dirección quedó como principal. Revísela y guarde.",
    "possible-duplicate": "Posible duplicado",
    "possible-duplicate.help":
      "Otra persona tiene el mismo CPF/CNPJ. Si es la misma, unifique los registros; si no, corrija el CPF/CNPJ y guarde.",
    "close-date-inferred": "Fecha de cierre estimada",
    "close-date-inferred.help":
      "El sistema anterior no tenía fecha de cierre; se usó la del último caso cerrado (o la de apertura). Para corregirla, reabra y cierre con la fecha correcta.",
    "duplicate-title": "Título repetido",
    "duplicate-title.help":
      "Otro caso del cliente tenía el mismo título; se agregó el número del caso. Ajuste el título y guarde.",
    "invalid-parent": "Caso principal no vinculado",
    "invalid-parent.help": "No se pudo vincular el caso principal del sistema anterior. Elíjalo, si existe, y guarde.",
    "payor-fallback-to-client": "Pagador reemplazado por el cliente",
    "payor-fallback-to-client.help":
      "No se pudo traer el pagador del sistema anterior; el propio cliente quedó como pagador. Revíselo y guarde.",
    "payor-address": "Dirección de cobro no encontrada",
    "payor-address.help":
      "No se encontró la dirección de cobro del pagador; se usó su dirección principal. Revísela y guarde.",
  },
});

export type DataIssueMessages = (typeof dataIssueMessages)["pt-BR"];

/** The message key of a code: the "truncated-*" and payor-address codes share one wording each. */
export function issueKey(code: string): keyof DataIssueMessages & string {
  const key = code.startsWith("truncated-")
    ? "truncated"
    : code === "payor-contact-address-of-other-person" || code === "payor-address-not-found"
      ? "payor-address"
      : code;
  return key as keyof DataIssueMessages & string;
}

/** The label and guidance of a code, falling back to the code itself for one this screen doesn't know yet. */
export function describeIssue(m: DataIssueMessages, code: string): { label: string; help: string } {
  const key = issueKey(code);
  const label = (m as Record<string, string>)[key];
  const help = (m as Record<string, string>)[`${key}.help`];
  return { label: label ?? code, help: help ?? "" };
}

export type DataIssue = {
  id: string;
  entity: string;
  recordId: string;
  code: string;
  status: "Open" | "Resolved" | "Accepted";
  legacyId: string | null;
  legacyValue: string | null;
  raisedAt: string;
  closedAt: string | null;
  closedBy: string | null;
  note: string | null;
};
