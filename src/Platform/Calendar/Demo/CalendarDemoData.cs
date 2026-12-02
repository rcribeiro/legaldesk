using LegalDesk.Platform.Calendar.Application;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Calendar.Demo;

/// <summary>
/// The demo Tenant's Firm Holidays (<c>make seed</c>; SYNTHETIC data only, ADR-0015): Brazil's national holidays by law, through
/// the same import as Administração › Feriados do escritório › Importar feriados (ADR-0054 §9). A holiday already there is
/// left as it is, so a re-run adds nothing; holidays someone typed or deleted are never touched.
/// </summary>
public sealed class CalendarDemoData(IServiceProvider services)
{
    /// <summary>Imports the national holidays of each year that are not there yet; returns how many were added.</summary>
    public async Task<int> EnsureNationalHolidaysAsync(IReadOnlyList<int> years, CancellationToken ct)
    {
        var import = services.GetRequiredService<HolidayImportService>();
        var added = 0;
        foreach (var year in years)
        {
            var preview = await import.PreviewAsync(year, null, ct);
            var keys = (preview.Value ?? []).Where(l => l.Origin == ImportOrigin.Law && l.Status == ImportStatus.New).Select(l => l.Key).ToList();
            if (keys.Count == 0)
            {
                continue;
            }

            var saved = await import.ImportAsync(year, null, keys, "seed", ct);
            added += (saved.Value ?? []).Count(r => r.Id is not null);
        }

        return added;
    }
}
