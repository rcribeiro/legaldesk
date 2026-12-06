using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Preload;

/// <summary>
/// Pre-load of the Professionals on Clients and Matters (ADR-0051 §6; docs/specs/pilot-fields.md §5): runs after
/// Professionals (step 200), reads the legacy columns by legacy key and finds each Professional through
/// <see cref="IProfessionalDirectory"/>. The legacy value is kept whatever the Professional's role today (ADR-0017); one the
/// Pre-load can't find leaves the field empty and raises a Data Issue with the legacy value, never a skipped row (ADR-0028).
/// Then the Matters' Other Reviewers from <c>CAD_CASO_REVISORES</c> (docs/specs/time-review-by-matter.md §6).
/// Streams the Matters in batches of 1,000. Reports carry legacy IDs only.
/// </summary>
internal sealed class ProfessionalReferencesPreload(LegalDbContext db, IProfessionalDirectory professionals, IDataIssues dataIssues, TimeProvider time) : IPreloadStep
{
    private const int BatchSize = 1_000;
    private const string ProfessionalSource = "ldesk.cad_profissional";
    private const string ReviewerSource = "ldesk.cad_caso_revisores";

    /// <summary>The Data Issue codes of the Professional fields (the Clients' and Matters' passes).</summary>
    private static readonly HashSet<string> FieldCodes = new(StringComparer.Ordinal)
    {
        LegalDataIssues.ResponsiblePartnerNotFound,
        LegalDataIssues.RequestingProfessionalNotFound,
        LegalDataIssues.OriginatingProfessionalNotFound,
        LegalDataIssues.ReviewerNotFound,
    };

    /// <summary>The Data Issue codes of the Other Reviewers' pass.</summary>
    private static readonly HashSet<string> ReviewerCodes = new(StringComparer.Ordinal)
    {
        LegalDataIssues.TooManyReviewers,
        LegalDataIssues.ReviewerNotMigrated,
    };

    /// <summary>The Data Issue codes this step raises (step 100 leaves them alone).</summary>
    public static readonly IReadOnlySet<string> Codes = FieldCodes.Concat(ReviewerCodes).ToHashSet(StringComparer.Ordinal);

    public string Name => "legal.professional-references";

