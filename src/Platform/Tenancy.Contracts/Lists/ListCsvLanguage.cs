namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// The words of an exported list in the language of the User who asked for it (docs/specs/exports.md §4.9): the column headers,
/// yes/no, and the labels of enum values (stage, status, billing method…). The columns keep their order and the values their
/// format (dates yyyy-MM-dd, numbers with a dot, codes as they are), so a program reads the file by column position whatever the
/// language. <see cref="Machine"/> keeps the column keys and enum names (tests, tools). A key without words is written as is.
/// </summary>
public sealed class ListCsvLanguage
{
    public static readonly IReadOnlyList<string> Locales = ["pt-BR", "en", "es"];

    /// <summary>The column keys (<c>worked_on</c>), <c>true</c>/<c>false</c> and enum names, as before the files were translated.</summary>
    public static readonly ListCsvLanguage Machine = new(-1);

    private readonly int index;

    private ListCsvLanguage(int index) => this.index = index;

    /// <summary>The words for <paramref name="locale"/> (<c>pt-BR</c>, <c>en</c>, <c>es</c>); pt-BR for anything else.</summary>
    public static ListCsvLanguage For(string? locale) => new(Math.Max(0, Locales.ToList().IndexOf(locale ?? "pt-BR")));

    public string Header(string key) => index >= 0 && Headers.TryGetValue(key, out var words) ? words[index] : key;

    public string Yes => index switch { 0 => "Sim", 1 => "Yes", 2 => "Sí", _ => "true" };

    public string No => index switch { 0 => "Não", 1 => "No", 2 => "No", _ => "false" };

    /// <summary>An enum value's label, keyed by the enum's full name (two modules may name an enum alike); its name when it has none.</summary>
    public string Label(Enum value)
    {
        var name = value.ToString();
        return index >= 0 && Values.TryGetValue($"{value.GetType().FullName}.{name}", out var words) ? words[index] : name;
    }

    /// <summary>Whether every key has its words (the export test checks each source's headers with it).</summary>
    public static bool Knows(string header) => Headers.ContainsKey(header);

    public static bool KnowsValue(Enum value) => Values.ContainsKey($"{value.GetType().FullName}.{value}");

