using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.TimeExpense.Demo;

/// <summary>
/// The demo Tenant's Categories, Professionals, Work Groups and Time Entries (<c>make seed</c>; SYNTHETIC data only, ADR-0015).
/// Each method finds what an earlier run made and makes it only when missing, through the services the screens use. The seed acts
/// as an Administrator (not subject to the timesheet rules, ADR-0036 §5) but records each entry under the login of whoever would
/// have typed it.
/// </summary>
public sealed class TimeExpenseDemoData(IServiceProvider services)
{
    private static readonly IReadOnlySet<string> Everything = Permissions.All.Select(p => p.Key).ToHashSet();

    private TimeExpenseDbContext Db => services.GetRequiredService<TimeExpenseDbContext>();

    private static Actor As(string login) => new(login, ["tenant-admin", "user"], Everything);

    public async Task<Guid> EnsureCategoryAsync(string code, string name, CancellationToken ct)
    {
        if (await Db.Categories.AsNoTracking().Where(c => c.Code == code).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        return Check(await services.GetRequiredService<CategoryService>().CreateAsync(new CategoryData(code, name, Active: true), As("seed"), ct), $"category {code}").Id;
    }

    /// <summary>The Professional who signs in as <paramref name="login"/>, if any.</summary>
    public async Task<Guid?> FindProfessionalAsync(string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        return await Db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// The Professional who signs in as <paramref name="login"/>, made if missing on the Person <paramref name="personId"/>. One that
    /// already exists (an earlier run, or a test that linked the login) is kept as it is.
    /// </summary>
    public async Task<Guid> EnsureProfessionalAsync(
        string login, Guid personId, string initials, Guid categoryId, bool partner, bool reviewer, Guid officeId, Guid practiceGroupId, DateOnly startedOn,
        CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        if (await Db.Professionals.AsNoTracking().Where(p => (normalized != null && p.Login == normalized) || p.PersonId == personId).OrderBy(p => p.Login == normalized ? 0 : 1)
            .Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var data = new ProfessionalData(initials, null, null, reviewer, startedOn, normalized, "Dados sintéticos de demonstração.", null);
        var period = new PeriodInput(categoryId, partner, 8m, OfficeId: officeId, PracticeGroupId: practiceGroupId);
        return Check(await services.GetRequiredService<ProfessionalService>().CreateAsync(new CreateProfessional(personId, data, period), As("seed"), ct),
            $"professional {login}").Id;
    }

    /// <summary>
    /// The Activity Type named <paramref name="name"/>, made if missing. With <paramref name="defaultNarrative"/>, one only the seed
    /// ever saved that has no Default Narrative gets it once; a User's change (a cleared narrative included) stays as it is.
    /// </summary>
    public async Task<Guid> EnsureActivityTypeAsync(string name, CancellationToken ct, string? defaultNarrative = null)
    {
        var service = services.GetRequiredService<ActivityTypeService>();
        if (await Db.ActivityTypes.AsNoTracking().Where(a => a.Name == name).Select(a => new { a.Id, a.Version, a.Active, a.DefaultNarrative, a.UpdatedBy })
            .FirstOrDefaultAsync(ct) is { } found)
        {
            if (defaultNarrative is not null && found.DefaultNarrative is null && found.UpdatedBy == "seed")
            {
                Check(await service.UpdateAsync(found.Id, found.Version, new ActivityTypeData(name, found.Active, defaultNarrative), As("seed"), ct),
                    $"default narrative of {name}");
            }

            return found.Id;
        }

        return Check(await service.CreateAsync(new ActivityTypeData(name, Active: true, defaultNarrative), As("seed"), ct), $"activity type {name}").Id;
    }

    /// <summary>
    /// A Work Group for Time Entries named <paramref name="name"/>, made if missing, with its Leaders and Members, every membership
    /// from <paramref name="since"/> (the Professionals' start) so Leaders see their team's earlier time. A group an earlier run made
    /// with later first days (the seed used to start them on the day it ran) gets them moved back; anything else is left as it is.
    /// </summary>
    public async Task<Guid> EnsureWorkGroupAsync(string name, IReadOnlyList<Guid> leaders, IReadOnlyList<Guid> members, DateOnly since, CancellationToken ct)
    {
        var people = leaders.Select(l => new WorkGroupMemberInput(l, WorkGroupRole.Leader, since))
            .Concat(members.Select(m => new WorkGroupMemberInput(m, WorkGroupRole.Member, since))).ToList();
        var existing = await Db.WorkGroups.AsNoTracking().Where(g => g.Name == name)
            .Select(g => new { g.Id, g.Version, Late = g.Memberships.Any(m => m.LeftOn == null && m.JoinedOn > since) })
            .FirstOrDefaultAsync(ct);
        var service = services.GetRequiredService<WorkGroupService>();
        if (existing is null)
        {
            var input = new WorkGroupInput(name, true, [WorkGroupPurpose.TimeEntries], [WorkGroupRight.Record, WorkGroupRight.Change], false, []);
            return Check(await service.CreateAsync(input, people, As("seed"), ct), $"work group {name}").Id;
        }

        if (existing.Late)
        {
            // Only the seeded people, only moved back: a membership someone added or ended on the screen stays as it is.
            var current = await Db.WorkGroups.AsNoTracking().Where(g => g.Id == existing.Id)
                .SelectMany(g => g.Memberships.Where(m => m.LeftOn == null).Select(m => new { m.ProfessionalId, m.Role, m.JoinedOn }))
                .ToListAsync(ct);
            var wanted = current.Select(m => new WorkGroupMemberInput(m.ProfessionalId, m.Role,
                    m.JoinedOn > since && people.Any(p => p.ProfessionalId == m.ProfessionalId && p.Role == m.Role) ? since : m.JoinedOn))
                .ToList();
            Check(await service.UpdateAsync(existing.Id, existing.Version, null, wanted, As("seed"), ct), $"work group {name} first days");
        }

        return existing.Id;
    }

    /// <summary>
    /// The Professional's Time Entries on the Matter, made only when they have none on it yet. <paramref name="recordedBy"/> is who
    /// typed them (a secretary for a partner, say).
    /// </summary>
    public async Task EnsureTimeEntriesAsync(Guid professionalId, Guid matterId, string recordedBy, IReadOnlyList<DemoTimeEntry> entries, CancellationToken ct)
    {
        if (await Db.TimeEntries.AsNoTracking().AnyAsync(e => e.ProfessionalId == professionalId && e.MatterId == matterId, ct))
        {
            return;
        }

        var service = services.GetRequiredService<TimeEntryService>();
        foreach (var e in entries)
        {
            var input = new TimeEntryInput(professionalId, matterId, e.ActivityTypeId, e.WorkedOn, e.Minutes, e.Narrative, null, Billable: true);
            Check(await service.CreateAsync(input, As(recordedBy), ct), $"time entry of {recordedBy} on {e.WorkedOn}");
        }
    }

    /// <summary>
    /// An open entry of the Professional on the Matter (not on a Pre-bill, billed or reviewed) billed as
    /// <paramref name="billedAsId"/> by <paramref name="reviewer"/> through the billing review (ADR-0053 §7), so the billed-as
    /// marker shows. Nothing when one already is. Otherwise the open entry with <paramref name="narrative"/> is chosen (any open
    /// one when it is gone or locked), and when the Professional has none open there, <paramref name="spare"/> is recorded first.
    /// False when the review refused the change (the caller reports it).
    /// </summary>
    public async Task<bool> EnsureBilledAsAsync(
        Guid professionalId, Guid matterId, string narrative, Guid billedAsId, string reviewer, DemoTimeEntry spare, CancellationToken ct)
    {
        var open = await Db.TimeEntries.AsNoTracking()
            .Where(e => e.ProfessionalId == professionalId && e.MatterId == matterId && e.BillingStatus == BillingStatus.Unbilled && !e.FixedFeeReviewed
                && !e.OnPreBill && e.BillingReviewStatus != BillingReviewStatus.Reviewed)
            .Select(e => new { e.Id, e.Version, e.Narrative, e.BilledAsProfessionalId }).ToListAsync(ct);
        if (open.Any(e => e.BilledAsProfessionalId != professionalId))
        {
            return true;
        }

        var entry = open.OrderBy(e => e.Narrative == narrative ? 0 : 1).Select(e => (e.Id, e.Version)).FirstOrDefault();
        if (entry == default)
        {
            var input = new TimeEntryInput(professionalId, matterId, spare.ActivityTypeId, spare.WorkedOn, spare.Minutes, spare.Narrative, null, Billable: true);
            var created = Check(await services.GetRequiredService<TimeEntryService>().CreateAsync(input, As(reviewer), ct), $"time entry {spare.Narrative}");
            entry = (created.Id, created.Version);
        }

        var action = new BillingReviewInput(BillingReviewActions.SetBilledAs, [new BillingReviewItem(entry.Id, entry.Version, BilledAsProfessionalId: billedAsId)], null);
        var result = Check(await services.GetRequiredService<TimeReviewService>().ActAsync(action, As(reviewer), ct), $"billed-as of {narrative}");
        return result.Done > 0;
    }

    /// <summary>The Tenant's vacation settings as published: the Complementary Time Client, the Vacation Matter and the vacation Activity Type.</summary>
    public async Task<(Guid? ClientId, Guid? MatterId, Guid? ActivityTypeId)> VacationSettingsAsync(CancellationToken ct)
    {
        var values = await services.GetRequiredService<ITenantSettings>().GetAsync(ct);
        return (values.Id(TimeExpenseSettings.ComplementaryTimeClientId), values.Id(TimeExpenseSettings.VacationMatterId),
            values.Id(TimeExpenseSettings.VacationActivityTypeId));
    }

    /// <summary>Publishes the vacation settings that are not set yet (a null argument leaves that setting as it is).</summary>
    public async Task EnsureVacationSettingsAsync(Guid? clientId, Guid? matterId, Guid? activityTypeId, CancellationToken ct)
    {
        var settings = services.GetRequiredService<ITenantSettings>();
        var values = await settings.GetAsync(ct);
        var changes = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal);
        void Set(string key, Guid? value)
        {
            if (value is not null && values.Id(key) is null)
            {
                changes[key] = TenantSettingValues.ToJson(value);
            }
        }

        Set(TimeExpenseSettings.ComplementaryTimeClientId, clientId);
        Set(TimeExpenseSettings.VacationMatterId, matterId);
        Set(TimeExpenseSettings.VacationActivityTypeId, activityTypeId);
        if (changes.Count == 0)
        {
            return;
        }

        var result = await settings.ChangeAsync(values.Version, changes, "seed", "Demonstração: férias", ct);
        if (result.Version is null)
        {
            throw new InvalidOperationException("Demo seed: could not publish the vacation settings: " + (result.ConflictMessage
                ?? string.Join("; ", result.Problems.Select(p => $"{p.Path} {p.Code}"))));
        }
    }

    /// <summary>Who the volume seed records its entries as (<c>make seed-volume</c>): how a re-run finds them.</summary>
    public const string VolumeAuthor = "seed-volume";

    /// <summary>One Time Entry through the service the screens use (a volume template, valued by the engine like any other).</summary>
    public async Task<Guid> CreateTimeEntryAsync(Guid professionalId, Guid matterId, DemoTimeEntry entry, CancellationToken ct) =>
        Check(await services.GetRequiredService<TimeEntryService>().CreateAsync(
            new TimeEntryInput(professionalId, matterId, entry.ActivityTypeId, entry.WorkedOn, entry.Minutes, entry.Narrative, null, Billable: true), As(VolumeAuthor), ct),
            $"time entry {entry.Narrative}").Id;

    /// <summary>The volume seed's template entries on the Matter (one per Professional), by Professional.</summary>
    public async Task<Dictionary<Guid, Guid>> VolumeTemplatesAsync(Guid matterId, string narrative, CancellationToken ct) =>
        (await Db.TimeEntries.AsNoTracking().Where(e => e.CreatedBy == VolumeAuthor && e.MatterId == matterId && e.Narrative == narrative)
            .Select(e => new { e.ProfessionalId, e.Id }).ToListAsync(ct))
            .GroupBy(e => e.ProfessionalId).ToDictionary(g => g.Key, g => g.Min(e => e.Id));

    /// <summary>The volume seed's entries per Matter (a re-run adds to a Matter only what it lacks).</summary>
    public async Task<Dictionary<Guid, int>> VolumeEntryCountsAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct) =>
        await Db.TimeEntries.AsNoTracking().Where(e => e.CreatedBy == VolumeAuthor && matterIds.Contains(e.MatterId))
            .GroupBy(e => e.MatterId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    /// <summary>
    /// Volume entries for <c>make seed-volume</c> (docs/specs/prebill-review.md §8 step 12), written set-based: one
    /// <c>INSERT … SELECT</c> over <c>generate_series</c> per chunk of ≤ 50,000 rows, never row by row, so the process holds only the
    /// statement text whatever the volume. Each new entry copies a template entry (the Professional, billed as the same) with the
    /// Matter, day, minutes (30 or 60, rounded up to the Tenant's Billing Increment),
    /// Activity Type and narrative spread deterministically. Columns are read from the catalogue, so a new column needs no change here.
    /// PostgreSQL only (the local stack's database).
    /// </summary>
    public async Task<int> InsertVolumeEntriesAsync(
        IReadOnlyList<(Guid MatterId, int Count)> matters, IReadOnlyList<Guid> templates, IReadOnlyList<DateOnly> days, IReadOnlyList<Guid> activityTypes,
        IReadOnlyList<string> narratives, DateOnly? deferredUntil, CancellationToken ct)
    {
        var db = Db;
        if (db.Database.ProviderName?.Contains("Oracle", StringComparison.OrdinalIgnoreCase) == true)
        {
            throw new InvalidOperationException("make seed-volume runs on PostgreSQL only (the local stack).");
        }

        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        static string Uuids(IEnumerable<Guid> ids) => $"ARRAY[{string.Join(",", ids.Select(i => $"'{i}'"))}]::uuid[]";
        static string Texts(IEnumerable<string> texts) => $"ARRAY[{string.Join(",", texts.Select(t => "'" + t.Replace("'", "''", StringComparison.Ordinal) + "'"))}]::text[]";
        // Half an hour or an hour, rounded up to the Tenant's Billing Increment as a save would round them (ADR-0044).
        var policy = await TimeEntryPolicy.ReadAsync(services.GetRequiredService<ITenantSettings>(), ct);
        var (half, hour) = (policy.RoundUp(30), policy.RoundUp(60));
        var dayArray = $"ARRAY[{string.Join(",", days.Select(d => $"'{d:yyyy-MM-dd}'"))}]::date[]";
        var columns = await db.Database.SqlQueryRaw<string>(
            "SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'time_entry' ORDER BY ordinal_position")
            .ToListAsync(ct);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["id"] = "gen_random_uuid()",
            ["matter_id"] = "v.matter_id",
            ["activity_type_id"] = $"({Uuids(activityTypes)})[1 + (g + v.k) % {activityTypes.Count}]",
            ["worked_on"] = $"({dayArray})[1 + (g * 7 + v.k) % {days.Count}]",
            ["duration_minutes"] = $"CASE WHEN (g * 13 + v.k) % 2 = 0 THEN {half} ELSE {hour} END",
            ["billable_minutes"] = "NULL",
            ["narrative"] = $"({Texts(narratives)})[1 + (g + v.k * 3) % {narratives.Count}]",
            ["narrative_search"] = $"({Texts(narratives.Select(n => ListText.SearchKey(n) ?? n))})[1 + (g + v.k * 3) % {narratives.Count}]",
            ["created_by"] = $"'{VolumeAuthor}'",
            ["updated_by"] = $"'{VolumeAuthor}'",
            ["created_at"] = "now()",
            ["updated_at"] = "now()",
            ["legacy_source"] = "NULL",
            ["legacy_id"] = "NULL",
            ["copied_from_id"] = "NULL",
            ["deferred_until"] = deferredUntil is { } d ? $"DATE '{d:yyyy-MM-dd}'" : "NULL",
            ["billing_status"] = "'Unbilled'", // whatever happened to the template since: a new entry is open
            ["on_pre_bill"] = "false",
            ["version"] = "1",
        };
        var select = string.Join(", ", columns.Select(c => overrides.TryGetValue(c, out var value) ? value : "t." + c));
        var inserted = 0;
        var chunk = new List<(Guid MatterId, int Count, int K)>();
        async Task FlushAsync()
        {
            if (chunk.Count == 0)
            {
                return;
            }

            var values = string.Join(",", chunk.Select(c => $"('{c.MatterId}'::uuid, {c.Count}, {c.K})"));
            var sql = $"INSERT INTO time_entry ({string.Join(", ", columns)}) SELECT {select} FROM (VALUES {values}) AS v(matter_id, n, k) "
                + "CROSS JOIN LATERAL generate_series(1, v.n) g "
                + $"JOIN time_entry t ON t.id = ({Uuids(templates)})[1 + (g + v.k * 5) % {templates.Count}]";
            inserted += await db.Database.ExecuteSqlRawAsync(sql, ct);
            chunk.Clear();
        }

        var rows = 0;
        var k = 0;
        foreach (var (matterId, count) in matters.Where(m => m.Count > 0))
        {
            if (rows + count > 50_000)
            {
                await FlushAsync();
                rows = 0;
            }

            chunk.Add((matterId, count, k++));
            rows += count;
        }

        await FlushAsync();
        return inserted;
    }

    /// <summary>Refreshes the planner's statistics after a volume insert.</summary>
    public Task AnalyzeAsync(CancellationToken ct) => Db.Database.ExecuteSqlRawAsync("ANALYZE time_entry", ct);

    private static T Check<T>(Outcome<T> outcome, string what) => outcome.Value is { } value && outcome.Problems.Count == 0
        ? value
        : throw new InvalidOperationException($"Demo seed: could not create {what}: " +
            string.Join("; ", outcome.Problems.Select(p => $"{p.Path} {p.Code}")) + (outcome.Stale ? " (stale)" : "") + (outcome.Forbidden ? " (forbidden)" : ""));
}

/// <summary>One demo Time Entry: the day, the time in minutes and what was done.</summary>
public sealed record DemoTimeEntry(Guid ActivityTypeId, DateOnly WorkedOn, int Minutes, string Narrative);
