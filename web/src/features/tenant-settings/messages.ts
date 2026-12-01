import { defineMessages } from "@/i18n/locale";

/** Tenant Settings (glossary): pt-BR "Configurações", en "Settings", es "Configuración". */
export const tenantSettingsMessages = defineMessages({
  "pt-BR": {
    title: "Configurações",
    intro:
      "Opções que valem para todo o escritório. Cada alteração salva gera uma nova versão da configuração, que pode ser desfeita.",
    timeEntries: "Lançamento de horas",
    increment: "Unidade de tempo (minutos)",
    incrementHelp:
      "O tempo lançado é arredondado para cima em múltiplos deste valor, por exemplo 10 (padrão), 6, 5 ou 1. Vale para novos lançamentos e para tempos alterados.",
    incrementInvalid: "Informe um número inteiro de 1 a 60.",
    complementaryClient: "Cliente de tempo complementar",
    complementaryClientHelp:
      "O cliente interno do escritório. Somente os casos dele aceitam lançamentos em datas futuras, por exemplo férias programadas.",
    chooseClient: "Buscar cliente por nome, código ou CNPJ/CPF",
    removeClient: "Remover",
    vacationMatter: "Caso de férias",
    vacationMatterHelp: "O caso do cliente de tempo complementar em que as férias são lançadas.",
    vacationMatterNeedsClient: "Escolha antes o cliente de tempo complementar.",
    showBillable: "Mostrar o tempo revisado no timesheet",
    showBillableHelp:
      "Cada profissional vê, só para consulta, o tempo revisado dos seus lançamentos e o tempo cobrável da semana. Desligado (padrão), só quem vê as horas de todos vê esses valores.",
    holdPrebills: "Segurar a pré-fatura até as horas serem revisadas por caso",
    holdPrebillsHelp:
      "Ligado, uma regra de faturamento com lançamentos cobráveis ainda a revisar por caso no período não recebe pré-fatura: fica uma pendência de faturamento com os casos e quantos lançamentos faltam. Desligado (padrão), a pré-fatura sai e mostra a situação de cada lançamento.",
    justifyCuts: "Exigir justificativa para cortar tempo revisado",
    justifyCutsHelp:
      "Ligado, quem revisa as horas por caso precisa explicar por que deixa o tempo revisado abaixo do tempo trabalhado; a justificativa fica no histórico do lançamento.",
    none: "Nenhum",
    save: "Salvar",
    saved: "Configurações salvas (versão {version}).",
    staleSetting: "Revise esta configuração: {problem} Enquanto isso, ela não tem efeito.",
  },
  en: {
    title: "Settings",
    intro:
      "Options for the whole firm. Each saved change creates a new configuration version, which can be rolled back.",
    timeEntries: "Time entries",
    increment: "Billing increment (minutes)",
    incrementHelp:
      "Time recorded is rounded up to a multiple of this value, for example 10 (default), 6, 5 or 1. It applies to new entries and to changed times.",
    incrementInvalid: "Enter a whole number from 1 to 60.",
    complementaryClient: "Complementary time client",
    complementaryClientHelp:
      "The firm's own internal client. Only its matters accept time entries on future dates, for example scheduled vacation.",
    chooseClient: "Search clients by name, number or CNPJ/CPF",
    removeClient: "Remove",
    vacationMatter: "Vacation matter",
    vacationMatterHelp: "The complementary time client's matter where vacation time is recorded.",
    vacationMatterNeedsClient: "Choose the complementary time client first.",
    showBillable: "Show billable time on the timesheet",
    showBillableHelp:
      "Every timekeeper sees, read-only, the billable time of their entries and the week's billable total. Off (default), only users who see everyone's time see them.",
    holdPrebills: "Hold pre-bills until time is matter-reviewed",
    holdPrebillsHelp:
      "On, a billing arrangement with billable entries still to be matter-reviewed in the period gets no pre-bill: a billing issue lists the matters and how many entries are left. Off (default), the pre-bill is generated and shows each entry's status.",
    justifyCuts: "Require a reason to cut billable time",
    justifyCutsHelp:
      "On, a matter reviewer must explain why they set billable time below the time worked; the reason stays in the entry's history.",
    none: "None",
    save: "Save",
    saved: "Settings saved (version {version}).",
    staleSetting: "Check this setting: {problem} Until then it has no effect.",
  },
  es: {
    title: "Configuración",
    intro:
      "Opciones que valen para todo el estudio. Cada cambio guardado crea una nueva versión de la configuración, que se puede revertir.",
    timeEntries: "Registro de horas",
    increment: "Unidad de tiempo (minutos)",
    incrementHelp:
      "El tiempo registrado se redondea hacia arriba en múltiplos de este valor, por ejemplo 10 (predeterminado), 6, 5 o 1. Vale para registros nuevos y tiempos modificados.",
    incrementInvalid: "Ingresa un número entero de 1 a 60.",
    complementaryClient: "Cliente de tiempo complementario",
    complementaryClientHelp:
      "El cliente interno del estudio. Solo sus asuntos aceptan registros en fechas futuras, por ejemplo vacaciones programadas.",
    chooseClient: "Buscar cliente por nombre, código o CNPJ/CPF",
    removeClient: "Quitar",
    vacationMatter: "Asunto de vacaciones",
    vacationMatterHelp: "El asunto del cliente de tiempo complementario donde se registran las vacaciones.",
    vacationMatterNeedsClient: "Elige antes el cliente de tiempo complementario.",
    showBillable: "Mostrar el tiempo facturable en la hoja de tiempo",
    showBillableHelp:
      "Cada profesional ve, solo para consulta, el tiempo facturable de sus registros y el total facturable de la semana. Desactivado (predeterminado), solo quienes ven las horas de todos ven esos valores.",
    holdPrebills: "Retener la prefactura hasta que las horas se revisen por asunto",
    holdPrebillsHelp:
      "Activado, un acuerdo de facturación con registros facturables aún por revisar por asunto en el período no recibe prefactura: queda un pendiente de facturación con los asuntos y cuántos registros faltan. Desactivado (predeterminado), la prefactura sale y muestra el estado de cada registro.",
    justifyCuts: "Exigir una justificación para recortar el tiempo facturable",
    justifyCutsHelp:
      "Activado, quien revisa las horas por asunto debe explicar por qué deja el tiempo facturable por debajo del tiempo trabajado; la justificación queda en el historial del registro.",
    none: "Ninguno",
    save: "Guardar",
    saved: "Configuración guardada (versión {version}).",
    staleSetting: "Revisa esta configuración: {problem} Mientras tanto, no tiene efecto.",
  },
});