    private static readonly Dictionary<string, string[]> Headers = new(StringComparer.Ordinal)
    {
        ["code"] = ["Código", "Code", "Código"],
        ["name"] = ["Nome", "Name", "Nombre"],
        ["name_en"] = ["Nome em inglês", "Name in English", "Nombre en inglés"],
        ["name_es"] = ["Nome em espanhol", "Name in Spanish", "Nombre en español"],
        ["trade_name"] = ["Nome fantasia", "Trade name", "Nombre comercial"],
        ["tax_id"] = ["CNPJ/CPF", "Tax ID (CNPJ/CPF)", "CNPJ/CPF"],
        ["stage"] = ["Fase", "Stage", "Etapa"],
        ["status"] = ["Situação", "Status", "Estado"],
        ["opened_on"] = ["Data de abertura", "Opened on", "Fecha de apertura"],
        ["open_issues"] = ["Pendências de cadastro", "Open data issues", "Pendientes de registro"],
        ["responsible_partner_initials"] = ["Sigla do sócio responsável", "Responsible partner initials", "Sigla del socio responsable"],
        ["responsible_partner"] = ["Sócio responsável", "Responsible partner", "Socio responsable"],
        ["client_group_code"] = ["Código do grupo econômico", "Client group code", "Código del grupo económico"],
        ["client_group"] = ["Grupo econômico", "Client group", "Grupo económico"],
        ["email"] = ["E-mail", "Email", "Correo electrónico"],
        ["phone"] = ["Telefone", "Phone", "Teléfono"],
        ["social_profile"] = ["Rede social", "Social profile", "Red social"],
        ["client_code"] = ["Código do cliente", "Client code", "Código del cliente"],
        ["client_name"] = ["Cliente", "Client", "Cliente"],
        ["number"] = ["Número", "Number", "Número"],
        ["title"] = ["Título", "Title", "Título"],
        ["active"] = ["Ativo", "Active", "Activo"],
        ["confidential"] = ["Sigiloso", "Confidential", "Confidencial"],
        ["time_entries_blocked"] = ["Horas bloqueadas", "Time entries blocked", "Horas bloqueadas"],
        ["expenses_blocked"] = ["Despesas bloqueadas", "Expenses blocked", "Gastos bloqueados"],
        ["requesting_professional_initials"] = ["Sigla do solicitante", "Requesting attorney initials", "Sigla del solicitante"],
        ["requesting_professional"] = ["Solicitante", "Requesting attorney", "Solicitante"],
        ["originating_professional_initials"] = ["Sigla do originador", "Originating attorney initials", "Sigla del originador"],
        ["originating_professional"] = ["Originador", "Originating attorney", "Originador"],
        ["reviewer_initials"] = ["Sigla do revisor", "Reviewer initials", "Sigla del revisor"],
        ["reviewer"] = ["Revisor", "Reviewer", "Revisor"],
        ["office_code"] = ["Código da unidade", "Office code", "Código de la oficina"],
        ["office"] = ["Unidade do escritório", "Office", "Oficina"],
        ["practice_area_code"] = ["Código da área", "Practice area code", "Código del área"],
        ["practice_area"] = ["Área jurídica", "Practice area", "Área jurídica"],
        ["practice_subarea_code"] = ["Código da subárea", "Practice subarea code", "Código de la subárea"],
        ["practice_subarea"] = ["Subárea jurídica", "Practice subarea", "Subárea jurídica"],
        ["practice_group_code"] = ["Código do grupo jurídico", "Practice group code", "Código del grupo jurídico"],
        ["practice_group"] = ["Grupo jurídico", "Practice group", "Grupo jurídico"],
        ["worked_on"] = ["Data", "Date", "Fecha"],
        ["professional"] = ["Profissional", "Timekeeper", "Profesional"],
        ["professional_name"] = ["Nome do profissional", "Timekeeper name", "Nombre del profesional"],
        ["matter_code"] = ["Caso", "Matter", "Asunto"],
        ["matter_number"] = ["Número do caso", "Matter number", "Número del asunto"],
        ["matter_title"] = ["Título do caso", "Matter title", "Título del asunto"],
        ["activity_type"] = ["Tipo de atividade", "Activity type", "Tipo de actividad"],
        ["minutes"] = ["Minutos", "Minutes", "Minutos"],
        ["narrative"] = ["Descrição", "Narrative", "Descripción"],
        ["billable"] = ["Faturável", "Billable", "Facturable"],
        ["billing_status"] = ["Situação de faturamento", "Billing status", "Estado de facturación"],
        ["reviewed"] = ["Revisado", "Reviewed", "Revisado"],
        ["approval_status"] = ["Aprovação", "Approval", "Aprobación"],
        ["approval_changed_by"] = ["Aprovado ou recusado por", "Approved or rejected by", "Aprobado o rechazado por"],
        ["approval_changed_at"] = ["Aprovado ou recusado em", "Approved or rejected at", "Aprobado o rechazado el"],
        ["ebilling_code_set"] = ["Tabela de códigos (e-billing)", "Code set (e-billing)", "Tabla de códigos (e-billing)"],
        ["ebilling_phase"] = ["Fase (e-billing)", "Phase (e-billing)", "Fase (e-billing)"],
        ["ebilling_task"] = ["Tarefa (e-billing)", "Task (e-billing)", "Tarea (e-billing)"],
        ["ebilling_activity"] = ["Atividade (e-billing)", "Activity (e-billing)", "Actividad (e-billing)"],
        ["purposes"] = ["Módulos", "Modules", "Módulos"],
        ["leaders_over_members"] = ["Direitos dos responsáveis sobre integrantes", "Leaders' rights over members", "Derechos de los responsables sobre los integrantes"],
        ["leaders_see_leaders"] = ["Responsáveis veem responsáveis", "Leaders see leaders", "Los responsables ven a los responsables"],
        ["leaders_over_leaders"] = ["Direitos dos responsáveis sobre responsáveis", "Leaders' rights over leaders", "Derechos de los responsables sobre los responsables"],
        ["leaders"] = ["Responsáveis", "Leaders", "Responsables"],
        ["members"] = ["Integrantes", "Members", "Integrantes"],
        ["updated_at"] = ["Alterado em", "Updated at", "Modificado el"],
        ["initials"] = ["Sigla", "Initials", "Sigla"],
        ["display_name"] = ["Nome de exibição", "Display name", "Nombre para mostrar"],
        ["bar_number"] = ["OAB", "Bar number", "Matrícula profesional"],
        ["login"] = ["Usuário", "User", "Usuario"],
        ["category_code"] = ["Código da categoria", "Category code", "Código de la categoría"],
        ["category"] = ["Categoria", "Category", "Categoría"],
        ["partner"] = ["Sócio", "Partner", "Socio"],
        ["daily_hours"] = ["Horas por dia", "Hours per day", "Horas por día"],
        ["started_on"] = ["Data de entrada", "Start date", "Fecha de ingreso"],
        ["left_on"] = ["Data de saída", "End date", "Fecha de salida"],
        ["entity"] = ["Cadastro", "Record type", "Registro"],
        ["problem"] = ["Problema", "Problem", "Problema"],
        ["legacy_id"] = ["ID no sistema anterior", "Legacy ID", "ID en el sistema anterior"],
        ["legacy_value"] = ["Valor no sistema anterior", "Legacy value", "Valor en el sistema anterior"],
        ["fee_type"] = ["Tipo de honorário", "Fee type", "Tipo de honorario"],
        ["currency"] = ["Moeda", "Currency", "Moneda"],
        ["method"] = ["Forma de cobrança", "Billing method", "Forma de cobro"],
        ["requested_at"] = ["Pedida em", "Requested at", "Solicitada el"],
        ["requested_by"] = ["Pedida por", "Requested by", "Solicitada por"],
        ["list"] = ["Lista", "List", "Lista"],
        ["filters"] = ["Filtros", "Filters", "Filtros"],
        ["full_tax_ids"] = ["CPF completo", "Full CPF", "CPF completo"],
        ["contacts"] = ["Contatos", "Contacts", "Contactos"],
        ["state"] = ["Situação", "Status", "Estado"],
        ["rows"] = ["Linhas", "Rows", "Filas"],
        ["started_at"] = ["Iniciada em", "Started at", "Iniciada el"],
        ["finished_at"] = ["Concluída em", "Finished at", "Terminada el"],
        ["error"] = ["Erro", "Error", "Error"],
        ["canceled_by"] = ["Cancelada por", "Canceled by", "Cancelada por"],
        ["record"] = ["Registro", "Record", "Registro"],
        ["link"] = ["Link", "Link", "Enlace"],
        ["raised_at"] = ["Aberta em", "Raised at", "Abierta el"],
        ["closed_at"] = ["Encerrada em", "Closed at", "Cerrada el"],
        ["closed_by"] = ["Encerrada por", "Closed by", "Cerrada por"],
        ["note"] = ["Observação", "Note", "Observación"],
        ["billable_minutes"] = ["Minutos faturáveis", "Billable minutes", "Minutos facturables"],
        ["country"] = ["País", "Country", "País"],
        ["municipality_code"] = ["Código do município (IBGE)", "Municipality code (IBGE)", "Código del municipio (IBGE)"],
        ["municipality"] = ["Município", "Municipality", "Municipio"],
        ["uf"] = ["UF", "State", "Estado"],
        ["billing_arrangement_codes"] = ["Códigos das regras de faturamento", "Billing arrangement codes", "Códigos de los acuerdos de facturación"],
        ["billing_arrangements"] = ["Regras de faturamento", "Billing arrangements", "Acuerdos de facturación"],
        ["arrangement_code"] = ["Código da regra", "Arrangement code", "Código del acuerdo"],
        ["arrangement_name"] = ["Regra de faturamento", "Billing arrangement", "Acuerdo de facturación"],
        ["item_kind"] = ["Tipo de lançamento", "Item kind", "Tipo de registro"],
        ["month"] = ["Mês", "Month", "Mes"],
        ["items"] = ["Lançamentos", "Items", "Registros"],
        ["opened_by"] = ["Aberta por", "Opened by", "Abierta por"],
        ["opened_at"] = ["Aberta em", "Opened at", "Abierta el"],
        ["dismiss_reason"] = ["Motivo do descarte", "Dismissal reason", "Motivo del descarte"],
    };