    /// <summary>After Professionals (200); Clients and Matters (100) exist by then.</summary>
    public int Order => 205;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "CAD_CLIENTE.ID_PROFISSIONAL_RESP",
        "CAD_CASO.ID_PROFISSIONAL_RESP", "CAD_CASO.ID_PROFISSIONAL_SOLIC", "CAD_CASO.ID_PROFISSIONAL_ORIGINADOR", "CAD_CASO.ID_PROFISSIONAL_REVISOR",
        "CAD_CASO_REVISORES.ID_CASO_REVISOR", "CAD_CASO_REVISORES.ID_CASO", "CAD_CASO_REVISORES.ID_PROFISSIONAL",
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var s = context.Source.Schema;
        await ClientsAsync(context, s, ct);
        await MattersAsync(context, s, ct);
        await OtherReviewersAsync(context, s, ct);
    }

    private async Task ClientsAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("client-professionals");
        report.RowForRow = false; // fields of rows step 100 migrated, not records of their own
        var rows = new List<(string Id, string? Responsible)>();
        await foreach (var row in context.Source.QueryAsync($"""
            SELECT c.id_cliente, c.id_profissional_resp, {Exists(s, "c.id_profissional_resp")} AS resp_existe FROM {s}.cad_cliente c ORDER BY c.id_cliente
            """, ct))
        {
            report.CountRead();
            if (context.DryRun)
            {
                // Nothing was written by the earlier steps: whether the legacy Professional exists decides.
                DryRun(report, Text(row, "ID_CLIENTE")!, (Text(row, "ID_PROFISSIONAL_RESP"), Text(row, "RESP_EXISTE"), LegalDataIssues.ResponsiblePartnerNotFound));
                continue;
            }

            rows.Add((Text(row, "ID_CLIENTE")!, Text(row, "ID_PROFISSIONAL_RESP")));
            if (rows.Count == BatchSize)
            {
                await ClientBatchAsync(report, rows, ct); // streamed, like the Matters: never the whole table in memory
                rows.Clear();
            }
        }

        if (rows.Count > 0)
        {
            await ClientBatchAsync(report, rows, ct);
        }
    }

    private async Task ClientBatchAsync(EntityReport report, List<(string Id, string? Responsible)> batch, CancellationToken ct)
    {
        var found = await professionals.FindByLegacyIdsAsync(ProfessionalSource, batch.Select(r => r.Responsible).OfType<string>().ToList(), ct);
        var ids = batch.Select(r => r.Id).ToList();
        var clients = await db.Clients.Where(c => c.LegacySource == "ldesk.cad_cliente" && ids.Contains(c.LegacyId!)).ToDictionaryAsync(c => c.LegacyId!, ct);
        var issues = new List<DataIssueInput>();
        foreach (var (legacyId, responsible) in batch)
        {
            if (!clients.TryGetValue(legacyId, out var client))
            {
                continue; // not migrated by step 100 (its report says why)
            }

            client.ApplyLegacyResponsiblePartner(Resolve(found, responsible, LegalDataIssues.ResponsiblePartnerNotFound, LegalDataIssues.Client, client.Id, legacyId, report, issues));
            report.CountUpdated();
        }

        await SaveAsync(LegalDataIssues.Client, clients.Values.Select(c => c.Id).ToList(), issues, FieldCodes, ct);
    }

    private async Task MattersAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("matter-professionals");
        report.RowForRow = false;
        var batch = new List<(string Id, string? Responsible, string? Requesting, string? Originating, string? Reviewer)>(BatchSize);
        await foreach (var row in context.Source.QueryAsync($"""
            SELECT m.id_caso, m.id_profissional_resp, m.id_profissional_solic, m.id_profissional_originador, m.id_profissional_revisor,
                   {Exists(s, "m.id_profissional_resp")} AS resp_existe, {Exists(s, "m.id_profissional_solic")} AS solic_existe,
                   {Exists(s, "m.id_profissional_originador")} AS originador_existe, {Exists(s, "m.id_profissional_revisor")} AS revisor_existe
            FROM {s}.cad_caso m ORDER BY m.id_caso
            """, ct))
        {
            report.CountRead();
            if (context.DryRun)
            {
                DryRun(report, Text(row, "ID_CASO")!,
                    (Text(row, "ID_PROFISSIONAL_RESP"), Text(row, "RESP_EXISTE"), LegalDataIssues.ResponsiblePartnerNotFound),
                    (Text(row, "ID_PROFISSIONAL_SOLIC"), Text(row, "SOLIC_EXISTE"), LegalDataIssues.RequestingProfessionalNotFound),
                    (Text(row, "ID_PROFISSIONAL_ORIGINADOR"), Text(row, "ORIGINADOR_EXISTE"), LegalDataIssues.OriginatingProfessionalNotFound),
                    (Text(row, "ID_PROFISSIONAL_REVISOR"), Text(row, "REVISOR_EXISTE"), LegalDataIssues.ReviewerNotFound));
                continue;
            }

            batch.Add((Text(row, "ID_CASO")!, Text(row, "ID_PROFISSIONAL_RESP"), Text(row, "ID_PROFISSIONAL_SOLIC"),
                Text(row, "ID_PROFISSIONAL_ORIGINADOR"), Text(row, "ID_PROFISSIONAL_REVISOR")));
            if (batch.Count == BatchSize)
            {
                await MatterBatchAsync(report, batch, ct);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await MatterBatchAsync(report, batch, ct);
        }
    }

    private async Task MatterBatchAsync(
        EntityReport report, List<(string Id, string? Responsible, string? Requesting, string? Originating, string? Reviewer)> batch, CancellationToken ct)
    {
        var legacy = batch.SelectMany(r => new[] { r.Responsible, r.Requesting, r.Originating, r.Reviewer }).OfType<string>().ToList();
        var found = await professionals.FindByLegacyIdsAsync(ProfessionalSource, legacy, ct);
        var ids = batch.Select(r => r.Id).ToList();
        var matters = await db.Matters.Where(m => m.LegacySource == "ldesk.cad_caso" && ids.Contains(m.LegacyId!)).ToDictionaryAsync(m => m.LegacyId!, ct);
        var issues = new List<DataIssueInput>();
        foreach (var (legacyId, responsible, requesting, originating, reviewer) in batch)
        {
            if (!matters.TryGetValue(legacyId, out var matter))
            {
                continue; // not migrated by step 100 (its report says why)
            }

            Guid? Map(string? value, string code) => Resolve(found, value, code, LegalDataIssues.Matter, matter.Id, legacyId, report, issues);
            matter.ApplyLegacyProfessionals(
                Map(responsible, LegalDataIssues.ResponsiblePartnerNotFound), Map(requesting, LegalDataIssues.RequestingProfessionalNotFound),
                Map(originating, LegalDataIssues.OriginatingProfessionalNotFound), Map(reviewer, LegalDataIssues.ReviewerNotFound));
            report.CountUpdated();
        }

        await SaveAsync(LegalDataIssues.Matter, matters.Values.Select(m => m.Id).ToList(), issues, FieldCodes, ct);
    }

    /// <summary>One legacy row of <c>CAD_CASO_REVISORES</c>, with whether its Professional exists and repeats the Matter's own.</summary>
    private sealed record ReviewerRow(string Id, string Professional, bool Exists, bool OnMatter);

    /// <summary>
    /// The Other Reviewers (time-review-by-matter.md §6), read in the Matter's order (<c>ORDEM_REVISAO</c> when the table has it)
    /// and saved per 1,000 Matters: a pair held twice (licences) is one row; the Matter's Responsible Partner or Matter Reviewer
    /// repeated there is skipped silently; a Professional not migrated is a Data Issue <c>reviewer-not-migrated</c>; past the
    /// first 20, a Data Issue <c>too-many-reviewers</c>. A Tenant whose LegalDesk 12 lacks the table has none.
    /// </summary>
    private async Task OtherReviewersAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("matter-reviewers");
        report.RowForRow = false; // a pair held twice is one row; the Matter's own reviewers are skipped
        var columns = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT column_name FROM all_tab_columns WHERE owner = UPPER('{s}') AND table_name = 'CAD_CASO_REVISORES'", ct))
        {
            columns.Add(Text(row, "COLUMN_NAME")!);
        }

        if (columns.Count == 0)
        {
            return; // an older LegalDesk 12 without Other Reviewers
        }

        // ORDEM_REVISAO is text: numeric values in numeric order, then any other text, then none.
        var order = columns.Contains("ORDEM_REVISAO")
            ? "CASE WHEN REGEXP_LIKE(TRIM(r.ordem_revisao), '^[0-9]{1,30}$') THEN TO_NUMBER(TRIM(r.ordem_revisao)) END NULLS LAST, r.ordem_revisao NULLS LAST, "
            : "";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var batch = new List<(string Matter, List<ReviewerRow> Rows)>(BatchSize);
        await foreach (var row in context.Source.QueryAsync($"""
            SELECT r.id_caso_revisor, r.id_caso, r.id_profissional, {Exists(s, "r.id_profissional")} AS prof_existe,
                   CASE WHEN r.id_profissional = c.id_profissional_resp OR r.id_profissional = c.id_profissional_revisor THEN 'S' ELSE 'N' END AS no_caso
            FROM {s}.cad_caso_revisores r JOIN {s}.cad_caso c ON c.id_caso = r.id_caso
            ORDER BY r.id_caso, {order}r.id_caso_revisor
            """, ct))
        {
            report.CountRead();
            var matter = Text(row, "ID_CASO")!;
            seen.Add(matter);
            if (batch.Count == 0 || batch[^1].Matter != matter)
            {
                if (batch.Count == BatchSize)
                {
                    await ReviewerBatchAsync(context, report, batch, ct);
                    batch.Clear();
                }

                batch.Add((matter, []));
            }

            batch[^1].Rows.Add(new ReviewerRow(Text(row, "ID_CASO_REVISOR")!, Text(row, "ID_PROFISSIONAL")!, Text(row, "PROF_EXISTE") is not null,
                Text(row, "NO_CASO") == "S"));
        }

        if (batch.Count > 0)
        {
            await ReviewerBatchAsync(context, report, batch, ct);
        }

        if (!context.DryRun)
        {
            await ClearRemovedAsync(seen, ct);
        }
    }

    /// <summary>
    /// A rerun after the legacy reviewers of a Matter were all removed: its migrated Other Reviewers go and its reviewer Data
    /// Issues are resolved. Only Matters with migrated reviewer rows or open Data Issues are looked at, 1,000 at a time.
    /// </summary>
    private async Task ClearRemovedAsync(IReadOnlySet<string> seen, CancellationToken ct)
    {
        var withRows = db.MatterReviewers.AsNoTracking().Where(r => r.LegacySource == ReviewerSource).Select(r => r.MatterId);
        var candidates = await db.Matters.AsNoTracking()
            .Where(m => m.LegacySource == "ldesk.cad_caso" && (m.OpenDataIssues > 0 || withRows.Contains(m.Id)))
            .Select(m => new { m.Id, m.LegacyId }).ToListAsync(ct);
        var now = time.GetUtcNow();
        foreach (var chunk in candidates.Where(m => !seen.Contains(m.LegacyId!)).Select(m => m.Id).Chunk(BatchSize))
        {
            foreach (var matter in await db.Matters.Include(m => m.OtherReviewers).Where(m => chunk.Contains(m.Id)).ToListAsync(ct))
            {
                if (matter.ApplyLegacyReviewers([], ReviewerSource, "migration", now))
                {
                    db.Entry(matter).State = EntityState.Modified; // the version goes up even if the clock hasn't moved
                }
            }

            await SaveAsync(LegalDataIssues.Matter, chunk, [], ReviewerCodes, ct);
        }
    }

    private async Task ReviewerBatchAsync(PreloadContext context, EntityReport report, List<(string Matter, List<ReviewerRow> Rows)> batch, CancellationToken ct)
    {
        var found = context.DryRun
            ? new Dictionary<string, Guid>(StringComparer.Ordinal)
            : await professionals.FindByLegacyIdsAsync(ProfessionalSource, batch.SelectMany(b => b.Rows).Select(r => r.Professional).ToList(), ct);
        var ids = batch.Select(b => b.Matter).ToList();
        var matters = context.DryRun
            ? []
            : await db.Matters.Include(m => m.OtherReviewers).Where(m => m.LegacySource == "ldesk.cad_caso" && ids.Contains(m.LegacyId!))
                .ToDictionaryAsync(m => m.LegacyId!, ct);
        var issues = new List<DataIssueInput>();
        var now = time.GetUtcNow();
        foreach (var (legacyMatter, rows) in batch)
        {
            if (!context.DryRun && !matters.ContainsKey(legacyMatter))
            {
                continue; // not migrated by step 100 (its report says why)
            }

            var matter = context.DryRun ? null : matters[legacyMatter];
            var kept = new List<(Guid ProfessionalId, string LegacyId)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var resolved = 0;
            var missing = new List<string>();
            foreach (var row in rows.Where(r => !r.OnMatter && seen.Add(r.Professional)))
            {
                // A dry run: the legacy Professional's row decides; a run: the migrated Professional.
                Guid? professional = context.DryRun ? (row.Exists ? Guid.Empty : null) : found.TryGetValue(row.Professional, out var id) ? id : null;
                if (professional is null)
                {
                    missing.Add(row.Professional);
                    continue;
                }

                if (++resolved <= LegalDesk.Modules.Legal.Domain.MatterReviewer.Limit)
                {
                    kept.Add((professional.Value, row.Id));
                }
            }

            if (missing.Count > 0)
            {
                // One issue per Matter, with every legacy Professional it couldn't find.
                report.Issue(LegalDataIssues.ReviewerNotMigrated, legacyMatter);
                if (matter is not null)
                {
                    issues.Add(new DataIssueInput(LegalDataIssues.Matter, matter.Id, LegalDataIssues.ReviewerNotMigrated, legacyMatter, string.Join(", ", missing)));
                }
            }

            if (resolved > LegalDesk.Modules.Legal.Domain.MatterReviewer.Limit)
            {
                report.Issue(LegalDataIssues.TooManyReviewers, legacyMatter);
                if (matter is not null)
                {
                    issues.Add(new DataIssueInput(LegalDataIssues.Matter, matter.Id, LegalDataIssues.TooManyReviewers, legacyMatter,
                        resolved.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }

            report.Totals.AddOrUpdate("reviewers", kept.Count, (_, n) => n + kept.Count);
            if (matter?.ApplyLegacyReviewers(kept, ReviewerSource, "migration", now) == true)
            {
                db.Entry(matter).State = EntityState.Modified; // the version goes up even if the clock hasn't moved
            }
        }

        if (!context.DryRun)
        {
            await SaveAsync(LegalDataIssues.Matter, matters.Values.Select(m => m.Id).ToList(), issues, ReviewerCodes, ct);
        }
    }

    /// <summary>The legacy Professional's id when its row exists (a dry run checks the legacy table, not the migrated rows).</summary>
    private static string Exists(string schema, string column) =>
        $"(SELECT p.id_profissional FROM {schema}.cad_profissional p WHERE p.id_profissional = {column})";

    /// <summary>A dry run: a value whose legacy Professional doesn't exist will become a Data Issue.</summary>
    private static void DryRun(EntityReport report, string legacyId, params (string? Value, string? Exists, string Code)[] fields)
    {
        foreach (var (value, exists, code) in fields)
        {
            if (value is not null && exists is null)
            {
                report.Issue(code, legacyId);
            }
        }
    }

    /// <summary>The Professional migrated from <paramref name="legacyValue"/>; none found: a Data Issue with the legacy value.</summary>
    private static Guid? Resolve(
        IReadOnlyDictionary<string, Guid> found, string? legacyValue, string code, string entity, Guid recordId, string legacyId, EntityReport report,
        List<DataIssueInput> issues)
    {
        if (legacyValue is null)
        {
            return null;
        }

        if (found.TryGetValue(legacyValue, out var id))
        {
            report.Count("professional:found");
            return id;
        }

        report.Issue(code, legacyId);
        issues.Add(new DataIssueInput(entity, recordId, code, legacyId, legacyValue));
        return null;
    }

    private async Task SaveAsync(string entity, IReadOnlyCollection<Guid> ids, List<DataIssueInput> issues, HashSet<string> codes, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear(); // batches: keep the tracker small
        await dataIssues.SyncMigrationIssuesAsync(entity, ids, issues, ct, owns: codes.Contains);
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is not null and not DBNull && Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) is { } text
            && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
}
