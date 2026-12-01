using System.Globalization;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of Categories and Professionals, with their Professional Periods, from LegalDesk 12
/// (docs/specs/migration-professionals.md). Runs after Legal's step, which migrates the Persons behind Professionals.
/// Re-runnable: rows are matched by legacy key. Reports carry codes and legacy IDs only, never personal data (ADR-0025).
/// </summary>
internal sealed class ProfessionalsPreload(
    TimeExpenseDbContext db, TimeExpenseClock clock, IDataIssues dataIssues, IPersonDirectory persons, IReferenceLists referenceLists) : IPreloadStep
{
    private readonly List<DataIssueInput> issues = [];
    private Entries entries = new(new Dictionary<string, Guid>(), new Dictionary<string, Guid>(), false);

    /// <summary>
    /// One Data Issue per missing Office (and per missing Practice Group) of a Professional, whatever the number of months:
    /// its value lists them, e.g. "esc-x; 2023-01: esc-x" (the current value first, then each month) (docs/specs/pilot-fields.md §5).
    /// </summary>
    private static IEnumerable<(string Code, string? Value)> JoinMissingEntries(List<(string Code, string? Value)> found)
    {
        string[] joined = [TimeExpenseDataIssues.OfficeNotFound, TimeExpenseDataIssues.PracticeGroupNotFound, TimeExpenseDataIssues.OfficeMissing,
            TimeExpenseDataIssues.PracticeGroupMissing];
        foreach (var f in found.Where(f => !joined.Contains(f.Code)))
        {
            yield return f;
        }

        foreach (var group in found.Where(f => joined.Contains(f.Code)).GroupBy(f => f.Code))
        {
            yield return (group.Key, string.Join("; ", group.Select(f => f.Value).OfType<string>().Distinct()) is { Length: > 0 } value ? value : null);
        }
    }

    /// <summary>
    /// The token for "the current value" in an office-missing / practice-group-missing issue's value ("current; 2021-05"); the
    /// screen words it in each language (the other items are the start months of the history rows without one).
    /// </summary>
    internal const string CurrentToken = "current";

    /// <summary>The Office and Practice Group migrated from a legacy value; none: a Data Issue (not in a dry run, where none exists yet).</summary>
    private sealed record Entries(IReadOnlyDictionary<string, Guid> Offices, IReadOnlyDictionary<string, Guid> Groups, bool DryRun)
    {
        public Guid? Office(string? legacy, string? month, List<(string Code, string? Value)> found) =>
            Find(Offices, legacy, month, TimeExpenseDataIssues.OfficeNotFound, TimeExpenseDataIssues.OfficeMissing, found);

        public Guid? Group(string? legacy, string? month, List<(string Code, string? Value)> found) =>
            Find(Groups, legacy, month, TimeExpenseDataIssues.PracticeGroupNotFound, TimeExpenseDataIssues.PracticeGroupMissing, found);

        private Guid? Find(
            IReadOnlyDictionary<string, Guid> map, string? legacy, string? month, string code, string missingCode, List<(string Code, string? Value)> found)
        {
            if (legacy is null)
            {
                // Every Professional Period needs one (owner, 2026-12-01): an empty value, current or of any month of the history,
                // is migrated empty and listed in one Data Issue per Professional ("current; 2021-05; …": the start months of the
                // history rows), never skipped.
                found.Add((missingCode, month ?? CurrentToken));
                return null;
            }

            if (map.TryGetValue(legacy, out var id))
            {
                return id;
            }

            if (!DryRun)
            {
                found.Add((code, month is null ? legacy : $"{month}: {legacy}"));
            }

            return null;
        }
    }

    private const string Actor = "migration";
    private const string CategorySource = "ldesk.cad_categoria";
    private const string ProfessionalSource = "ldesk.cad_profissional";

    public string Name => "time-expense.professionals";

    /// <summary>After Legal's Persons, Clients and Matters (order 100): every Professional's Person must exist.</summary>
    public int Order => 200;

    /// <summary>Every LegalDesk 12 column this step reads (docs/specs/migration-professionals.md); the rest is archived only.</summary>
    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        .. Columns("CAD_CATEGORIA", "ID_CATEGORIA", "SIGLA", "NOME", "ATIVO", "LIMITE_HORAS"),
        .. Columns("CAD_PROFISSIONAL", "ID_PROFISSIONAL", "ID_PESSOA", "SIGLA", "APELIDO", "OAB", "ID_CATEGORIA", "SOCIO", "REVISOR", "HORAS_DIA",
            "DATA_ENTRADA", "DATA_SAIDA", "VIRTUAL", "ID_ESCRITORIO", "ID_GRUPOJURIDICO"),
        .. Columns("CAD_RESUMOHISTORICO", "ID_RESUMOHISTORICO", "ID_PROFISSIONAL", "ANO_MES_INICIAL", "ANO_MES_FINAL", "ID_CATEGORIA", "HORAS_DIA",
            "ID_ESCRITORIO", "ID_GRUPOJURIDICO"),
    ];

    /// <summary>
    /// The legacy tables of Professionals and Categories, archived with every column (ADR-0030; docs/legacy/professionals-time-mapping.md):
    /// the back-office history, absences, bank accounts, photo and Category names per language (absent from front-office
    /// installs), and the SISJURI v11 counterparts (lawyer, its monthly history <c>CAD_ADVOGADO_HIST</c> behind the view
    /// <c>RCR.ADVOGADO_ANOMES</c>, categories and their names per language, bank accounts). Work Groups,
    /// practice groups, rates and managerial tables belong to their own slices.
    /// </summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "CAD_PROFISSIONAL_HISTORICO", "CAD_PROFISSIONAL_AUSENCIA", "CAD_PROF_CONTACORRENTE", "CAD_DADOS_PROFISSIONAL",
        "CAD_IDIOMA_CATEGORIA",
        "RCR.ADVOGADO", "SSJR.CAD_ADVOGADO_HIST", "RCR.CATADVG", "RCR.ADVGCONTACORRENTE", "SSJR.CAD_IDIOMA_CATADVG",
    ];

    /// <summary>The Intentional Divergences of this mapping (docs/specs/migration-professionals.md), explained in the Migration Report.</summary>
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("initials-taken", "spec:professionals"), // initials already taken get a ~2 suffix: initials are unique
        new("daily-hour-limit-not-positive", "adr-0044"), // LIMITE_HORAS ≤ 0 would refuse every entry: no limit instead
        new("daily-hour-limit-over-24h", "adr-0044"), // LIMITE_HORAS above 24: 24 hours
    ];

    private static IEnumerable<string> Columns(string table, params string[] columns) => columns.Select(c => $"{table}.{c}");

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        db.SuppressOutbox = true; // Billing's Parity Run values every migrated entry (ADR-0041 §7)
        issues.Clear();
        var s = context.Source.Schema;
        var categories = await LoadCategoriesAsync(context, s, ct);
        var migrated = await LoadProfessionalsAsync(context, s, categories, ct);

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
            // Data Issues for the Tenant (ADR-0028); issues no longer raised for a migrated record were fixed in the legacy.
            await dataIssues.SyncMigrationIssuesAsync(TimeExpenseDataIssues.Professional, migrated, issues, ct);
            await TotalsAsync(context, ct);
        }
    }

    private async Task<Dictionary<string, Category>> LoadCategoriesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("category");
        var existing = await db.Categories.Where(c => c.LegacySource == CategorySource).ToDictionaryAsync(c => c.LegacyId!, ct);
        var result = new Dictionary<string, Category>(StringComparer.Ordinal);
        foreach (var row in await ReadAsync(context, $"SELECT c.id_categoria, c.sigla, c.nome, c.ativo, c.limite_horas FROM {s}.cad_categoria c ORDER BY c.id_categoria", ct))
        {
            report.CountRead();
            var legacyId = row.Text("ID_CATEGORIA")!;
            // SIGLA and NOME are NOT NULL in LegalDesk 12 with the same lengths as here; a blank one would be a damaged row.
            var data = new CategoryData(row.Text("SIGLA") ?? legacyId[..Math.Min(legacyId.Length, Category.CodeMaxLength)], row.Text("NOME") ?? row.Text("SIGLA") ?? legacyId,
                row.Text("ATIVO") != "N", DailyLimit(row.Decimal("LIMITE_HORAS"), report, legacyId));
            if (existing.TryGetValue(legacyId, out var category))
            {
                category.Update(data, Actor, clock.Now);
                report.CountUpdated();
            }
            else
            {
                category = Category.Create(data, Actor, clock.Now);
                category.SetLegacyKey(CategorySource, legacyId);
                db.Categories.Add(category);
                report.CountCreated();
            }

            result[legacyId] = category;
        }

        return result;
    }

    private async Task<List<Guid>> LoadProfessionalsAsync(PreloadContext context, string s, Dictionary<string, Category> categories, CancellationToken ct)
    {
        var report = context.Report.For("professional");
        var rows = await ReadAsync(context, $"""
            SELECT f.id_profissional, f.id_pessoa, f.sigla, f.apelido, f.oab, f.id_categoria, f.socio, f.revisor, f.horas_dia, f.virtual,
                   f.id_escritorio, f.id_grupojuridico,
                   TO_CHAR(f.data_entrada AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS entrada,
                   TO_CHAR(f.data_saida AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS saida,
                   p.tipo AS pessoa_tipo, p.estrangeiro AS pessoa_estrangeiro
            FROM {s}.cad_profissional f
            LEFT JOIN {s}.cad_pessoa p ON p.id_pessoa = f.id_pessoa
            ORDER BY f.id_profissional
            """, ct);
        var history = (await ReadAsync(context, $"""
            SELECT h.id_resumohistorico, h.id_profissional, h.ano_mes_inicial, h.ano_mes_final, h.id_categoria, h.horas_dia,
                   h.id_escritorio, h.id_grupojuridico
            FROM {s}.cad_resumohistorico h
            ORDER BY h.id_profissional, h.ano_mes_inicial, h.ano_mes_final, h.id_resumohistorico
            """, ct)).GroupBy(h => h.Text("ID_PROFISSIONAL")!).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var periodReport = context.Report.For("professional-period");
        periodReport.RowForRow = false; // periods are rebuilt from the monthly history, not one per legacy row
        periodReport.AddRead(history.Values.Sum(h => h.Count));

        var personIds = await persons.FindByLegacyIdsAsync(LegalLegacySources.Person, rows.Select(r => r.Text("ID_PESSOA")).OfType<string>().ToList(), ct);
        var existing = await db.Professionals.Where(p => p.LegacySource == ProfessionalSource).ToDictionaryAsync(p => p.LegacyId!, ct);
        var takenInitials = (await db.Professionals.Where(p => p.LegacySource != ProfessionalSource || p.LegacySource == null).Select(p => p.Initials).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var today = clock.Today;
        var migrated = new List<(Professional Professional, string LegacyId)>();
        // Offices and Practice Groups migrated by Legal's step 90 (docs/specs/pilot-fields.md §5); none yet in a dry run.
        var legacyEntries = rows.Concat(history.Values.SelectMany(h => h)).ToList();
        entries = new Entries(
            await referenceLists.FindByLegacyIdsAsync(ReferenceList.Office, "ldesk.cad_escritorio",
                legacyEntries.Select(r => r.Text("ID_ESCRITORIO")).OfType<string>().Distinct().ToList(), ct),
            await referenceLists.FindByLegacyIdsAsync(ReferenceList.PracticeGroup, "ldesk.cad_grupojuridico",
                legacyEntries.Select(r => r.Text("ID_GRUPOJURIDICO")).OfType<string>().Distinct().ToList(), ct),
            context.DryRun);

        foreach (var row in rows)
        {
            report.CountRead();
            var legacyId = row.Text("ID_PROFISSIONAL")!;
            var found = new List<(string Code, string? Value)>();
            if (!personIds.TryGetValue(row.Text("ID_PESSOA") ?? "", out var personId))
            {
                // Legal's step migrates every Person behind a Professional; in a dry run nothing was written yet, so only a
                // missing CAD_PESSOA row is a problem then.
                if (!context.DryRun || row.Text("PESSOA_TIPO") is null)
                {
                    report.Problem("person-not-migrated", legacyId);
                    continue;
                }
            }

            if (!categories.TryGetValue(row.Text("ID_CATEGORIA") ?? "", out var category))
            {
                report.Problem("category-not-migrated", legacyId); // ID_CATEGORIA is NOT NULL with a foreign key: a damaged copy
                continue;
            }

            if (row.Date("ENTRADA") is not { } startedOn)
            {
                report.Problem("missing-start-date", legacyId); // DATA_ENTRADA is NOT NULL: a damaged copy
                continue;
            }

            if (row.Text("PESSOA_ESTRANGEIRO") == "S" || row.Text("PESSOA_TIPO") is not "F")
            {
                found.Add((TimeExpenseDataIssues.PersonNotIndividual, row.Text("PESSOA_TIPO")));
            }

            if (row.Text("VIRTUAL") == "S")
            {
                found.Add((TimeExpenseDataIssues.VirtualProfessional, null));
            }

            var leftOn = row.Date("SAIDA");
            if (leftOn is { } l && l < startedOn)
            {
                found.Add((TimeExpenseDataIssues.EndDateBeforeStartDate, l.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                leftOn = startedOn;
            }
            else if (leftOn is { } f && f > today)
            {
                // Any end date makes a Professional inactive at once in LegalDesk 12 (LancamentoProfissionalInativo ignores the
                // date), so it stays Inactive; the date is kept and flagged, since the new platform refuses a future end date.
                found.Add((TimeExpenseDataIssues.EndDateInFuture, f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }

            var initials = (row.Text("SIGLA") ?? legacyId).ToUpperInvariant();
            if (!takenInitials.Add(initials))
            {
                // Unique per licence in LegalDesk 12, but a Professional created here before the Cutover may hold it.
                report.Warning("initials-taken", legacyId);
                initials = Unique(initials, takenInitials);
            }

            var partner = row.Text("SOCIO") == "S";
            var current = new PeriodValues(category.Id, partner, Hours(row.Decimal("HORAS_DIA"), found),
                entries.Office(row.Text("ID_ESCRITORIO"), null, found), entries.Group(row.Text("ID_GRUPOJURIDICO"), null, found));
            var periods = Periods(history.GetValueOrDefault(legacyId) ?? [], categories, current, startedOn, today, found,
                existing.GetValueOrDefault(legacyId)?.Periods ?? []);
            var data = new ProfessionalData(initials, row.Text("APELIDO"), row.Text("OAB"), row.Text("REVISOR") == "S", startedOn, null, null, null);
            var status = leftOn is null ? ProfessionalStatus.Active : ProfessionalStatus.Inactive;
            context.Report.For("professional-period").AddCreated(periods.Count);

            if (context.DryRun)
            {
                report.CountCreated();
                // One per code, as the real run raises them (the Readiness Scan counts Professionals, not months).
                foreach (var (code, _) in JoinMissingEntries(found))
                {
                    report.Issue(code, legacyId);
                }

                continue;
            }

            if (existing.TryGetValue(legacyId, out var professional))
            {
                // Keep what only the new platform has: the sign-in, notes and Custom Field values. The periods are set below,
                // keeping their ids.
                professional.ApplyLegacyData(data with { Login = professional.Login, Notes = professional.Notes, CustomFields = professional.CustomFields },
                    Actor, clock.Now);
                report.CountUpdated();
                if (professional.Status != status)
                {
                    // Deactivated or reactivated in the legacy system since the last run: the history says so.
                    db.StatusChanges.Add(status == ProfessionalStatus.Inactive
                        ? StatusChange.For(professional.Id, StatusChangeKind.Deactivated, "Left the firm (legacy end date)", Actor, LeftAt(leftOn!.Value, today))
                        : StatusChange.For(professional.Id, StatusChangeKind.Reactivated, "Active again in the legacy system", Actor, clock.Now));
                }
            }
            else
            {
                professional = Professional.Create(personId, data, current, Actor, clock.Now);
                professional.SetLegacyKey(ProfessionalSource, legacyId);
                db.Professionals.Add(professional);
                report.CountCreated();
                if (status == ProfessionalStatus.Inactive)
                {
                    db.StatusChanges.Add(StatusChange.For(professional.Id, StatusChangeKind.Deactivated, "Left the firm (legacy end date)", Actor, LeftAt(leftOn!.Value, today)));
                }
            }

            professional.ApplyLegacyState(personId, status, leftOn, periods, clock.Now);
            migrated.Add((professional, legacyId));
            foreach (var (code, value) in JoinMissingEntries(found))
            {
                Raise(report, professional.Id, code, legacyId, value);
            }
        }

        // Two legacy rows for one person (or Persons the Tenant merged): both migrated, each with a Data Issue.
        foreach (var group in SharedPersons(migrated))
        {
            foreach (var (professional, legacyId) in group)
            {
                var others = string.Join(", ", group.Where(o => o.LegacyId != legacyId).Select(o => o.Professional.Initials).Order(StringComparer.Ordinal));
                Raise(report, professional.Id, TimeExpenseDataIssues.SharedPerson, legacyId, others);
            }
        }

        return migrated.Select(m => m.Professional.Id).ToList();
    }

    /// <summary>
    /// The Professional Periods from <c>CAD_RESUMOHISTORICO</c> (one row per run of months with the same values, open row
    /// ending <c>9999-12</c>), following docs/specs/migration-professionals.md. Each month takes the values of the row covering
    /// it that starts latest, so a row nested inside another interrupts it and the outer row resumes after it ends. Months no
    /// row covers keep the previous values (<c>history-gap</c>); overlapping rows raise <c>history-overlap</c>. Equal neighbours
    /// merge, the first period reaches back to the start month, and current values that differ from the latest row start a
    /// new period. The partner flag is not in the install's history: the current one applies to every period.
    /// </summary>
    private List<(DateOnly StartsOn, PeriodValues Values)> Periods(
        List<Row> history, Dictionary<string, Category> categories, PeriodValues current, DateOnly startedOn, DateOnly today, List<(string Code, string? Value)> found,
        IReadOnlyList<ProfessionalPeriod> migrated)
    {
        var open = new DateOnly(9999, 12, 1);
        var rows = new List<(DateOnly Start, DateOnly End, PeriodValues Values)>();
        foreach (var row in history)
        {
            if (Month(row.Text("ANO_MES_INICIAL")) is not { } start)
            {
                found.Add((TimeExpenseDataIssues.HistoryInvalidMonth, row.Text("ANO_MES_INICIAL")));
                continue;
            }

            var categoryId = current.CategoryId;
            if (row.Text("ID_CATEGORIA") is { } legacyCategory && categories.TryGetValue(legacyCategory, out var category))
            {
                categoryId = category.Id;
            }
            else
            {
                found.Add((TimeExpenseDataIssues.HistoryCategoryMissing, $"{start:yyyy-MM}"));
            }

            var end = Month(row.Text("ANO_MES_FINAL")) is { } e && e >= start ? e : start;
            rows.Add((start, end, new PeriodValues(categoryId, current.Partner, Hours(row.Decimal("HORAS_DIA"), found),
                entries.Office(row.Text("ID_ESCRITORIO"), $"{start:yyyy-MM}", found), entries.Group(row.Text("ID_GRUPOJURIDICO"), $"{start:yyyy-MM}", found))));
        }

        var startMonth = Professional.Month(startedOn);
        if (rows.Count == 0)
        {
            return [(startMonth, current)];
        }

        rows = rows.OrderBy(r => r.Start).ThenBy(r => r.End).ToList();
        for (int i = 1, j = 0; i < rows.Count; j = rows[i].End > rows[j].End ? i : j, i++)
        {
            if (rows[i].Start <= rows[j].End)
            {
                var overlapEnd = rows[i].End < rows[j].End ? rows[i].End : rows[j].End;
                found.Add((TimeExpenseDataIssues.HistoryOverlap, $"{rows[i].Start:yyyy-MM}..{overlapEnd:yyyy-MM}"));
            }
        }

        // The months where the answer can change: every start, and the month after every end.
        var breaks = rows.Select(r => r.Start).Concat(rows.Where(r => r.End < open).Select(r => r.End.AddMonths(1))).Distinct().Order().ToList();
        var lastEnd = rows.Max(r => r.End);
        var list = new List<(DateOnly StartsOn, PeriodValues Values)>();
        for (var b = 0; b < breaks.Count && breaks[b] <= lastEnd; b++)
        {
            var month = breaks[b];
            var covering = rows.Where(r => r.Start <= month && month <= r.End).ToList();
            if (covering.Count == 0)
            {
                var until = rows.Where(r => r.Start > month).Select(r => r.Start).DefaultIfEmpty(month.AddMonths(1)).Min().AddMonths(-1);
                found.Add((TimeExpenseDataIssues.HistoryGap, $"{month:yyyy-MM}..{until:yyyy-MM}"));
                continue; // the previous period carries on through the gap
            }

            var values = covering.OrderBy(r => r.Start).ThenBy(r => r.End).Last().Values;
            if (list.Count == 0 || list[^1].Values != values)
            {
                list.Add((month, values));
            }
        }

        if (list[0].StartsOn > startMonth)
        {
            list[0] = (startMonth, list[0].Values);
        }

        if (list[^1].Values != current)
        {
            var latest = list[^1];
            found.Add((TimeExpenseDataIssues.HistoryCurrentMismatch, $"{latest.StartsOn:yyyy-MM}"));
            var thisMonth = Professional.Month(today);
            var from = lastEnd < thisMonth ? lastEnd.AddMonths(1) : thisMonth;
            // A rerun in a later month keeps the start an earlier run gave the current values (the month it first ran), so the
            // period keeps its id and the months in between keep the current values: the Pre-load is the same in any month.
            if (migrated.Where(p => p.StartsOn > latest.StartsOn && p.StartsOn < from && p.Values == current).Select(p => (DateOnly?)p.StartsOn).Min() is { } earlier)
            {
                from = earlier;
            }
            if (from <= latest.StartsOn)
            {
                list[^1] = (latest.StartsOn, current);
            }
            else
            {
                list.Add((from, current));
            }
        }

        return list;
    }

    /// <summary>When a legacy end date is recorded in the status history: noon in Brasília that day, or now if it is in the future.</summary>
    private DateTimeOffset LeftAt(DateOnly leftOn, DateOnly today) =>
        leftOn > today ? clock.Now : new DateTimeOffset(leftOn.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(-3)).ToUniversalTime();

    /// <summary>
    /// Two or more <b>active</b> Professionals on one Person (two legacy rows, or Persons the Tenant merged): each gets a Data
    /// Issue, which resolves when at most one stays active (<see cref="TimeExpenseDataIssues.ResolveSharedPersonAsync"/>).
    /// </summary>
    private static IEnumerable<IGrouping<Guid, (Professional Professional, string LegacyId)>> SharedPersons(List<(Professional Professional, string LegacyId)> migrated) =>
        migrated.Where(m => m.Professional.Status == ProfessionalStatus.Active).GroupBy(m => m.Professional.PersonId).Where(g => g.Count() > 1);

    /// <summary>A legacy <c>YYYY-MM</c> month as its first day; <c>9999-12</c> (open) and anything unreadable as null or the far future.</summary>
    private static DateOnly? Month(string? yearMonth) =>
        DateOnly.TryParseExact($"{yearMonth}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) ? month : null;

    /// <summary>Expected hours per day, two decimals, within 0–24 (a value outside is limited, with a Data Issue).</summary>
    private static decimal Hours(decimal? value, List<(string Code, string? Value)> found)
    {
        var hours = Math.Round(value ?? 0m, 2, MidpointRounding.AwayFromZero);
        if (hours is >= 0 and <= 24)
        {
            return hours;
        }

        found.Add((TimeExpenseDataIssues.InvalidDailyHours, value?.ToString(CultureInfo.InvariantCulture)));
        return Math.Clamp(hours, 0m, 24m);
    }

    private static string Unique(string initials, HashSet<string> taken)
    {
        for (var n = 2; ; n++)
        {
            var suffix = $"~{n}";
            var candidate = initials[..Math.Min(initials.Length, Professional.InitialsMaxLength - suffix.Length)] + suffix;
            if (taken.Add(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>A Data Issue for the Tenant (written after the load) and its code in the shareable report (codes only).</summary>
    private void Raise(EntityReport report, Guid recordId, string code, string legacyId, string? legacyValue)
    {
        report.Issue(code, legacyId);
        issues.Add(new DataIssueInput(TimeExpenseDataIssues.Professional, recordId, code, legacyId, legacyValue));
    }

    private async Task TotalsAsync(PreloadContext context, CancellationToken ct)
    {
        var totals = context.Report.For("professional").Totals;
        foreach (var g in await db.Professionals.Where(p => p.LegacySource == ProfessionalSource).GroupBy(p => p.Status)
            .Select(g => new { g.Key, Count = g.LongCount() }).ToListAsync(ct))
        {
            totals[$"status:{g.Key}"] = g.Count;
        }

        totals["withLogin"] = await db.Professionals.LongCountAsync(p => p.LegacySource == ProfessionalSource && p.Login != null, ct);
        var categoryTotals = context.Report.For("category").Totals;
        categoryTotals["active"] = await db.Categories.LongCountAsync(c => c.LegacySource == CategorySource && c.Active, ct);
    }

    /// <summary>
    /// The Daily Hour Limit from <c>LIMITE_HORAS</c> (hours; null is no limit, as in <c>TimesheetEstagiario.cs:72</c>). Whole minutes
    /// round down: entries are whole minutes, so "sum ≤ hours × 60" holds exactly when "sum ≤ ⌊hours × 60⌋". More than 24 hours
    /// is 24 (the day's own limit). Zero or less would refuse every entry: it is dropped, with a warning.
    /// </summary>
    private static int? DailyLimit(decimal? hours, EntityReport report, string legacyId)
    {
        if (hours is not { } h)
        {
            return null;
        }

        if (h <= 0)
        {
            report.Warning("daily-hour-limit-not-positive", legacyId);
            return null;
        }

        if (h > 24)
        {
            report.Warning("daily-hour-limit-over-24h", legacyId); // no day has more: the limit is 24 hours, which the day already has
        }

        return (int)Math.Min(Math.Floor(h * 60m), TimeEntryRules.MinutesPerDay) is var minutes && minutes >= 1 ? minutes : 1;
    }

    private static async Task<List<Row>> ReadAsync(PreloadContext context, string sql, CancellationToken ct)
    {
        var rows = new List<Row>();
        await foreach (var row in context.Source.QueryAsync(sql, ct))
        {
            rows.Add(new Row(row));
        }

        return rows;
    }

    /// <summary>A legacy row with typed accessors; blank strings read as null.</summary>
    private sealed record Row(IReadOnlyDictionary<string, object?> Values)
    {
        public string? Text(string column) =>
            Values.GetValueOrDefault(column) is { } v && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

        public decimal? Decimal(string column) =>
            Values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;

        public DateOnly? Date(string column) =>
            Text(column) is { } s ? DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
    }
}
