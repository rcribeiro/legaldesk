using LegalDesk.Host.Migration;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// LegalDesk 12 Shared Entries (<c>FAT_TIMESHEETVINCULADO</c>) become Shared Entries by legacy key (docs/specs/timesheet-productivity.md
/// §6). Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class SharedEntriesPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Every_shared_entry_migrates_once_with_its_status_link_and_issues()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = (await PreloadRunner.RunAsync(services, "shared_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("shared-entry");
        Assert.Equal((5L, 5L), (first.Read, first.Created)); // nothing merged, nothing skipped
        Assert.Contains(first.Issues, i => i.Code == "unknown-shared-status" && i.LegacyId == "tv-4");
        Assert.Contains(first.Issues, i => i.Code == "duplicate-shared-entry" && i.LegacyId == "tv-5");
        var second = (await PreloadRunner.RunAsync(services, "shared_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("shared-entry");
        Assert.Equal((0L, 5L), (second.Created, second.Updated));

        await using var tenant = services.CreateTenantScope("shared_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var offers = await db.SharedEntries.AsNoTracking().Where(s => s.LegacyId != null).ToDictionaryAsync(s => s.LegacyId!, ct);
        var colleagueEntry = await db.TimeEntries.AsNoTracking().SingleAsync(e => e.LegacyId == "ts-2", ct);

        // Accepted with the colleague's entry; time kept in step, the narrative not (SINCRONIZA_DESCRICAO = 'N').
        Assert.Equal((SharedEntryStatus.Accepted, colleagueEntry.Id, true, false, "outro.ficticio"),
            (offers["tv-1"].Status, offers["tv-1"].ColleagueEntryId, offers["tv-1"].SyncTime, offers["tv-1"].SyncNarrative, offers["tv-1"].AnsweredBy));
        Assert.Equal((SharedEntryStatus.Pending, (Guid?)null, null as string), (offers["tv-2"].Status, offers["tv-2"].ColleagueEntryId, offers["tv-2"].AnsweredBy));
        Assert.Equal(SharedEntryStatus.Rejected, offers["tv-3"].Status);
        Assert.Equal(SharedEntryStatus.Pending, offers["tv-4"].Status);
        Assert.Equal(new DateTimeOffset(2024, 3, 4, 21, 0, 0, TimeSpan.Zero), offers["tv-1"].OfferedAt);
    }
}
