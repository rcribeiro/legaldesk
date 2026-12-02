using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>The Tenant's currencies (<see cref="ICurrencies"/>; docs/specs/billing-methods-m3b.md §3.5).</summary>
internal sealed class CurrencyService(IndicatorsDbContext db, TimeProvider clock, IDataIssues dataIssues) : ICurrencies
{
    public async Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken) =>
        await db.Currencies.AsNoTracking().OrderBy(c => c.Code)
            .Select(c => new CurrencyInfo(c.Code, c.IsoCode, c.Name, c.Symbol, c.Decimals, c.Active)).ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<string>> ActiveIsoCodesAsync(CancellationToken cancellationToken) =>
        (await db.Currencies.AsNoTracking().Where(c => c.Active && c.IsoCode != null && c.Code == c.IsoCode).Select(c => c.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

    public async Task<IReadOnlyDictionary<string, CurrencyInfo>> ByLegacyKeyAsync(string legacySource, CancellationToken cancellationToken) =>
        await db.Currencies.AsNoTracking().Where(c => c.LegacySource == legacySource && c.LegacyId != null)
            .Select(c => new { c.LegacyId, Info = new CurrencyInfo(c.Code, c.IsoCode, c.Name, c.Symbol, c.Decimals, c.Active) })
            .ToDictionaryAsync(c => c.LegacyId!, c => c.Info, StringComparer.Ordinal, cancellationToken);

    public async Task<List<LegacyCurrencyMatching.Candidate>> MatchingCandidatesAsync(CancellationToken cancellationToken) =>
        (await db.Currencies.AsNoTracking().Select(c => new { c.Code, c.IsoCode, c.LegacySource, c.LegacyId, c.UpdatedBy }).ToListAsync(cancellationToken))
            .Select(c => new LegacyCurrencyMatching.Candidate
            {
                Code = c.Code,
                IsoCode = c.IsoCode,
                LegacySource = c.LegacySource,
                LegacyId = c.LegacyId,
                ChangedByTenant = c.UpdatedBy is not ("system" or LegacyCurrencyMatching.Actor),
            }).ToList();

    public Task<Currency?> GetAsync(string code, CancellationToken cancellationToken) =>
        db.Currencies.AsNoTracking().SingleOrDefaultAsync(c => c.Code == code, cancellationToken);

    /// <summary>Adds a currency, or changes one (with its version) when <paramref name="version"/> is given.</summary>
    public async Task<Outcome<Currency>> SaveAsync(
        string? code, int? version, string? isoCode, string? name, string? symbol, int? decimals, bool? active, string by, CancellationToken cancellationToken)
    {
        var problems = new List<FieldProblem>();
        var key = code?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > Currency.CodeMaxLength)
        {
            problems.Add(new("code", string.IsNullOrEmpty(key) ? "required" : "too-long", $"A code of up to {Currency.CodeMaxLength} characters is required."));
        }

        var iso = string.IsNullOrWhiteSpace(isoCode) ? null : isoCode.Trim().ToUpperInvariant();
        if (iso is not null && (iso.Length != 3 || !iso.All(char.IsAsciiLetterUpper)))
        {
            problems.Add(new("isoCode", "invalid-iso", "An ISO 4217 code has three letters."));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > Currency.NameMaxLength)
        {
            problems.Add(new("name", string.IsNullOrWhiteSpace(name) ? "required" : "too-long", $"A name of up to {Currency.NameMaxLength} characters is required."));
        }

        if (symbol is { Length: > Currency.SymbolMaxLength })
        {
            problems.Add(new("symbol", "too-long", $"At most {Currency.SymbolMaxLength} characters."));
        }

        if (decimals is < 0 or > 4)
        {
            problems.Add(new("decimals", "out-of-range", "Between 0 and 4."));
        }

        if (problems.Count > 0)
        {
            return Outcome<Currency>.Invalid(problems);
        }

        var now = clock.GetUtcNow();
        var existing = await db.Currencies.SingleOrDefaultAsync(c => c.Code == key, cancellationToken);
        if (version is null)
        {
            if (existing is not null)
            {
                return Outcome<Currency>.Invalid([new("code", "duplicate-code", "Another currency has this code.")]);
            }

            existing = Currency.Create(key!, iso, name!.Trim(), symbol, decimals ?? 2, active ?? true, by, now);
            db.Currencies.Add(existing);
            db.Changes.Add(IndicatorChange.Of("currency", key!, null, iso, by, now));
        }
        else
        {
            if (existing is null)
            {
                return Outcome<Currency>.Missing();
            }

            if (existing.Version != version)
            {
                return Outcome<Currency>.Conflict();
            }

            db.Changes.Add(IndicatorChange.Of("currency", key!, $"{existing.IsoCode} {existing.Active}", $"{iso} {active ?? existing.Active}", by, now));
            existing.Change(iso, name!.Trim(), symbol, decimals ?? existing.Decimals, active ?? existing.Active, by, now);
        }

        try
        {
            await IndicatorChanges.SaveAsync(db, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Currency>.Conflict();
        }

        if (existing.IsoCode is not null)
        {
            // A migrated currency without an ISO code now has one (Data Issue currency-iso-unknown, spec §6.1).
            await dataIssues.ResolveAsync(IndicatorsDataIssues.Currency, IndicatorsDataIssues.CurrencyRecordId(existing.Code), [IndicatorsDataIssues.IsoUnknown], by, cancellationToken);
        }

        return Outcome<Currency>.Ok(existing);
    }
}
