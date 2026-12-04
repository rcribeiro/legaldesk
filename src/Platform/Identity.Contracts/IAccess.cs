using System.Security.Claims;

namespace LegalDesk.Platform.Identity.Contracts;

/// <summary>
/// What a signed-in User may do in the current Tenant (ADR-0036): their Profiles, the Active Profile and its Permissions.
/// Resolved once per request. Keycloak only says who the User is (and, with the <c>tenant-admin</c> realm role, that they
/// always hold the Administrator Profile); everything else is the Tenant's own data.
/// </summary>
public interface IAccess
{
    Task<AccessSnapshot> OfAsync(ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// The access <paramref name="login"/> has with <paramref name="profileId"/> as the Active Profile, outside their request (work
    /// the worker does as them, e.g. an Export, ADR-0048 §8). Null when the Tenant doesn't know the User or they no longer hold that
    /// Profile. The <c>tenant-admin</c> bootstrap is read as of the User's latest sign-in (it lives in Keycloak's token), never as it
    /// was when the work was asked for.
    /// </summary>
    Task<AccessSnapshot?> AsProfileAsync(string login, Guid profileId, CancellationToken cancellationToken);
}

/// <summary>
/// Records the signed-in User as the Tenant knows them: their row and what their token says, the <c>tenant-admin</c> role included,
/// as of this request (ADR-0036 §9). Called by <c>/api/me/access</c> and by any request that hands work to the worker to run as the
/// User (<see cref="IAccess.AsProfileAsync"/> reads that row), so an API client that never opened the web app is known too.
/// </summary>
public interface ISignIns
{
    /// <summary>Records the sign-in (a write only when something changed) and returns the User's access in this request.</summary>
    Task<AccessSnapshot> RecordAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}

/// <summary>A Profile as a User holds it.</summary>
public sealed record ProfileRef(Guid Id, string Name, string? BuiltInKey);

/// <summary>
/// The User's access in the Tenant. <see cref="Profiles"/> may be the Tenant's default Profile alone when nobody assigned
/// one (<see cref="DefaultOnly"/>); <see cref="ActiveProfile"/> is null only when the User holds none.
/// <see cref="ActsAsAdministrator"/>: the Active Profile is the Administrator (needed to grant or change privileged Profiles).
/// Immutable (Permissions is a frozen set): one snapshot is shared by every request that reads it from the access cache.
/// </summary>
public sealed record AccessSnapshot(
    string Login, ProfileRef? ActiveProfile, IReadOnlyList<ProfileRef> Profiles, IReadOnlySet<string> Permissions, bool DefaultOnly,
    bool ActsAsAdministrator = false)
{
    public static AccessSnapshot None(string login) => new(login, null, [], System.Collections.Frozen.FrozenSet<string>.Empty, false);

    public bool Has(string permission) => Permissions.Contains(permission);
}

/// <summary>Assigns built-in Profiles to Users outside a request (the demo Tenant's seed). Idempotent.</summary>
public interface IProfileAssignments
{
    /// <summary>Gives <paramref name="login"/> the built-in Profile <paramref name="builtInKey"/> if they don't hold it.</summary>
    Task AssignBuiltInAsync(string login, string builtInKey, string by, CancellationToken cancellationToken);
}

/// <summary>The keys of the Profiles every Tenant starts with (ADR-0036). The Tenant may rename or change any but the Administrator.</summary>
public static class BuiltInProfiles
{
    public const string Administrator = "administrator";
    public const string Partner = "partner";
    public const string Lawyer = "lawyer";
    public const string Paralegal = "paralegal";
    public const string Trainee = "trainee";
    public const string Secretary = "secretary";
    public const string BillingClerk = "billing-clerk";
    public const string ReadOnly = "read-only";

    /// <summary>Administrador de faturamento: keeps the billing registries (ADR-0036 §10).</summary>
    public const string BillingAdmin = "billing-admin";

    /// <summary>Administrador financeiro: keeps the finance registries (ADR-0036 §10).</summary>
    public const string FinanceAdmin = "finance-admin";

    /// <summary>Gerente jurídico (en: Practice group leader): quality-reviews everyone's time, no billing data (ADR-0036 §11).</summary>
    public const string PracticeGroupLeader = "practice-group-leader";

    /// <summary>Coordenador (en: Supervising attorney): approves and corrects the time of the team they lead (ADR-0036 §11).</summary>
    public const string Coordinator = "coordinator";

    /// <summary>Every built-in Profile key, the Administrator first.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Administrator, Partner, PracticeGroupLeader, Coordinator, Lawyer, Paralegal, Trainee, Secretary, BillingClerk, BillingAdmin, FinanceAdmin, ReadOnly];
}

/// <summary>The Tenant's known Users (those who opened the app, or were given Profiles), by sign-in name (ADR-0036 §9).</summary>
public interface IUserDirectory
{
    /// <summary>Which of <paramref name="logins"/> are known Users, as stored (trimmed, lower case).</summary>
    Task<IReadOnlySet<string>> KnownAsync(IReadOnlyCollection<string> logins, CancellationToken cancellationToken);

    /// <summary>The name and e-mail address in the User's last token (null until they sign in), e.g. to send a notification.</summary>
    Task<UserContact?> ContactAsync(string login, CancellationToken cancellationToken);

    /// <summary>
    /// The Users holding a Profile that grants <paramref name="permission"/> (or every Permission), and the sign-in Administrators, e.g. to tell the Users who keep
    /// a registry that it needs them; whether that Profile is active now doesn't matter. Lower-case sign-in names, in order.
    /// </summary>
    Task<IReadOnlyList<string>> HoldersOfAsync(string permission, CancellationToken cancellationToken);

    /// <summary>
    /// Which of <paramref name="logins"/> hold at least one Profile (as Active Profile or not) that grants any of
    /// <paramref name="anyOf"/>: their assigned Profiles, the Administrator through the sign-in bootstrap, or the default Profile
    /// when they hold none (unknown sign-ins too). For warnings such as "leaders who can't approve" (ADR-0036 §11).
    /// </summary>
    Task<IReadOnlySet<string>> MayEverAsync(IReadOnlyCollection<string> logins, IReadOnlyCollection<string> anyOf, CancellationToken cancellationToken);

    /// <summary>
    /// The known Users holding at least one Profile that grants any of <paramref name="anyOf"/> (assigned, the Administrator
    /// through the bootstrap, or the default Profile when they hold none). At most a few thousand Users: read at once.
    /// </summary>
    Task<IReadOnlySet<string>> HoldingAsync(IReadOnlyCollection<string> anyOf, CancellationToken cancellationToken);

    /// <summary>Which of <paramref name="logins"/> act only with the default Profile: no Profile given and no sign-in bootstrap (unknown sign-ins too).</summary>
    Task<IReadOnlySet<string>> DefaultOnlyAsync(IReadOnlyCollection<string> logins, CancellationToken cancellationToken);
}

public sealed record UserContact(string Login, string? Name, string? Email);
