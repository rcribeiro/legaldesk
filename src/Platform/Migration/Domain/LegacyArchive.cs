namespace LegalDesk.Platform.Migration.Domain;

/// <summary>
/// One legacy row, every column, exactly as it was (ADR-0029). Not part of the domain model: features never read it for
/// business logic. <see cref="Data"/> is a JSON object of column → text (or null); binaries are <c>blob:sha256:{hex}:{bytes}</c>
/// references to object storage.
/// </summary>
public sealed class LegacyArchiveRow
{
    public Guid Id { get; init; }
    public required string SourceSchema { get; init; }
    public required string SourceTable { get; init; }

    /// <summary>The primary key value(s), joined with <c>|</c>; <c>row:{hash}</c> for tables without a primary key.</summary>
    public required string LegacyKey { get; init; }

    public required string Data { get; set; }
    public required string RowHash { get; set; }
    public Guid RunId { get; set; }
    public DateTimeOffset ArchivedAt { get; set; }

    /// <summary>Set when a later run no longer finds the row in the legacy database (the row is kept).</summary>
    public DateTimeOffset? DeletedInSourceAt { get; set; }
}

/// <summary>One archive run: when, and its per-table summary (counts and coverage, as JSON), shown in the Migration Report.</summary>
public sealed class LegacyArchiveRun
{
    public Guid Id { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Summary { get; set; } = "{}";
}
