using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// The Clients list as an Export (ADR-0048 §2): the query string of <c>GET /api/clients</c>, the same filters and order, CPFs masked
/// unless the Profile has <c>clients.export-tax-ids</c> (ADR-0036 §8), and the main contacts only with <c>clients.export-contacts</c>.
/// </summary>
internal sealed class ClientExportSource(ClientService service) : IListExportSource
{
    public string Key => "clients";

    public string FileStem => "clientes";

    public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string> { ["pt-BR"] = "Clientes", ["en"] = "Clients", ["es"] = "Clientes" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var search = q.Text("search");
        var status = q.Enum<OpenStatus>("status");
        var stage = q.Enum<ClientStage>("stage");
        var kind = q.Enum<PersonKind>("kind");
        var withIssues = q.Boolean("withIssues");
        if (ClientService.PhoneFilterWithoutDigits(q.All("f")) is { } noDigits)
        {
            return ListExportPlan.Invalid([noDigits]);
        }

        if (!ClientService.Fields.TryParse(q.Text("sort"), ClientService.PhoneFilterDigits(q.All("f")), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        var full = actor.Can(Platform.Identity.Contracts.Permissions.ClientsExportTaxIds);
        // Searching, filtering or sorting by CPF needs seeing CPFs, on screen or in the file (persons.view-tax-ids, ADR-0036 §11).
        var seesCpfs = full || actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds);
        if (ClientService.TaxIdFieldProblems(criteria, seesCpfs) is { Count: > 0 } refused)
        {
            return ListExportPlan.Invalid(refused);
        }

        var contacts = actor.Can(Platform.Identity.Contracts.Permissions.ClientsExportContacts); // ADR-0035; personal data (LGPD)
        return new(await service.ExportAsync(new ClientQuery(search, status, stage, kind, null, 1, withIssues, seesCpfs), criteria, full, cancellationToken, contacts), [], full, contacts);
    }
}

/// <summary>The Matters list as an Export: the query string of <c>GET /api/matters</c>.</summary>
internal sealed class MatterExportSource(MatterService service) : IListExportSource
{
    public string Key => "matters";

    public string FileStem => "casos";

    public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string> { ["pt-BR"] = "Casos", ["en"] = "Matters", ["es"] = "Asuntos" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        // The Billing Arrangements' filter and columns only with billing-arrangements.view (billing-arrangements.md §7.1).
        var arrangements = actor.Can(Platform.Identity.Contracts.Permissions.BillingArrangementsView);
        var (others, reviewers, reviewerProblems) = MatterService.ReviewerFilters(q.All("f"));
        if (reviewerProblems.Count > 0)
        {
            return ListExportPlan.Invalid(reviewerProblems);
        }

        var (rest, ids, idProblems) = await service.ArrangementFiltersAsync(others, arrangements, cancellationToken);
        if (idProblems.Count > 0)
        {
            return ListExportPlan.Invalid(idProblems);
        }

        var matterQuery = new MatterQuery(q.Id("clientId"), q.Text("search"), q.Enum<OpenStatus>("status"), q.Boolean("active"), null, 1,
            q.Boolean("blocked"), q.Boolean("confidential"), q.Boolean("withIssues"), ids, reviewers,
            actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds));
        if (!MatterService.Fields.TryParse(q.Text("sort"), rest, out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(matterQuery, criteria, cancellationToken, arrangements), []);
    }
}

/// <summary>
/// A reference list (Escritórios, Áreas de atuação…) as an Export: <c>list=&lt;slug&gt;</c> plus the query string of
/// <c>GET /api/reference-lists/{list}</c>. A reference list holds a few hundred entries, so it is read whole.
/// </summary>
internal sealed class ReferenceListExportSource(ReferenceListService service) : IListExportSource
{
    public string Key => "reference-lists";

    public string FileStem => "tabelas-de-apoio";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Tabelas de apoio", ["en"] = "Reference lists", ["es"] = "Listas de referencia" };

    public IReadOnlyList<string> Permissions => [];

    public Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        if (!ReferenceLists.BySlug.TryGetValue(q.Text("list") ?? "", out var kind))
        {
            return Task.FromResult(ListExportPlan.Invalid([new ListProblem("list", "unknown-list", "There is no such reference list.")]));
        }

        var entries = new ReferenceEntryQuery(q.Text("search"), q.Boolean("active"), q.Id("practiceAreaId"), null, 1);
        return kind switch
        {
            ReferenceList.Office => PrepareAsync<Office>(q, entries, cancellationToken),
            ReferenceList.PracticeArea => PrepareAsync<PracticeArea>(q, entries, cancellationToken),
            ReferenceList.PracticeSubarea => PrepareAsync<PracticeSubarea>(q, entries, cancellationToken),
            ReferenceList.PracticeGroup => PrepareAsync<PracticeGroup>(q, entries, cancellationToken),
            _ => PrepareAsync<ClientGroup>(q, entries, cancellationToken),
        };
    }

    private async Task<ListExportPlan> PrepareAsync<T>(ListQueryString q, ReferenceEntryQuery entries, CancellationToken ct)
        where T : ReferenceListEntry, new()
    {
        if (!ReferenceListFields<T>.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(entries, criteria, ct), []);
    }
}