    private static readonly Dictionary<string, string[]> Values = new(StringComparer.Ordinal)
    {
        ["LegalDesk.Modules.Legal.Domain.ClientStage.Lead"] = ["Suspect", "Lead", "Sospechoso"],
        ["LegalDesk.Modules.Legal.Domain.ClientStage.Prospect"] = ["Prospect", "Prospect", "Prospecto"],
        ["LegalDesk.Modules.Legal.Domain.ClientStage.Active"] = ["Efetivo", "Active client", "Cliente activo"],
        ["LegalDesk.Modules.Legal.Domain.OpenStatus.Open"] = ["Em andamento", "Open", "En curso"],
        ["LegalDesk.Modules.Legal.Domain.OpenStatus.Closed"] = ["Encerrado", "Closed", "Cerrado"],
        ["LegalDesk.Modules.TimeExpense.Domain.BillingStatus.Unbilled"] = ["Pendente", "Unbilled", "Pendiente"],
        ["LegalDesk.Modules.TimeExpense.Domain.BillingStatus.Billed"] = ["Faturado", "Billed", "Facturado"],
        ["LegalDesk.Modules.TimeExpense.Domain.BillingStatus.WrittenOff"] = ["Write-off", "Written off", "Castigado"],
        ["LegalDesk.Modules.TimeExpense.Domain.ApprovalStatus.Pending"] = ["Aguardando revisão", "Pending review", "Pendiente de revisión"],
        ["LegalDesk.Modules.TimeExpense.Domain.ApprovalStatus.Approved"] = ["Aprovado", "Approved", "Aprobado"],
        ["LegalDesk.Modules.TimeExpense.Domain.ApprovalStatus.Rejected"] = ["Recusado", "Rejected", "Rechazado"],
        ["LegalDesk.Modules.TimeExpense.Domain.ProfessionalStatus.Active"] = ["Ativo", "Active", "Activo"],
        ["LegalDesk.Modules.TimeExpense.Domain.ProfessionalStatus.Inactive"] = ["Inativo", "Inactive", "Inactivo"],
        ["LegalDesk.Modules.Billing.Domain.ArrangementStatus.Ready"] = ["Pronta para faturar", "Ready to bill", "Listo para facturar"],
        ["LegalDesk.Modules.Billing.Domain.ArrangementStatus.Incomplete"] = ["Incompleta", "Incomplete", "Incompleto"],
        ["LegalDesk.Modules.Billing.Domain.ArrangementStatus.Inactive"] = ["Inativa", "Inactive", "Inactivo"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.Hourly"] = ["Hora", "Hourly", "Por hora"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.HourlyOverallCap"] = ["Hora – limite geral", "Hourly with an overall cap", "Por hora con tope general"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.HourlyInvoiceCap"] = ["Hora – limite por fatura", "Hourly with a per-invoice cap", "Por hora con tope por factura"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.FixedInstalments"] = ["Fixo – parcelado", "Flat fee in installments", "Honorario fijo en cuotas"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.Mixed"] = ["Fixo e hora – misto", "Flat fee plus hourly (mixed)", "Fijo más horas (mixto)"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.MinimumValue"] = ["Valor mínimo", "Minimum fee", "Valor mínimo"],
        ["LegalDesk.Modules.Billing.Domain.BillingMethod.NoCharge"] = ["Não cobrar", "No charge", "Sin cargo"],
        ["LegalDesk.Platform.Exports.Domain.ExportState.Queued"] = ["Na fila", "Queued", "En cola"],
        ["LegalDesk.Platform.Exports.Domain.ExportState.Running"] = ["Gerando", "Running", "Generando"],
        ["LegalDesk.Platform.Exports.Domain.ExportState.Ready"] = ["Pronta", "Ready", "Lista"],
        ["LegalDesk.Platform.Exports.Domain.ExportState.Failed"] = ["Falhou", "Failed", "Falló"],
        ["LegalDesk.Platform.Exports.Domain.ExportState.Canceled"] = ["Cancelada", "Canceled", "Cancelada"],
        ["LegalDesk.Platform.Exports.Domain.ExportState.Expired"] = ["Expirada", "Expired", "Vencida"],
        ["LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open"] = ["Aberta", "Open", "Abierta"],
        ["LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Resolved"] = ["Resolvida", "Resolved", "Resuelta"],
        ["LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Accepted"] = ["Aceita", "Accepted", "Aceptada"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.TimeEntries"] = ["Timesheet (horas)", "Time entries", "Registro de horas"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.Expenses"] = ["Despesas", "Expenses", "Gastos"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.Agenda"] = ["Agenda", "Calendar", "Agenda"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.Deadlines"] = ["Controle de prazos", "Deadlines", "Control de plazos"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.Vacation"] = ["Agendamento de férias", "Vacation approval", "Aprobación de vacaciones"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.Hr"] = ["RH", "HR", "RR. HH."],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.LegalTeam"] = ["Equipe jurídica (indicadores)", "Legal team (indicators)", "Equipo jurídico (indicadores)"],
        ["LegalDesk.Modules.Billing.Domain.BillingIssueState.Open"] = ["Aberta", "Open", "Abierta"],
        ["LegalDesk.Modules.Billing.Domain.BillingIssueState.Resolved"] = ["Resolvida", "Resolved", "Resuelta"],
        ["LegalDesk.Modules.Billing.Domain.BillingIssueState.Dismissed"] = ["Descartada", "Dismissed", "Descartada"],
        ["LegalDesk.Modules.Billing.Contracts.ItemKind.Fees"] = ["Honorários", "Fees", "Honorarios"],
        ["LegalDesk.Modules.Billing.Contracts.ItemKind.Services"] = ["Tabelado", "Flat-fee services", "Servicios tarifados"],
        ["LegalDesk.Modules.Billing.Contracts.ItemKind.Expenses"] = ["Despesas", "Expenses", "Gastos"],
        ["LegalDesk.Modules.Billing.Contracts.ItemKind.SuccessFees"] = ["Êxito", "Success fees", "Honorarios de éxito"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupRight.See"] = ["Visualizar", "View", "Ver"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupRight.Record"] = ["Incluir", "Record", "Registrar"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupRight.Change"] = ["Alterar", "Change", "Modificar"],
        ["LegalDesk.Modules.TimeExpense.Contracts.WorkGroupRight.Delete"] = ["Excluir", "Delete", "Eliminar"],
    };
}
