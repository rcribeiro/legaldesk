using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Indicators.Domain;

/// <summary>
/// One recorded Exchange Rate (glossary): "1 <see cref="FromCurrency"/> = <see cref="Rate"/> <see cref="ToCurrency"/>" on
/// <see cref="RateDate"/>, from one source. Unique per pair, day and source; never on the value (decision 37). Stored as
/// <c>numeric(28,10)</c>.
/// </summary>
public sealed class ExchangeRate : IVersioned
{
    public const int NoteMaxLength = 200;
    public const int BulletinMaxLength = 40;

    /// <summary>The most decimals a rate keeps (decision 37).</summary>
    public const int RateScale = 10;

    /// <summary>
    /// Digits a rate or an index value keeps: <c>numeric(28,10)</c>, 18 before the point. Widened from decision 37's 18 because SISJURI's
    /// <c>TABIND_M.VALOR</c> and <c>TABVAL_D.VALOR</c> are unconstrained NUMBERs (index-number series, high-nominal currencies; spec §6.1).
    /// </summary>
    public const int RatePrecision = 28;

    /// <summary>The largest rate or index value <see cref="RatePrecision"/> and <see cref="RateScale"/> hold.</summary>
    public const decimal MaxValue = 999_999_999_999_999_999.9999999999m;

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
