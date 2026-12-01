namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Read access to Matters for the modules that record work against them (ADR-0031 §4), e.g. Time Entries in
/// Time &amp; Expense. A foreign key proves a Matter exists; whether it is closed or has time entries blocked is read here.
/// Matters are created and changed only through Legal's own API.
/// </summary>
public interface IMatterDirectory
{
    /// <summary>The Matters with these ids, with their Client's code and name.</summary>
    Task<IReadOnlyDictionary<Guid, MatterSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The ids of a Client's Matters (to filter records by Client).</summary>
    Task<IReadOnlyList<Guid>> IdsOfClientAsync(Guid clientId, CancellationToken cancellationToken);

    /// <summary>The ids of several Clients' Matters, in one query per 500 Clients.</summary>
    Task<IReadOnlyList<Guid>> IdsOfClientsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken);

    /// <summary>The ids of every Matter (the Coverage Check's repair pass: a few hundred thousand ids at most).</summary>
    Task<IReadOnlyList<Guid>> AllIdsAsync(CancellationToken cancellationToken);

    /// <summary>Pre-load: the Matters migrated from these legacy rows (source <c>ldesk.cad_caso</c>), by legacy ID.</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken);
}

/// <summary>
/// A Matter as other modules see it. <paramref name="ClosedOn"/> is set while the Matter is closed; <paramref name="Active"/>
/// false only hides it from pickers. <paramref name="ParentMatterId"/> is the legal Parent Matter (ADR-0024; Rate Rules inherit along it, ADR-0039 §2). <paramref name="Code"/> is the Matter Code (ADR-0049), how every screen writes the Matter.
/// </summary>
public sealed record MatterSummary(
    Guid Id, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, bool Closed, DateOnly? ClosedOn,
    bool TimeEntriesBlocked, bool Active, DateOnly OpenedOn = default, string Code = "", Guid? ParentMatterId = null);
