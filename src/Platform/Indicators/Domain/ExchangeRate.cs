using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Indicators.Domain;

/// <summary>
/// One recorded Exchange Rate (glossary): "1 <see cref="FromCurrency"/> = <see cref="Rate"/> <see cref="ToCurrency"/>" on
/// <see cref="RateDate"/>, from one source. Unique per pair, day and source; never on the value (decision 37). Stored as
/// <c>numeric(18,10)</c>.
/// </summary>
public sealed class ExchangeRate : IVersioned
{
    public const int NoteMaxLength = 200;
    public const int BulletinMaxLength = 40;

    /// <summary>The most decimals a rate keeps (<c>numeric(18,10)</c>, decision 37).</summary>
    public const int RateScale = 10;

    private ExchangeRate()
    {
        FromCurrency = ToCurrency = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    public string FromCurrency { get; private set; }

    public string ToCurrency { get; private set; }

    public DateOnly RateDate { get; private set; }

    public decimal Rate { get; private set; }

    public ExchangeRateSource Source { get; private set; }

    public string? Bulletin { get; private set; }

    public string? Note { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    public void IncrementVersion() => Version++;

    public static ExchangeRate Create(
        string from, string to, DateOnly day, decimal rate, ExchangeRateSource source, string? bulletin, string? note, string by, DateTimeOffset at) => new()
        {
            Id = Guid.CreateVersion7(),
            FromCurrency = from,
            ToCurrency = to,
            RateDate = day,
            Rate = rate,
            Source = source,
            Bulletin = bulletin,
            Note = note,
            UpdatedBy = by,
            UpdatedAt = at,
        };

    public void Change(decimal rate, string? note, string by, DateTimeOffset at) => (Rate, Note, UpdatedBy, UpdatedAt) = (rate, note, by, at);

    public void ApplyLegacy(string source, string id) => (LegacySource, LegacyId) = (source, id);
}
