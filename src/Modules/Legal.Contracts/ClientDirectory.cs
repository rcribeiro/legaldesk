namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Read access to Clients for other modules (ADR-0031 §4), e.g. a Tenant Setting that names a Client (ADR-0044). Clients are
/// created and changed only through Legal's own API.
/// </summary>
public interface IClientDirectory
{
    /// <summary>The Clients with these ids.</summary>
    Task<IReadOnlyDictionary<Guid, ClientSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The Clients of these Persons (a renamed Person's Clients).</summary>
    Task<IReadOnlyList<ClientSummary>> OfPersonsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken);

    /// <summary>Pre-load: the Clients migrated from these legacy rows (source <see cref="LegalLegacySources.Client"/>), by legacy ID.</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken);
}

/// <summary>
/// A Client as other modules see it: its code, its Person's name and its Person (e.g. a new arrangement's default Payor), and its
/// Responsible Partner (a Pre-bill section's reviewer when nothing before it gives one, ADR-0060; filled by <c>GetAsync</c>).
/// </summary>
public sealed record ClientSummary(Guid Id, string Code, string Name, Guid PersonId, Guid? ResponsiblePartnerId = null);
