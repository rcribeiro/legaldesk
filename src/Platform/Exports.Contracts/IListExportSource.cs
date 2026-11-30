using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Exports.Contracts;

/// <summary>
/// One list that can be exported (ADR-0048 §2), registered by the module that owns the list with
/// <see cref="ExportServiceCollectionExtensions.AddListExportSource{T}"/>. It is the list endpoint's own code behind an interface:
/// the same filters, visibility and masking for the screen, a small Export in the request and a large one in the worker.
/// </summary>
public interface IListExportSource
{
    /// <summary>The list's key, e.g. <c>clients</c>, <c>matters</c>, <c>time-entries</c>.</summary>
    string Key { get; }

    /// <summary>The start of the file name, in pt-BR as the screens name the list, e.g. <c>clientes</c>.</summary>
    string FileStem { get; }

    /// <summary>The list's name in each language (<c>pt-BR</c>, <c>en</c>, <c>es</c>), for My Exports and notifications.</summary>
    IReadOnlyDictionary<string, string> Names { get; }

    /// <summary>The Permissions any of which lets a User see the list; empty when every signed-in User does.</summary>
    IReadOnlyList<string> Permissions { get; }

    /// <summary>
    /// Parses <paramref name="query"/> (the list's query string) with the list's rules and returns the rows the list shows
    /// <paramref name="actor"/>, or the problems with the query. Counting is done here; the rows are read when written.
    /// </summary>
    Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken);
}

/// <summary>Who the Export is for: their sign-in name and the Permissions of the Active Profile the Export was requested with.</summary>
public sealed record ExportActor(string Login, IReadOnlySet<string> Permissions)
{
    public bool Can(string permission) => Permissions.Contains(permission);
}

/// <summary>
/// What a source prepared: the export, or the problems with the query (<see cref="Export"/> null). <paramref name="FullTaxIds"/>:
/// the file shows CPFs unmasked; <paramref name="Contacts"/>: the file has the Clients' main e-mail, phone and Social Profile
/// (<c>clients.export-contacts</c>). Both are recorded on the Export for the audit (ADR-0048 §9) and checked again by the worker.
/// </summary>
public sealed record ListExportPlan(ListExport? Export, IReadOnlyList<ListProblem> Problems, bool FullTaxIds = false, bool Contacts = false)
{
    public static ListExportPlan Invalid(IReadOnlyList<ListProblem> problems) => new(null, problems);
}

public static class ExportServiceCollectionExtensions
{
    public static IServiceCollection AddListExportSource<TSource>(this IServiceCollection services)
        where TSource : class, IListExportSource =>
        services.AddScoped<IListExportSource, TSource>();
}
