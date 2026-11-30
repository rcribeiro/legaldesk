using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Dashboard.Domain;

/// <summary>
/// One User's Home Dashboard for one of their Profiles (glossary: Home Dashboard; ADR-0040 §4): the Widgets in order, each
/// with its size and settings. Widgets the User can no longer see stay here, hidden, so they come back with the Permission.
/// </summary>
public sealed class HomeDashboardLayout : IVersioned
{
    private HomeDashboardLayout()
    {
        UserLogin = CreatedBy = UpdatedBy = "";
        Widgets = [];
    }

    public Guid Id { get; private set; }

    /// <summary>The signed-in User (the token's user name, lower case).</summary>
    public string UserLogin { get; private set; }

    /// <summary>The Profile this arrangement belongs to (Identity's <c>profile</c>).</summary>
    public Guid ProfileId { get; private set; }

    public List<LayoutWidget> Widgets { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on save; 0 means "the Profile default, never saved".</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static HomeDashboardLayout Create(string login, Guid profileId, IReadOnlyList<LayoutWidget> widgets, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        UserLogin = login,
        ProfileId = profileId,
        Widgets = [.. widgets],
        CreatedBy = login,
        CreatedAt = now,
        UpdatedBy = login,
        UpdatedAt = now,
        Version = 1,
    };

    public void Replace(IReadOnlyList<LayoutWidget> widgets, DateTimeOffset now)
    {
        Widgets = [.. widgets];
        UpdatedBy = UserLogin;
        UpdatedAt = now;
    }
}

/// <summary>A Widget on a Home Dashboard: its key, size and settings (only the names and values the Widget declares).</summary>
public sealed record LayoutWidget(string Key, WidgetSize Size, IReadOnlyDictionary<string, string>? Settings = null);
