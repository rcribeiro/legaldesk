using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A Tenant's hourly rates per Category, in one Billing Currency, by month (glossary: Rate Table; ADR-0039;
/// docs/specs/rates-and-valuation.md). Its <see cref="Versions"/> each start in a month and last until the next one starts, like
/// Professional Periods (ADR-0033). A Matter uses a table through its Matter Rate Terms.
/// </summary>
public sealed class RateTable : IVersioned
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;

    private readonly List<RateTableVersion> _versions = [];

    private RateTable()
    {
        Code = Name = Currency = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Short code, unique per Tenant ignoring case (LegalDesk 12 <c>CAD_TABHONOR.SIGLA</c>, SISJURI <c>TABHONOR.TABELA</c>).</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    /// <summary>Billing Currency, ISO 4217; fixed once the table exists (its rates and every rule on it are in this currency).</summary>
    public string Currency { get; private set; }

    /// <summary>The Pre-load kept a placeholder for a legacy currency with no ISO code (<see cref="Domain.CurrencyCheck"/>).</summary>
    public CurrencyCheck CurrencyCheck { get; private set; }

    /// <summary>The Pre-load found a legacy currency with no ISO code; a table a User confirmed stays confirmed.</summary>
    internal void MarkCurrencyUnconfirmed()
    {
        if (CurrencyCheck == CurrencyCheck.None)
        {
            CurrencyCheck = CurrencyCheck.Unconfirmed;
        }
    }

    /// <summary>
    /// A User confirms the currency of a table the Pre-load flagged, keeping it or choosing another (validated by the caller): the only
    /// time a table's currency changes, since its rates were typed in the legacy currency all along.
    /// </summary>
    internal void ConfirmCurrency(string isoCode, string user, DateTimeOffset now)
    {
        Currency = isoCode;
        CurrencyCheck = CurrencyCheck.Confirmed;
        Touch(user, now);
    }

    /// <summary>An inactive table can't be chosen for new Matter Rate Terms or as a Client's default; Matters using it keep it.</summary>
    public bool Active { get; private set; }

    /// <summary>The month of the latest version (denormalised for the list's filter and sort).</summary>
    public DateOnly LatestVersionFrom { get; private set; }

    public IReadOnlyList<RateTableVersion> Versions => _versions;

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>rcr.tabhonor</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static RateTable Create(RateTableData data, string currency, DateOnly firstMonth, string user, DateTimeOffset now)
    {
        var table = new RateTable { Id = Guid.CreateVersion7(now), Currency = currency.Trim().ToUpperInvariant(), CreatedBy = user, CreatedAt = now };
        table.Update(data, user, now);
        table.SetVersion(firstMonth, [], user, now);
        return table;
    }

    /// <summary>
    /// The Pre-load's ISO code for a table it migrated (legacy <c>R</c> → BRL): the currency is fixed for Users, but a re-run maps a
    /// legacy code an earlier run kept. Rules and terms on the table are rebuilt by the same run in this currency.
    /// </summary>
    public void CurrencyFromPreload(string isoCode)
    {
        Currency = isoCode;
        if (CurrencyCheck == CurrencyCheck.Unconfirmed)
        {
            CurrencyCheck = CurrencyCheck.None;
        }
    }

    /// <summary>Applies already-validated header data (see RateTableService).</summary>
    public void Update(RateTableData data, string user, DateTimeOffset now)
    {
        Code = data.Code.Trim();
        Name = string.Join(' ', data.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        NameSearch = ListText.SearchKey(Name);
        Active = data.Active;
        Touch(user, now);
    }

    /// <summary>The version in force in <paramref name="month"/>: the latest one starting in or before it; null before the first.</summary>
    public RateTableVersion? VersionFor(DateOnly month)
    {
        var start = Months.Start(month);
        return _versions.Where(v => v.EffectiveFrom <= start).MaxBy(v => v.EffectiveFrom);
    }

    /// <summary>Creates or replaces the version starting in <paramref name="month"/> with these rates (already validated).</summary>
    public RateTableVersion SetVersion(DateOnly month, IReadOnlyCollection<CategoryRate> rates, string user, DateTimeOffset now)
    {
        var start = Months.Start(month);
        var version = _versions.FirstOrDefault(v => v.EffectiveFrom == start);
        if (version is null)
        {
            version = new RateTableVersion(Guid.CreateVersion7(now), Id, start);
            _versions.Add(version);
        }

        version.Replace(rates);
        LatestVersionFrom = _versions.Max(v => v.EffectiveFrom);
        Touch(user, now);
        return version;
    }

    /// <summary>Removes the version starting in <paramref name="month"/>; the previous one then lasts until the next. Never the last one.</summary>
    public RateTableVersion? RemoveVersion(DateOnly month, string user, DateTimeOffset now)
    {
        var version = _versions.FirstOrDefault(v => v.EffectiveFrom == Months.Start(month));
        if (version is null || _versions.Count == 1)
        {
            return null;
        }

        _versions.Remove(version);
        LatestVersionFrom = _versions.Max(v => v.EffectiveFrom);
        Touch(user, now);
        return version;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    /// <summary>Pre-load: drops every version before they are rebuilt from the legacy monthly snapshots.</summary>
    internal void ClearVersions() => _versions.Clear();

    private void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

/// <summary>The rates of a <see cref="RateTable"/> from a month on (until the next version starts).</summary>
public sealed class RateTableVersion
{
    private readonly List<RateTableRate> _rates = [];

    private RateTableVersion()
    {
    }

    internal RateTableVersion(Guid id, Guid tableId, DateOnly effectiveFrom)
    {
        Id = id;
        RateTableId = tableId;
        EffectiveFrom = effectiveFrom;
    }

    public Guid Id { get; private set; }
    public Guid RateTableId { get; private set; }

    /// <summary>The first day of the month the version starts in.</summary>
    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>
    /// A rate per Category. A Category without one has no value in this table for these months: its entries value at 0 and the
    /// Valuation check lists them (<c>no-rate-for-category</c>).
    /// </summary>
    public IReadOnlyList<RateTableRate> Rates => _rates;

    public decimal? RateFor(Guid categoryId) => _rates.FirstOrDefault(r => r.CategoryId == categoryId)?.Rate;

    internal void Replace(IReadOnlyCollection<CategoryRate> rates)
    {
        _rates.RemoveAll(r => !rates.Any(n => n.CategoryId == r.CategoryId));
        foreach (var rate in rates)
        {
            if (_rates.FirstOrDefault(r => r.CategoryId == rate.CategoryId) is { } existing)
            {
                existing.Rate = rate.Rate;
            }
            else
            {
                _rates.Add(new RateTableRate { CategoryId = rate.CategoryId, Rate = rate.Rate });
            }
        }
    }
}

/// <summary>One Category's hourly rate in a version. An exact decimal, never rounded (ADR-0039 §6).</summary>
public sealed class RateTableRate
{
    public Guid CategoryId { get; set; }
    public decimal Rate { get; set; }
}

public sealed record RateTableData(string Code, string Name, bool Active);

public sealed record CategoryRate(Guid CategoryId, decimal Rate);

/// <summary>The Matter's own hourly rate override (legacy tariff): none, a flat rate (<c>F</c> "Único") or a maximum (<c>L</c> "Limite").</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<HourlyTariff>))]
public enum HourlyTariff
{
    None,
    Flat,
    Maximum,
}

/// <summary>
/// A Matter's Rate Table and optional flat or maximum hourly rate from a month on, and whether a child Matter inherits its parent's
/// Rate Rules (glossary: Matter Rate Terms; ADR-0039). Rows of one Matter never start in the same month; each lasts until the next.
/// <see cref="MatterId"/> references Legal's matter (cross-module foreign key, ADR-0031).
/// </summary>
public sealed class MatterRateTerms : IVersioned
{
    private MatterRateTerms()
    {
        CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid MatterId { get; private set; }

    /// <summary>The first day of the month the terms start in.</summary>
    public DateOnly EffectiveFrom { get; private set; }

    public Guid RateTableId { get; private set; }
    public HourlyTariff HourlyTariff { get; private set; }

    /// <summary>The flat or maximum hourly rate, in the table's currency; null when <see cref="HourlyTariff"/> is None.</summary>
    public decimal? TariffAmount { get; private set; }

    /// <summary>A child Matter applies its parent's Rate Rules too (default yes; migrated child Matters no, ADR-0039 §2).</summary>
    public bool InheritParentRules { get; private set; }

    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static MatterRateTerms Create(Guid matterId, MatterRateTermsData data, string user, DateTimeOffset now)
    {
        var terms = new MatterRateTerms { Id = Guid.CreateVersion7(now), MatterId = matterId, CreatedBy = user, CreatedAt = now };
        terms.Update(data, user, now);
        return terms;
    }

    /// <summary>Applies already-validated data; a tariff amount is kept only with a tariff.</summary>
    public void Update(MatterRateTermsData data, string user, DateTimeOffset now)
    {
        EffectiveFrom = Months.Start(data.EffectiveFrom);
        RateTableId = data.RateTableId;
        HourlyTariff = data.HourlyTariff;
        TariffAmount = data.HourlyTariff == HourlyTariff.None ? null : data.TariffAmount;
        InheritParentRules = data.InheritParentRules;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    public bool SameAs(MatterRateTermsData data) =>
        EffectiveFrom == Months.Start(data.EffectiveFrom) && RateTableId == data.RateTableId && HourlyTariff == data.HourlyTariff
        && TariffAmount == (data.HourlyTariff == HourlyTariff.None ? null : data.TariffAmount) && InheritParentRules == data.InheritParentRules;

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}

public sealed record MatterRateTermsData(DateOnly EffectiveFrom, Guid RateTableId, HourlyTariff HourlyTariff, decimal? TariffAmount, bool InheritParentRules);

/// <summary>
/// A Client's default Rate Table, copied into the Matter Rate Terms of its new Matters (both legacy systems copy it,
/// <c>CasoCadastroFA.pas:747</c>); changing it never changes existing Matters. <see cref="ClientId"/> references Legal's client.
/// </summary>
public sealed class ClientRateDefault : IVersioned
{
    private ClientRateDefault()
    {
        UpdatedBy = "";
    }

    public Guid ClientId { get; private set; }
    public Guid RateTableId { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static ClientRateDefault Create(Guid clientId, Guid tableId, string user, DateTimeOffset now) =>
        new() { ClientId = clientId, RateTableId = tableId, UpdatedBy = user, UpdatedAt = now };

    public void Change(Guid tableId, string user, DateTimeOffset now)
    {
        RateTableId = tableId;
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

/// <summary>What a <see cref="RateChange"/> is about (ADR-0041 §8: every rate input is audited).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateSubject>))]
public enum RateSubject
{
    RateTable,
    MatterRateTerms,
    ClientRateDefault,
    RateRule,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateChangeKind>))]
public enum RateChangeKind
{
    Created,
    Updated,
    VersionSaved,
    VersionRemoved,
    Removed,
}

/// <summary>
/// One change of a rate input: who, when, and the values before and after, one per line as <c>field: before → after</c> with
/// field keys the screen translates (ADR-0041 §8, ADR-0031 §5). Append-only. <see cref="SubjectId"/> is the table, the Matter
/// (for its terms), the Client (for its default) or the Rate Rule.
/// </summary>
public sealed class RateChange
{
    public const int DetailMaxLength = 4000;

    private RateChange()
    {
        ChangedBy = "";
    }

    public Guid Id { get; private set; }
    public RateSubject Subject { get; private set; }
    public Guid SubjectId { get; private set; }
    public RateChangeKind Kind { get; private set; }

    /// <summary>The month a version or terms row starts in, when the change is about one.</summary>
    public DateOnly? Month { get; private set; }

    public string? Detail { get; private set; }
    public string ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static RateChange Record(RateSubject subject, Guid subjectId, RateChangeKind kind, DateOnly? month, string? detail, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Subject = subject,
        SubjectId = subjectId,
        Kind = kind,
        Month = month,
        Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Length > DetailMaxLength ? detail[..DetailMaxLength] : detail,
        ChangedBy = user,
        ChangedAt = now,
    };
}
