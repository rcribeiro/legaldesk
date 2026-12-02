using LegalDesk.Host.Migration;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>The Pre-load of LegalDesk 12's term list into Narrative Shortcuts (docs/specs/timesheet-productivity.md §6).</summary>
public sealed class NarrativeShortcutsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_keeps_every_term_active_or_not_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = (await PreloadRunner.RunAsync(services, "shortcut_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("narrative-shortcut");
        Assert.Equal((4L, 4L), (first.Read, first.Created)); // nothing skipped or merged
        Assert.Contains(first.Issues, i => i.Code == "narrative-shortcut-duplicate-active" && i.LegacyId == "ts-pí");
        Assert.Contains(first.Issues, i => i.Code == "narrative-shortcut-unexpandable" && i.LegacyId == "ts-p-i");
        var second = (await PreloadRunner.RunAsync(services, "shortcut_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("narrative-shortcut");
        Assert.Equal((0L, 4L), (second.Created, second.Updated));

        await using var tenant = services.CreateTenantScope("shortcut_preload");
        var shortcuts = await tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().NarrativeShortcuts.AsNoTracking().ToListAsync(ct);
        shortcuts = [.. shortcuts.OrderBy(s => s.LegacyId, StringComparer.Ordinal)];
        Assert.Equal(
            [("P I", "petição com espaço", true), ("PI", "petição inicial", true), ("PI", "peça inicial", false), ("PÍ", "petição inicial acentuada", false)],
            shortcuts.Select(s => (s.Abbreviation, s.Expansion, s.Active)));
    }
}
