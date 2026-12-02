using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Indicators.Domain;

/// <summary>Where an index's values come from.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<IndexSource>))]
public enum IndexSource
{
    /// <summary>Imported monthly from the Banco Central's SGS series <see cref="CorrectionIndex.SeriesCode"/>.</summary>
    BcbSgs,

    /// <summary>Typed by the Tenant (or brought by the Pre-load).</summary>
    Tenant,
}

/// <summary>A Correction Index (glossary): a series with a value per month, by which fixed amounts are corrected.</summary>
public sealed class CorrectionIndex : IVersioned
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;

    private CorrectionIndex()
    {
        Code = Name = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public CorrectionIndexKind Kind { get; private set; }

    public IndexSource Source { get; private set; }

    /// <summary>The SGS series (433 IPCA, 188 INPC, 189 IGP-M, 190 IGP-DI) when <see cref="Source"/> is <see cref="IndexSource.BcbSgs"/>.</summary>
    public int? SeriesCode { get; private set; }

    public bool Active { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    public void IncrementVersion() => Version++;

    public static CorrectionIndex Create(string code, string name, CorrectionIndexKind kind, IndexSource source, int? seriesCode, string by, DateTimeOffset at) => new()
    {
        Id = Guid.CreateVersion7(),
        Code = code,
        Name = name,
        Kind = kind,
        Source = source,
        SeriesCode = seriesCode,
        Active = true,
        UpdatedBy = by,
        UpdatedAt = at,
    };

    public void Change(string name, CorrectionIndexKind kind, bool active, string by, DateTimeOffset at) =>
        (Name, Kind, Active, UpdatedBy, UpdatedAt) = (name, kind, active, by, at);

    public void ApplyLegacy(string source, string id) => (LegacySource, LegacyId) = (source, id);
}

/// <summary>One month's value of a <see cref="CorrectionIndex"/> (key: index and the month's first day).</summary>
public sealed class CorrectionIndexValue
{
    public const int NoteMaxLength = 200;

    private CorrectionIndexValue()
    {
        UpdatedBy = "";
    }

    public Guid IndexId { get; private set; }

    public DateOnly Month { get; private set; }

    public decimal Value { get; private set; }

    /// <summary>Where the value came from: <c>sgs</c>, <c>tenant</c> or <c>legacy</c>.</summary>
    public string Origin { get; private set; } = "";

    public string? Note { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static CorrectionIndexValue Create(Guid indexId, DateOnly month, decimal value, string origin, string? note, string by, DateTimeOffset at) => new()
    {
        IndexId = indexId,
        Month = IndexSeries.Month(month),
        Value = value,
        Origin = origin,
        Note = note,
        UpdatedBy = by,
        UpdatedAt = at,
    };

    public void Change(decimal value, string origin, string? note, string by, DateTimeOffset at) =>
        (Value, Origin, Note, UpdatedBy, UpdatedAt) = (value, origin, note, by, at);
}

/// <summary>
/// One change to the Tenant's rates or index values (who, when, before and after; spec §3.5 "every change is a history row"), and
/// the stamp the change bumps: <see cref="IndicatorStamp"/>.
/// </summary>
public sealed class IndicatorChange
{
    private IndicatorChange()
    {
        Kind = Subject = ChangedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary><c>exchange-rate</c>, <c>index-value</c>, <c>currency</c> or <c>index</c>.</summary>
    public string Kind { get; private set; }

    /// <summary>What changed, e.g. <c>USD→BRL 2027-03-09 Tenant</c> or <c>IPCA 2026-12</c>.</summary>
    public string Subject { get; private set; }

    public string? Before { get; private set; }

    public string? After { get; private set; }

    public string ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public static IndicatorChange Of(string kind, string subject, string? before, string? after, string by, DateTimeOffset at) => new()
    {
        Id = Guid.CreateVersion7(),
        Kind = kind,
        Subject = subject,
        Before = before,
        After = after,
        ChangedBy = by,
        ChangedAt = at,
    };
}

/// <summary>The Tenant's one row whose <see cref="Value"/> grows with every change to rates or index values (cache keys).</summary>
public sealed class IndicatorStamp
{
    public const int SingleId = 1;

    public int Id { get; private set; } = SingleId;

    public long Value { get; private set; }

    public void Bump() => Value++;
}
