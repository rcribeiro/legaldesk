namespace LegalDesk.Platform.Configuration.Domain;

/// <summary>
/// One Tenant Setting changed by a published configuration version (ADR-0044): its value before and after, as JSON, null
/// meaning "the default". Written for every settings change (the settings screen, an explicit rollback with settings, the
/// Pre-load), never edited.
/// </summary>
public sealed class TenantSettingChange
{
    private TenantSettingChange()
    {
        Key = ChangedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The configuration version that made the change.</summary>
    public int VersionNumber { get; private set; }

    public string Key { get; private set; }
    public string? OldValue { get; private set; }
    public string? NewValue { get; private set; }
    public string ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static TenantSettingChange Create(int version, string key, string? oldValue, string? newValue, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        VersionNumber = version,
        Key = key,
        OldValue = oldValue,
        NewValue = newValue,
        ChangedBy = user,
        ChangedAt = now,
    };
}
