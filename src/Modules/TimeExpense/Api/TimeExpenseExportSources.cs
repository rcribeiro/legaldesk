using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Time entries as an Export (ADR-0048 §2): the query string of <c>GET /api/time-entries</c>, and the same visibility: one's own
/// time and their Work Groups' team without <c>time-entries.view-all</c>; <c>team=true</c> narrows to them (ADR-0043).
/// </summary>
internal sealed class TimeEntryExportSource(TimeEntryService service) : IListExportSource
{
    public string Key => "time-entries";

    public string FileStem => "lancamentos";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Lançamentos de horas", ["en"] = "Time entries", ["es"] = "Registros de horas" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var entries = new TimeEntryQuery(q.Id("professionalId"), q.Id("matterId"), q.Id("clientId"), q.Date("from"), q.Date("to"), q.Boolean("withIssues"), null, 1,
            q.Boolean("team"));
        if (!TimeEntryService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        var who = new Actor(actor.Login, [], actor.Permissions);
        if (await service.BillableFieldProblemsAsync(criteria, who, cancellationToken) is { Count: > 0 } hidden)
        {
            return ListExportPlan.Invalid(hidden);
        }

        return new(await service.ExportAsync(entries, criteria, who, cancellationToken), []);
    }
}

/// <summary>Professionals as an Export: the query string of <c>GET /api/professionals</c>; never the CPF.</summary>
internal sealed class ProfessionalExportSource(ProfessionalService service) : IListExportSource
{
    public string Key => "professionals";

    public string FileStem => "profissionais";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Profissionais", ["en"] = "Timekeepers", ["es"] = "Profesionales" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var professionals = new ProfessionalQuery(q.Text("search"), q.Enum<ProfessionalStatus>("status"), q.Id("categoryId"), q.Boolean("partner"),
            q.Boolean("withLogin"), q.Boolean("withIssues"), 1, 1);
        if (!ProfessionalService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        var seesTaxIds = actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds);
        return new(await service.ExportAsync(professionals, criteria, seesTaxIds, cancellationToken), []);
    }
}

/// <summary>Work Groups as an Export: the query string of <c>GET /api/work-groups</c> (docs/specs/work-groups.md).</summary>
internal sealed class WorkGroupExportSource(WorkGroupService service) : IListExportSource
{
    public string Key => "work-groups";

    public string FileStem => "grupos-de-trabalho";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Grupos de trabalho", ["en"] = "Work groups", ["es"] = "Grupos de trabajo" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var groups = new WorkGroupQuery(q.Text("search"), q.Boolean("active"), q.Enum<LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose>("purpose"), 1, 1);
        if (!WorkGroupService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(groups, criteria, cancellationToken), []);
    }
}

/// <summary>Administração › Termos de substituição as a CSV (docs/specs/timesheet-productivity.md §3.8): the admin list's filters and order.</summary>
internal sealed class NarrativeShortcutExportSource(NarrativeShortcutService service) : IListExportSource
{
    public string Key => "narrative-shortcuts";

    public string FileStem => "termos-de-substituicao";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Termos de substituição", ["en"] = "Text shortcuts", ["es"] = "Atajos de texto" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.ConfigurationManage];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        if (!NarrativeShortcutService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(criteria, cancellationToken), []);
    }
}
