using System.Text.Json.Serialization;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Platform.Configuration.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<ConfigurationStatus>))]
public enum ConfigurationStatus
{
    /// <summary>Being edited by Tenant Admins; at most one per Tenant.</summary>
    Draft,
    /// <summary>What the product uses now; at most one per Tenant.</summary>
    Published,
    /// <summary>Published earlier; kept as history and for rollback.</summary>
    Superseded,
}

/// <summary>
/// One version of a Tenant's configuration (ADR-0019). A draft gets a number when it is published; published versions
/// are never edited, so history and rollback are exact.
/// </summary>
public sealed class ConfigurationVersion
{
    private ConfigurationVersion()
    {
        Document = ConfigurationDocument.Empty;
        CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>1, 2, 3… assigned on publish; null for a draft.</summary>
    public int? Number { get; private set; }

    public ConfigurationStatus Status { get; private set; }

    /// <summary>
    /// "draft" or "published" while the version is current, null once superseded. A plain unique index on it allows one
    /// draft and one published version per Tenant on both PostgreSQL and Oracle (no filtered index needed, ADR-0026).
    /// </summary>
    public string? CurrentSlot { get; private set; }

    public ConfigurationDocument Document { get; private set; }

    /// <summary>The published version a draft started from (0 if none), to detect publishing over someone else's work.</summary>
    public int BasedOn { get; private set; }

    /// <summary>Increments on every draft save; a save must name the revision it edited (optimistic concurrency).</summary>
    public int Revision { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string? PublishedBy { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public string? Comment { get; private set; }

    public static ConfigurationVersion NewDraft(ConfigurationDocument document, int basedOn, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Status = ConfigurationStatus.Draft,
        CurrentSlot = "draft",
        Document = document,
        BasedOn = basedOn,
        Revision = 1,
        CreatedBy = user,
        CreatedAt = now,
        UpdatedBy = user,
        UpdatedAt = now,
    };

    public void Edit(ConfigurationDocument document, string user, DateTimeOffset now)
    {
        EnsureStatus(ConfigurationStatus.Draft);
        Document = document;
        Revision++;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    public void Publish(int number, string user, DateTimeOffset now, string? comment)
    {
        EnsureStatus(ConfigurationStatus.Draft);
        Status = ConfigurationStatus.Published;
        CurrentSlot = "published";
        Number = number;
        PublishedBy = user;
        PublishedAt = now;
        Comment = comment;
    }

    public void Supersede()
    {
        EnsureStatus(ConfigurationStatus.Published);
        Status = ConfigurationStatus.Superseded;
        CurrentSlot = null;
    }

    private void EnsureStatus(ConfigurationStatus expected)
    {
        if (Status != expected)
        {
            throw new InvalidOperationException($"Configuration version is {Status}, expected {expected}.");
        }
    }
}
