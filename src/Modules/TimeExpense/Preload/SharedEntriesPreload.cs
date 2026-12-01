using System.Globalization;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of LegalDesk 12 Shared Entries (<c>FAT_TIMESHEETVINCULADO</c>, DDL:10715-10762; docs/specs/timesheet-productivity.md §6):
/// every row, matched by legacy key so it can run again. <c>SITUACAO</c> P → Pending (no colleague entry yet), A → Accepted with
/// <c>ID_TIMESHEET_NOVO</c> (the colleague's entry, by its legacy key) and the sync flags as stored, R → Rejected; any other status is
/// Pending with the Data Issue <c>unknown-shared-status</c>, for the colleague to answer. An origin entry or colleague not migrated is
/// a problem that follows theirs; an Accepted row whose colleague entry wasn't migrated keeps the offer Accepted without a link and
/// stops syncing (there is nothing to keep in step). Reports carry legacy IDs only.
/// </summary>
internal sealed class SharedEntriesPreload(TimeExpenseDbContext db, IDataIssues issues, TimeExpenseClock clock) : IPreloadStep
{
    private const string Source = "ldesk.fat_timesheetvinculado";
    private const string TimeEntrySource = "ldesk.fat_timesheet";
    private const string ProfessionalSource = "ldesk.cad_profissional";
    private const string Entity = "shared-entry";

    /// <summary>Rows read, mapped and saved at a time (two IN lists of up to 1,000 legacy keys each per batch).</summary>
    internal const int BatchSize = 500;

    public string Name => "time-expense.shared-entries";

