using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Indicators.Domain;

/// <summary>
/// A currency of the Tenant (docs/specs/billing-methods-m3b.md §3.5). <see cref="Code"/> is the key every other module stores; the
/// ISO 4217 code is what the PTAX import needs (null: rates only typed or migrated).
/// </summary>
public sealed class Currency : IVersioned
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;
    public const int SymbolMaxLength = 10;

    private Currency()
    {
        Code = Name = UpdatedBy = "";
    }

    public string Code { get; private set; }

    public string? IsoCode { get; private set; }

    public string Name { get; private set; }

    public string? Symbol { get; private set; }

    public int Decimals { get; private set; }

    public bool Active { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    public void IncrementVersion() => Version++;

    public static Currency Create(string code, string? isoCode, string name, string? symbol, int decimals, bool active, string by, DateTimeOffset at) =>
        new() { Code = code, IsoCode = isoCode, Name = name, Symbol = symbol, Decimals = decimals, Active = active, UpdatedBy = by, UpdatedAt = at };

    public void Change(string? isoCode, string name, string? symbol, int decimals, bool active, string by, DateTimeOffset at)
    {
        (IsoCode, Name, Symbol, Decimals, Active, UpdatedBy, UpdatedAt) = (isoCode, name, symbol, decimals, active, by, at);
    }

    public void ApplyLegacy(string source, string id) => (LegacySource, LegacyId) = (source, id);
}
