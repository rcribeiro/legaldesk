using System.Text.RegularExpressions;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Every warning a Pre-load step reports is an Intentional Divergence the Migration Report explains (ADR-0028): declared by a
/// registered step, with the decision behind it, and worded in pt-BR, en and es on the report screen.
/// </summary>
public sealed partial class IntentionalDivergenceCatalogueTests(DatabaseFixture database)
{
    private const string WebMessages = "web/src/features/migration-report/messages.ts";

    [Fact]
    public async Task Every_warning_code_a_step_reports_is_catalogued_and_explained_in_three_languages()
    {
        var root = RepositoryRoot();
        var emitted = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var code = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            var definesWarning = file.EndsWith(Path.Combine("Migration.Contracts", "Preload.cs"), StringComparison.Ordinal); // EntityReport.Warning itself
            Assert.False(!definesWarning && WarningsAdd().IsMatch(code), $"{Path.GetRelativePath(root, file)}: report warnings with report.Warning(\"code\", …), so this test sees them.");
            foreach (Match call in WarningCall().Matches(code))
            {
                // A literal code, so this test can see it; a computed one could slip past the catalogue.
                Assert.True(call.Groups["code"].Success, $"{Path.GetRelativePath(root, file)}: report.Warning(...) must take a literal code.");
                emitted.Add(call.Groups["code"].Value);
            }
        }

        Assert.Contains("branch-code", emitted); // the scan works

        var catalogue = await CatalogueAsync();
        Assert.Empty(emitted.Except(catalogue.Keys, StringComparer.Ordinal));
        Assert.All(catalogue, d => Assert.False(string.IsNullOrWhiteSpace(d.Value), $"{d.Key}: say where it was decided"));

        var messages = await File.ReadAllTextAsync(Path.Combine(root, WebMessages), TestContext.Current.CancellationToken);
        foreach (var key in catalogue.Keys.SelectMany(c => new[] { $"divergence:{c}", $"divergence:{c}.help" }).Concat(catalogue.Values.Distinct().Select(d => $"decision:{d}")))
        {
            // Once per language, never empty (the text may continue on the next line after Prettier wraps it).
            var translations = Regex.Matches(messages, $"\"{Regex.Escape(key)}\":\\s*\"(?<text>[^\"]*)\"");
            Assert.True(translations.Count == 3, $"{key}: expected pt-BR, en and es in {WebMessages}, found {translations.Count}");
            Assert.All(translations, t => Assert.False(string.IsNullOrWhiteSpace(t.Groups["text"].Value), $"{key} is empty"));
        }
    }

    [Fact]
    public async Task Every_problem_the_settings_step_can_report_is_explained_in_three_languages()
    {
        var messages = await File.ReadAllTextAsync(Path.Combine(RepositoryRoot(), WebMessages), TestContext.Current.CancellationToken);
        foreach (var code in LegalDesk.Modules.TimeExpense.Preload.TimeExpenseSettingsPreload.ProblemCodes
            .Concat(LegalDesk.Modules.Legal.Preload.NumberingSettingsPreload.ProblemCodes).Concat(LegalDesk.Modules.Billing.Preload.FixedFeeSettingsPreload.ProblemCodes).Distinct(StringComparer.Ordinal))
        {
            var translations = Regex.Matches(messages, $"\"problem:{Regex.Escape(code)}\":\\s*\"(?<text>[^\"]*)\"");
            Assert.True(translations.Count == 3, $"problem:{code}: expected pt-BR, en and es in {WebMessages}, found {translations.Count}");
        }
    }

    /// <summary>Every registered step's divergences, code → where it was decided.</summary>
    private async Task<Dictionary<string, string>> CatalogueAsync()
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("divergences", "Synthetic Firm", TestContext.Current.CancellationToken);
        }

        await using var tenant = factory.Services.CreateTenantScope("divergences");
        var divergences = tenant.ServiceProvider.GetServices<IPreloadStep>().SelectMany(s => s.Divergences).ToList();
        Assert.Equal(divergences.Count, divergences.Select(d => d.Code).Distinct(StringComparer.Ordinal).Count()); // one decision per code
        return divergences.ToDictionary(d => d.Code, d => d.DecidedIn, StringComparer.Ordinal);
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "LegalDesk.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("LegalDesk.sln not found above the test binaries: run the tests from a checkout.");
    }

    /// <summary><c>.Warning("code", …)</c> calls; the code group is missing when the first argument is not a literal.</summary>
    [GeneratedRegex("""\.Warning\(\s*(?:"(?<code>[^"]+)")?""")]
    private static partial Regex WarningCall();

    /// <summary>Adding to <c>EntityReport.Warnings</c> directly, which would bypass the scan above.</summary>
    [GeneratedRegex("""Warnings\.Add\(""")]
    private static partial Regex WarningsAdd();
}
