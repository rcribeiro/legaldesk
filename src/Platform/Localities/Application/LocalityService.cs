using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Localities.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Localities.Application;

/// <summary>Reads the reference data (ADR-0032). Searches compare normalized names with LIKE, which works on both databases (ADR-0026).</summary>
internal sealed class LocalityService(LocalitiesDbContext db) : ILocalities
{
    public async Task<IReadOnlyList<StateView>> StatesAsync(CancellationToken ct) =>
        await db.States.AsNoTracking().OrderBy(s => s.Uf).Select(s => new StateView(s.Uf, s.IbgeCode, s.Name)).ToListAsync(ct);

    public async Task<IReadOnlyList<CountryView>> CountriesAsync(CancellationToken ct) =>
        await db.Countries.AsNoTracking().OrderBy(c => c.IsoCode).Select(c => new CountryView(c.IsoCode, c.Name)).ToListAsync(ct);

    public async Task<IReadOnlyList<MunicipalityView>> SearchMunicipalitiesAsync(string? uf, string? search, int limit, CancellationToken ct)
    {
        var query = db.Municipalities.AsNoTracking().Where(m => m.Active);
        if (!string.IsNullOrWhiteSpace(uf))
        {
            var state = uf.Trim().ToUpperInvariant();
            query = query.Where(m => m.Uf == state);
        }

        // Normalize keeps only letters, digits and single spaces, so the pattern carries no LIKE wildcards from the User.
        var text = LocalityNames.Normalize(search);
        if (text.Length > 0)
        {
            var prefix = text + "%";
            query = query.Where(m => EF.Functions.Like(m.SearchName, "%" + text + "%"))
                .OrderBy(m => EF.Functions.Like(m.SearchName, prefix) ? 0 : 1)
                .ThenBy(m => m.SearchName).ThenBy(m => m.Uf);
        }
        else
        {
            query = query.OrderBy(m => m.SearchName).ThenBy(m => m.Uf);
        }

        return await query.Take(Math.Clamp(limit, 1, 100))
            .Select(m => new MunicipalityView(m.IbgeCode, m.Name, m.Uf, m.Active)).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<string, MunicipalityView>> MunicipalitiesAsync(IReadOnlyCollection<string> ibgeCodes, CancellationToken ct)
    {
        var result = new Dictionary<string, MunicipalityView>(StringComparer.Ordinal);
        foreach (var chunk in ibgeCodes.Where(LocalityNames.IsMunicipalityCode).Distinct(StringComparer.Ordinal).Chunk(500)) // Oracle: at most 1,000 values in an IN list
        {
            foreach (var m in await db.Municipalities.AsNoTracking().Where(m => chunk.Contains(m.IbgeCode))
                .Select(m => new MunicipalityView(m.IbgeCode, m.Name, m.Uf, m.Active)).ToListAsync(ct))
            {
                result[m.IbgeCode] = m;
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<MunicipalityView>> AllMunicipalitiesAsync(CancellationToken ct) =>
        await db.Municipalities.AsNoTracking().OrderBy(m => m.IbgeCode).Select(m => new MunicipalityView(m.IbgeCode, m.Name, m.Uf, m.Active)).ToListAsync(ct);
}
