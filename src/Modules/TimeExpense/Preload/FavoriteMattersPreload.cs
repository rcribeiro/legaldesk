using System.Globalization;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of the Matter picker's Favoritos from LegalDesk 12 <c>FAT_CASO_FAVORITO(ID_CASO, ID_PROFISSIONAL)</c>
/// (docs/specs/matter-search.md; the table is archived by <see cref="TimeEntriesPreload"/>). Matched by legacy key, so it can
/// run again. Every favourite is kept, even beyond the 100 a Professional may star here (that limit applies to new stars).
/// Reports carry legacy IDs only.
/// </summary>
internal sealed class FavoriteMattersPreload(TimeExpenseDbContext db, TimeExpenseClock clock, IMatterDirectory matters) : IPreloadStep
{
    private const string Source = "ldesk.fat_caso_favorito";
    private const string ProfessionalSource = "ldesk.cad_profissional";

    public string Name => "time-expense.favorite-matters";

    /// <summary>After the Professionals (200) and Legal's Matters (100).</summary>
    public int Order => 310;

    public IReadOnlyCollection<string> MappedColumns { get; } =
        ["FAT_CASO_FAVORITO.ID_CASO_FAVORITO", "FAT_CASO_FAVORITO.ID_CASO", "FAT_CASO_FAVORITO.ID_PROFISSIONAL", "FAT_CASO_FAVORITO.DATA_INCLUSAO"];

    /// <summary>None: a favourite whose Matter or Professional wasn't migrated is a problem, like that Matter's own.</summary>
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } = [];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("favorite-matter");
        var rows = new List<(string Id, string Matter, string Professional, DateTimeOffset? At)>();
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT f.id_caso_favorito, f.id_caso, f.id_profissional, f.data_inclusao FROM {context.Source.Schema}.fat_caso_favorito f ORDER BY f.id_caso_favorito", ct))
        {
            report.CountRead();
            DateTimeOffset? at = values.GetValueOrDefault("DATA_INCLUSAO") switch
            {
                DateTimeOffset d => d.ToUniversalTime(),
                DateTime d => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)),
                _ => null,
            };
            rows.Add((Text(values, "ID_CASO_FAVORITO")!, Text(values, "ID_CASO") ?? "", Text(values, "ID_PROFISSIONAL") ?? "", at));
        }

        if (context.DryRun || rows.Count == 0)
        {
            return;
        }

        var professionals = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id }).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal, ct);
        // Favourites are few (a handful per Professional): one pass, in chunks of 1,000 legacy keys.
        foreach (var chunk in rows.Chunk(1000))
        {
            var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, chunk.Select(r => r.Matter).ToList(), ct);
            var ids = chunk.Select(r => r.Id).ToList();
            var existing = await db.FavoriteMatters.Where(f => f.LegacySource == Source && ids.Contains(f.LegacyId!)).ToDictionaryAsync(f => f.LegacyId!, ct);
            var pairs = new HashSet<(Guid, Guid)>();
            foreach (var row in chunk)
            {
                if (!professionals.TryGetValue(row.Professional, out var professionalId) || !matterIds.TryGetValue(row.Matter, out var matterId))
                {
                    report.Problem("favorite-matter-not-migrated", row.Id); // follows the Matter's or Professional's own problem
                    continue;
                }

                if (existing.ContainsKey(row.Id))
                {
                    report.CountUpdated();
                    continue;
                }

                // A favourite starred here since the last run (same Professional and Matter) is the same favourite.
                if (!pairs.Add((professionalId, matterId)) || await db.FavoriteMatters.AnyAsync(f => f.ProfessionalId == professionalId && f.MatterId == matterId, ct))
                {
                    report.CountUpdated();
                    continue;
                }

                var favorite = new FavoriteMatter(professionalId, matterId, row.At ?? clock.Now);
                favorite.SetLegacyKey(Source, row.Id);
                db.FavoriteMatters.Add(favorite);
                report.CountCreated();
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;
}
