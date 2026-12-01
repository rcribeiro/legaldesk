using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;
using Timer = LegalDesk.Modules.TimeExpense.Domain.Timer;
using TimerFields = LegalDesk.Modules.TimeExpense.Domain.TimerFields;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of LegalDesk 12 timers, <c>SIS_CRONOMETRO</c> (docs/specs/timesheet-productivity.md §6; DDL:10920-10959; archived by
/// <see cref="TimeEntriesPreload"/>): each becomes a Timer of its Professional's User (unclaimed until that Professional has a sign-in:
/// the User's first list claims it), matched by legacy key so it can run again.
/// The elapsed time is <c>TEMPO_TRANSCORRIDO</c> (milliseconds); a timer that was running (<c>ATIVO = 'S'</c>) comes paused with
/// the time up to the Pre-load added, as LegalDesk 12 adds it on reload (timer.model.js:181-187), so the Cutover gap is never
/// counted. The draft in <c>CAMPOS</c> (JSON: the draft entry under <c>entity</c>) gives the Matter, Activity Type, day, narrative
/// and note by legacy key. Timers are drafts: what can't be brought over is a warning, never a problem.
/// </summary>
internal sealed class TimersPreload(TimeExpenseDbContext db, TimeExpenseClock clock, IMatterDirectory matters) : IPreloadStep
{
    private const string Source = "ldesk.sis_cronometro";
    private const string ProfessionalSource = "ldesk.cad_profissional";
    private const string ActivityTypeSource = "ldesk.cad_tipoatividade";

    public string Name => "time-expense.timers";

    /// <summary>After the time entries (300) and the favourites (310).</summary>
    public int Order => 320;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "SIS_CRONOMETRO.ID_CRONOMETRO", "SIS_CRONOMETRO.ID_PROFISSIONAL", "SIS_CRONOMETRO.TITULO", "SIS_CRONOMETRO.TEMPO_INICIAL",
        "SIS_CRONOMETRO.TEMPO_TRANSCORRIDO", "SIS_CRONOMETRO.ATIVO", "SIS_CRONOMETRO.CAMPOS", "SIS_CRONOMETRO.DATA_INCLUSAO",
    ];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("timer-was-running", "docs/specs/timesheet-productivity.md"), // migrated paused, with the time up to the Pre-load
        new("timer-draft-unmapped", "docs/specs/timesheet-productivity.md"), // a Matter or Activity Type of the draft not found
        new("timer-professional-not-migrated", "docs/specs/timesheet-productivity.md"), // left out: its Professional wasn't brought
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("timer");
        var rows = new List<Row>();
        await foreach (var values in context.Source.QueryAsync(
            // TIMESTAMP WITH TIME ZONE columns come as UTC instants: the reader drops the offset, so SYS_EXTRACT_UTC keeps them exact.
            $"SELECT c.id_cronometro, c.id_profissional, c.titulo, SYS_EXTRACT_UTC(c.tempo_inicial) AS tempo_inicial, c.tempo_transcorrido, c.ativo, c.campos, " +
            $"SYS_EXTRACT_UTC(c.data_inclusao) AS data_inclusao " +
            $"FROM {context.Source.Schema}.sis_cronometro c ORDER BY c.id_cronometro", ct))
        {
            report.CountRead();
            rows.Add(new Row(
                Text(values, "ID_CRONOMETRO")!, Text(values, "ID_PROFISSIONAL") ?? "", Text(values, "TITULO"), Instant(values.GetValueOrDefault("TEMPO_INICIAL")),
                Convert.ToInt64(values.GetValueOrDefault("TEMPO_TRANSCORRIDO") is { } v and not DBNull ? v : 0L, CultureInfo.InvariantCulture),
                Text(values, "ATIVO") == "S", Text(values, "CAMPOS"), Instant(values.GetValueOrDefault("DATA_INCLUSAO"))));
        }

        if (context.DryRun || rows.Count == 0)
        {
            return;
        }

        // Timers are few (a handful per User): the Professionals and Activity Types once, the Matters per chunk.
        var professionals = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id, p.Login }).ToDictionaryAsync(p => p.LegacyId!, StringComparer.Ordinal, ct);
        var types = await db.ActivityTypes.AsNoTracking().Where(a => a.LegacySource == ActivityTypeSource)
            .Select(a => new { a.LegacyId, a.Id }).ToDictionaryAsync(a => a.LegacyId!, a => a.Id, StringComparer.Ordinal, ct);
        var now = clock.Now;
        foreach (var chunk in rows.Chunk(1000))
        {
            var drafts = chunk.Select(r => (Row: r, Draft: Draft.Parse(r.Fields))).ToList();
            var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter,
                drafts.Select(d => d.Draft.Matter).OfType<string>().Distinct(StringComparer.Ordinal).ToList(), ct);
            var ids = chunk.Select(r => r.Id).ToList();
            var existing = await db.Timers.Where(t => t.LegacySource == Source && ids.Contains(t.LegacyId!)).ToDictionaryAsync(t => t.LegacyId!, ct);
            foreach (var (row, draft) in drafts)
            {
                if (!professionals.TryGetValue(row.Professional, out var professional))
                {
                    report.Warning("timer-professional-not-migrated", row.Id); // a draft never blocks the Cutover
                    continue;
                }

                Guid? matterId = draft.Matter is { } m && matterIds.TryGetValue(m, out var mid) ? mid : null;
                Guid? typeId = draft.ActivityType is { } t && types.TryGetValue(t, out var tid) ? tid : null;
                if ((draft.Matter is not null && matterId is null) || (draft.ActivityType is not null && typeId is null))
                {
                    report.Warning("timer-draft-unmapped", row.Id);
                }

                var seconds = row.ElapsedMs / 1000;
                if (row.Running && row.Started is { } started)
                {
                    seconds += Math.Max(0, (long)(now - started).TotalSeconds);
                    report.Warning("timer-was-running", row.Id);
                }

                var fields = new TimerFields(matterId, typeId, Cut(draft.Narrative, Domain.TimeEntry.NarrativeMaxLength), Cut(draft.Note, Domain.TimeEntry.NoteMaxLength),
                    Cut(row.Title, Timer.TitleMaxLength), draft.Day);
                if (existing.TryGetValue(row.Id, out var timer))
                {
                    // The legacy system is authoritative until the Cutover (ADR-0017): its values again, its owner kept.
                    timer.Change(fields, now);
                    timer.Adjust(seconds, now);
                    report.CountUpdated();
                    continue;
                }

                // Migrated Professionals get their sign-in later: until then the Timer waits, unclaimed, for that User's first read.
                var created = Timer.Create(professional.Login, professional.Id, fields, draft.Day ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(row.Created ?? row.Started ?? now, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).DateTime), seconds, row.Created ?? now);
                created.SetLegacyKey(Source, row.Id);
                db.Timers.Add(created);
                report.CountCreated();
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private static string? Cut(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];

    private static DateTimeOffset? Instant(object? value) => value switch
    {
        DateTimeOffset d => d.ToUniversalTime(),
        DateTime d => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)),
        _ => null,
    };

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

    private sealed record Row(string Id, string Professional, string? Title, DateTimeOffset? Started, long ElapsedMs, bool Running, string? Fields, DateTimeOffset? Created);

    /// <summary>
    /// The draft entry LegalDesk 12 keeps in <c>CAMPOS</c> (timer.main.js:437-485, NotificationHub.cs:482-497): <c>entity</c> holds the
    /// Timesheet view model (<c>CasoId</c>, <c>TipoAtividadeId</c>, <c>Data</c>, <c>Descricao</c>, <c>Observacao</c>). Read leniently:
    /// a missing or unreadable draft gives an empty Timer.
    /// </summary>
    private sealed record Draft(string? Matter, string? ActivityType, DateOnly? Day, string? Narrative, string? Note)
    {
        private static readonly Draft Empty = new(null, null, null, null, null);

        public static Draft Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return Empty;
            }

            try
            {
                var root = JsonNode.Parse(json) as JsonObject;
                var entity = Field(root, "entity") as JsonObject;
                if (entity is null)
                {
                    return Empty;
                }

                var day = Field(entity, "Data")?.ToString() is { Length: >= 10 } d && DateOnly.TryParse(d[..10], CultureInfo.InvariantCulture, out var parsed) ? parsed : (DateOnly?)null;
                return new Draft(Value(entity, "CasoId"), Value(entity, "TipoAtividadeId"), day, Value(entity, "Descricao"), Value(entity, "Observacao"));
            }
            catch (JsonException)
            {
                return Empty;
            }
        }

        private static JsonNode? Field(JsonObject? node, string name) =>
            node?.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

        private static string? Value(JsonObject node, string name) =>
            Field(node, name) is JsonValue v && v.ToString().Trim() is { Length: > 0 } s ? s : null;
    }
}
