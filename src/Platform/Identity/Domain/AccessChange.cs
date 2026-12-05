namespace LegalDesk.Platform.Identity.Domain;

/// <summary>What changed in a Tenant's access (ADR-0036 §7).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AccessChangeKind>))]
public enum AccessChangeKind
{
    ProfileCreated,
    ProfileChanged,
    ProfileDeleted,
    UserProfilesChanged,
    ActiveProfileSwitched,
}

/// <summary>
/// One change to who may do what: a Profile created, changed or deleted, a User's Profiles changed, or a User switching
/// Profile. Append-only; Tenant Admins read it on the Profiles screen. It names Users by sign-in only.
/// </summary>
public sealed class AccessChange
{
    public const int DetailMaxLength = 4000;
    public const int SourceMaxLength = 100;

    private AccessChange()
    {
        ChangedBy = "";
    }

    public Guid Id { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string ChangedBy { get; private set; }

    public AccessChangeKind Kind { get; private set; }

    public Guid? ProfileId { get; private set; }

    /// <summary>The Profile's name at the time, so the history still reads after a rename or a delete.</summary>
    public string? ProfileName { get; private set; }

    /// <summary>The User whose Profiles changed, or who switched.</summary>
    public string? Login { get; private set; }

    /// <summary>What changed, e.g. <c>+time-entries.closed-matter -clients.edit</c> or <c>+Faturista -Advogado</c>.</summary>
    public string? Detail { get; private set; }

    /// <summary>Why the change happened when it wasn't a hand edit, e.g. <c>workflow-template:small-firm@1</c> (ADR-0059 §2); null otherwise.</summary>
    public string? Source { get; private set; }

    public static AccessChange Record(
        AccessChangeKind kind, string by, DateTimeOffset now, Guid? profileId = null, string? profileName = null, string? login = null, string? detail = null,
        string? source = null) => new()
        {
            Id = Guid.CreateVersion7(now),
            OccurredAt = now,
            ChangedBy = by,
            Kind = kind,
            ProfileId = profileId,
            ProfileName = profileName,
            Login = login,
            Detail = detail is { Length: > DetailMaxLength } ? detail[..(DetailMaxLength - 1)] + "…" : detail,
            Source = source is { Length: > SourceMaxLength } ? source[..SourceMaxLength] : source,
        };
}