    /// <summary>After the time entries (300) and favourites (310).</summary>
    public int Order => 340;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "FAT_TIMESHEETVINCULADO.ID_TIMESHEETVINCULADO", "FAT_TIMESHEETVINCULADO.ID_TIMESHEET", "FAT_TIMESHEETVINCULADO.ID_PROFISSIONAL",
        "FAT_TIMESHEETVINCULADO.ID_TIMESHEET_NOVO", "FAT_TIMESHEETVINCULADO.SINCRONIZA_TEMPO", "FAT_TIMESHEETVINCULADO.SINCRONIZA_DESCRICAO",
        "FAT_TIMESHEETVINCULADO.SITUACAO", "FAT_TIMESHEETVINCULADO.DATA_INCLUSAO", "FAT_TIMESHEETVINCULADO.USUARIO_INCLUSAO",
        "FAT_TIMESHEETVINCULADO.DATA_ALTERACAO", "FAT_TIMESHEETVINCULADO.USUARIO_ALTERACAO",
    ];

    /// <summary>None: an offer whose origin or colleague wasn't migrated is a problem, like theirs.</summary>
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } = [];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For(Entity);
        // Streamed like TimeEntriesPreload: read a batch, map it, save it, forget it (memory per batch, not per table).
        var professionals = context.DryRun
            ? new Dictionary<string, Guid>(StringComparer.Ordinal)
            : await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
                .Select(p => new { p.LegacyId, p.Id }).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal, ct);
        var batch = new List<Row>(BatchSize);
        await foreach (var values in context.Source.QueryAsync(
            "SELECT v.id_timesheetvinculado, v.id_timesheet, v.id_profissional, v.id_timesheet_novo, v.sincroniza_tempo, v.sincroniza_descricao, " +
            "v.situacao, SYS_EXTRACT_UTC(v.data_inclusao) AS data_inclusao, v.usuario_inclusao, SYS_EXTRACT_UTC(v.data_alteracao) AS data_alteracao, v.usuario_alteracao " +
            $"FROM {context.Source.Schema}.fat_timesheetvinculado v ORDER BY v.id_timesheetvinculado", ct))
        {
            report.CountRead();
            if (context.DryRun)
            {
                continue;
            }

            batch.Add(new Row(Text(values, "ID_TIMESHEETVINCULADO")!, Text(values, "ID_TIMESHEET") ?? "", Text(values, "ID_PROFISSIONAL") ?? "",
                Text(values, "ID_TIMESHEET_NOVO"), Text(values, "SINCRONIZA_TEMPO") != "N", Text(values, "SINCRONIZA_DESCRICAO") != "N",
                Text(values, "SITUACAO") ?? "", Instant(values, "DATA_INCLUSAO"), Text(values, "USUARIO_INCLUSAO"),
                Instant(values, "DATA_ALTERACAO"), Text(values, "USUARIO_ALTERACAO")));
            if (batch.Count == BatchSize)
            {
                await SaveBatchAsync(batch, professionals, report, ct);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await SaveBatchAsync(batch, professionals, report, ct);
        }
    }

    /// <summary>Maps and saves one batch of legacy rows (500: Oracle's IN limit is 1,000), with its Data Issues.</summary>
    private async Task SaveBatchAsync(IReadOnlyList<Row> chunk, IReadOnlyDictionary<string, Guid> professionals, EntityReport report, CancellationToken ct)
    {
        var raised = new List<DataIssueInput>();
        var records = new List<Guid>();
        {
            var entryKeys = chunk.Select(r => r.Entry).Concat(chunk.Select(r => r.NewEntry).OfType<string>()).Distinct(StringComparer.Ordinal).ToList();
            var entries = await db.TimeEntries.AsNoTracking().Where(e => e.LegacySource == TimeEntrySource && entryKeys.Contains(e.LegacyId!))
                .Select(e => new { e.LegacyId, e.Id, e.Version }).ToDictionaryAsync(e => e.LegacyId!, e => (e.Id, e.Version), StringComparer.Ordinal, ct);
            var ids = chunk.Select(r => r.Id).ToList();
            var existing = await db.SharedEntries.Where(s => s.LegacySource == Source && ids.Contains(s.LegacyId!)).ToDictionaryAsync(s => s.LegacyId!, ct);
            // LegalDesk 12 had no unique key: of the rows offering one origin to one colleague, the first (by legacy key, the read
            // order) is the offer and each later one migrates too, with a Data Issue; the same on every run, whatever the batches.
            var origins = entries.Values.Select(e => e.Id).Distinct().ToList();
            var first = new Dictionary<(Guid, Guid), string>();
            foreach (var o in await db.SharedEntries.AsNoTracking().Where(s => s.LegacySource == Source && origins.Contains(s.SourceEntryId))
                .Select(s => new { s.SourceEntryId, s.ColleagueProfessionalId, s.LegacyId }).ToListAsync(ct))
            {
                var key = (o.SourceEntryId, o.ColleagueProfessionalId);
                if (!first.TryGetValue(key, out var known) || string.CompareOrdinal(o.LegacyId, known) < 0)
                {
                    first[key] = o.LegacyId!;
                }
            }

            foreach (var row in chunk)
            {
                if (!entries.TryGetValue(row.Entry, out var origin) || !professionals.TryGetValue(row.Colleague, out var colleague))
                {
                    report.Problem("shared-entry-not-migrated", row.Id); // follows the origin entry's or the Professional's own problem
                    continue;
                }

                var status = row.Status switch
                {
                    "P" => SharedEntryStatus.Pending,
                    "A" => SharedEntryStatus.Accepted,
                    "R" => SharedEntryStatus.Rejected,
                    _ => SharedEntryStatus.Pending,
                };
                (Guid Id, int Version)? colleagueEntry = status == SharedEntryStatus.Accepted && row.NewEntry is { } n && entries.TryGetValue(n, out var made) ? made : null;
                var syncs = colleagueEntry is not null;

                if (!first.TryGetValue((origin.Id, colleague), out var firstId) || string.CompareOrdinal(row.Id, firstId) < 0)
                {
                    first[(origin.Id, colleague)] = firstId = row.Id;
                }

                var duplicate = firstId != row.Id;
                if (existing.TryGetValue(row.Id, out var offer))
                {
                    report.CountUpdated();
                    if (offer.Status != SharedEntryStatus.Pending || offer.AnsweredBy is not null)
                    {
                        records.Add(offer.Id); // answered here since the last run: the answer stands
                        continue;
                    }
                }
                else
                {
                    offer = SharedEntry.Offer(origin.Id, colleague, row.SyncTime, row.SyncNarrative, row.CreatedBy ?? "migration", row.CreatedAt ?? clock.Now);
                    db.SharedEntries.Add(offer);
                    report.CountCreated();
                }

                if (duplicate)
                {
                    raised.Add(new DataIssueInput(Entity, offer.Id, TimeExpenseDataIssues.DuplicateSharedEntry, row.Id, row.Entry));
                    report.Issue(TimeExpenseDataIssues.DuplicateSharedEntry, row.Id);
                }

                offer.Migrate(status, colleagueEntry?.Id, colleagueEntry?.Version, syncs && row.SyncTime, syncs && row.SyncNarrative, Source, row.Id,
                    status == SharedEntryStatus.Pending ? null : row.ChangedBy ?? row.CreatedBy, status == SharedEntryStatus.Pending ? null : row.ChangedAt);
                records.Add(offer.Id);
                if (row.Status is not ("P" or "A" or "R"))
                {
                    raised.Add(new DataIssueInput(Entity, offer.Id, TimeExpenseDataIssues.UnknownSharedStatus, row.Id, row.Status));
                    report.Issue(TimeExpenseDataIssues.UnknownSharedStatus, row.Id);
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        await issues.SyncMigrationIssuesAsync(Entity, records, raised, ct);
    }

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

    private static DateTimeOffset? Instant(IReadOnlyDictionary<string, object?> values, string column) => values.GetValueOrDefault(column) switch
    {
        DateTimeOffset d => d.ToUniversalTime(),
        DateTime d => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)),
        _ => null,
    };

    private sealed record Row(
        string Id, string Entry, string Colleague, string? NewEntry, bool SyncTime, bool SyncNarrative, string Status, DateTimeOffset? CreatedAt,
        string? CreatedBy, DateTimeOffset? ChangedAt, string? ChangedBy);
}
