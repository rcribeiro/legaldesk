namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// How a Matter gets billed, decided by the module that owns Billing Arrangements (ADR-0045 §2, §4). Legal calls it, the
/// way it calls <see cref="IPersonsMergedHandler"/>: Payors and their billing addresses no longer live on the Matter.
/// </summary>
public interface IMatterBillingSetup
{
    /// <summary>
    /// A Matter was created in the app (and saved): it gets its own Billing Arrangement covering every kind of item from its
    /// opening month, with the Client's Person paying 100% at <see cref="NewMatter.ClientMainAddressId"/>.
    /// </summary>
    Task OnMatterCreatedAsync(NewMatter matter, string user, CancellationToken cancellationToken);

    /// <summary>
    /// Pre-load: migrated Matters (already saved) and the Payor the legacy gave each. Re-runnable: each Matter's own arrangement
    /// is matched by the Matter's legacy key, and its Payors are replaced by the legacy one.
    /// </summary>
    Task SyncMigratedMattersAsync(IReadOnlyList<MigratedMatter> matters, CancellationToken cancellationToken);
}

/// <summary>
/// A Matter just created, with what its own Billing Arrangement copies from it and its Client. <paramref name="Code"/>: its
/// Matter Code (ADR-0049), which names the arrangement.
/// </summary>
public sealed record NewMatter(
    Guid MatterId, string Number, string Title, DateOnly OpenedOn, Guid ClientId, Guid ClientPersonId, Guid? ClientMainAddressId, string Code = "");

/// <summary>A migrated Matter, its legacy key and the Payor resolved from the legacy (at 100%).</summary>
public sealed record MigratedMatter(
    Guid MatterId, string Number, string Title, DateOnly OpenedOn, Guid ClientId, string LegacySource, string LegacyId, Guid PayorPersonId, Guid? PayorAddressId,
    string Code = "");

/// <summary>
/// What other modules know about a Person's roles that Legal's own screens show (ADR-0031 §4): the module that holds
/// Payors answers for them.
/// </summary>
public interface IPersonRoleReferences
{
    /// <summary>For each of these Persons, how many Billing Arrangements it pays (Persons that pay none are left out).</summary>
    Task<IReadOnlyDictionary<Guid, int>> PayorCountsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken);

    /// <summary>
    /// When one of these addresses of the Person is a Payor's billing address, a sentence naming where (to refuse removing it
    /// with a clear reason); null when none is used.
    /// </summary>
    Task<string?> DescribeAddressUseAsync(Guid personId, IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);
}

/// <summary>
/// The Data Issues the Pre-load raises on a migrated Matter about its legacy Payor (docs/specs/migration-clients-matters.md).
/// Payors live on the Billing Arrangement now (ADR-0045 §4), so saving the Matter's own arrangement with valid Payors resolves them.
/// </summary>
public static class MatterPayorIssues
{
    /// <summary>The Data Issues entity of Matters.</summary>
    public const string Entity = "matter";

    public const string FallbackToClient = "payor-fallback-to-client";
    public const string ContactAddressOfOtherPerson = "payor-contact-address-of-other-person";
    public const string AddressNotFound = "payor-address-not-found";

    /// <summary>The legacy had the same Person twice as a Payor of the Matter; both rows were migrated (raised by Billing's migration).</summary>
    public const string Duplicate = "payor-duplicate";

    public static IReadOnlyList<string> Codes { get; } = [FallbackToClient, ContactAddressOfOtherPerson, AddressNotFound, Duplicate];
}
