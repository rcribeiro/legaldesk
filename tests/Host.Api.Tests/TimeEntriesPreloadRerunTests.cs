using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Re-running the Time Entries Pre-load (docs/specs/time-entries.md, "Pre-load") against a fake legacy source, so the legacy
/// rows can change between runs without touching the shared synthetic Oracle that other tests read.
/// </summary>
public sealed class TimeEntriesPreloadRerunTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_rerun_follows_the_legacy_values_and_resolves_the_Data_Issues_fixed_there()
    {
        const string tenant = "te_rerun";
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await LegacyMatterAndProfessionalAsync(factory, admin, tenant, ct);

        // First run: 37.5 minutes is repaired to 38 with a Data Issue.
        var source = new FakeSource();
        var first = await RunAsync(factory, tenant, source, ct);
        Assert.Equal((1L, 0L), (first.Created, first.Updated));
        Assert.Equal(["fractional-minutes:ts-1"], first.Issues.Select(f => $"{f.Code}:{f.LegacyId}"));
        Guid entryId;
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var entry = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().SingleAsync(ct);
            (entryId, var minutes, var open) = (entry.Id, entry.WorkedMinutes, entry.OpenDataIssues);
            Assert.Equal((38, 1), (minutes, open));

            // An edit made here before the Cutover: the legacy system stays authoritative, so the next run overwrites it.
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == entryId)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.Note, "Editado no LegalDesk"), ct);
        }

        // The legacy row is fixed (40 minutes): the rerun updates the entry and resolves the issue.
        source.Minutes = 40m;
        var second = await RunAsync(factory, tenant, source, ct);
        Assert.Equal((0L, 1L), (second.Created, second.Updated));
        Assert.Empty(second.Issues);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var entry = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().SingleAsync(ct);
            Assert.Equal((entryId, 40, (string?)null, 0), (entry.Id, entry.WorkedMinutes, entry.Note, entry.OpenDataIssues));
            var issue = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking().SingleAsync(i => i.RecordId == entryId, ct);
            Assert.Equal(("fractional-minutes", DataIssueStatus.Resolved), (issue.Code, issue.Status));
        }

        // Broken again in the legacy system: the same issue reopens.
        source.Minutes = 12.25m;
        await RunAsync(factory, tenant, source, ct);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var issue = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking().SingleAsync(i => i.RecordId == entryId, ct);
            Assert.Equal(DataIssueStatus.Open, issue.Status);
        }

        // Billable Time (docs/specs/time-review-by-matter.md §6): equal revised time follows (null); a revised time is kept as
        // whole minutes, a fraction rounded up with a Data Issue, never re-rounded to the increment; equal again follows again.
        source.Minutes = 40m;
        source.Revised = 25.5m;
        var revised = await RunAsync(factory, tenant, source, ct);
        Assert.Equal(["fractional-billable-minutes:ts-1"], revised.Issues.Select(f => $"{f.Code}:{f.LegacyId}"));
        Assert.Contains(revised.Warnings, w => w.Code == "billable-time-explicit");
        Assert.Equal((40L, 26L, 26L), (revised.Totals["minutes"], revised.Totals["billableMinutes"], revised.Totals["legacyBillableMinutes"]));
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var entry = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().SingleAsync(ct);
            Assert.Equal((40, (int?)26, 26), (entry.WorkedMinutes, entry.BillableMinutesSet, entry.BillableMinutes));
        }

        source.Revised = 0m; // billed nothing though worked: counted for the Readiness Scan
        var zero = await RunAsync(factory, tenant, source, ct);
        Assert.Equal(1L, zero.Totals["billableZeroWithWork"]);

        source.Revised = 2000m;
        Assert.Equal(["billable-minutes-out-of-range:ts-1"], (await RunAsync(factory, tenant, source, ct)).Issues.Select(f => $"{f.Code}:{f.LegacyId}"));

        source.Revised = null;
        var follows = await RunAsync(factory, tenant, source, ct);
        Assert.DoesNotContain(follows.Warnings, w => w.Code == "billable-time-explicit");
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var entry = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().SingleAsync(ct);
            Assert.Equal(((int?)null, 40), (entry.BillableMinutesSet, entry.BillableMinutes));
        }
    }

    /// <summary>A Matter and a Professional as Legal's and the Professionals' steps would have migrated them: the Client and Matter ids.</summary>
    private static async Task<(string Client, string Matter)> LegacyMatterAndProfessionalAsync(ApiFactory factory, HttpClient admin, string tenant, CancellationToken ct)
    {
        var category = await IdAsync(admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct);
        var person = await IdAsync(admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Bruno Fictício", taxId = "39053344705" }, ct), ct);
        var professional = await IdAsync(admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "BF", startedOn = "2020-01-02", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct);
        var client = await IdAsync(admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        var matter = await IdAsync(admin.PostAsJsonAsync("/api/matters", new { clientId = client, title = "Consultoria Fictícia", openedOn = "2020-01-02" }, ct), ct);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.Where(m => m.Id == Guid.Parse(matter))
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.LegacySource, "ldesk.cad_caso").SetProperty(m => m.LegacyId, "m-1"), ct);
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.Where(p => p.Id == Guid.Parse(professional))
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.LegacySource, "ldesk.cad_profissional").SetProperty(p => p.LegacyId, "prof-1"), ct);
        }

        return (client, matter);
    }

    /// <summary>
    /// An entry one of our Pre-bills holds, or our Invoices billed, is the platform's (docs/specs/prebill-emission.md §6.4; #331 review):
    /// a re-run leaves it as it is and reports the legacy change as the divergence <c>entry-owned-by-platform</c>, legacy id only.
    /// An entry the legacy itself locked (a fixed-fee review), or one only on a canceled Pre-bill of ours, still follows the legacy.
    /// </summary>
    [Fact]
    public async Task A_rerun_leaves_the_entries_the_platform_owns_alone()
    {
        const string tenant = "te_rerun_owned";
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var (client, matter) = await LegacyMatterAndProfessionalAsync(factory, admin, tenant, ct);
        var arrangement = Guid.Parse((string)(await admin.OwnArrangementAsync(matter, ct))["id"]!);

        // ts-1 goes on our open Pre-bill, ts-2 is billed by our Invoice, ts-3 is under a legacy fixed-fee review and on a canceled
        // Pre-bill of ours, ts-4 is free.
        var source = new FakeSource { Minutes = 60m, Entries = ["ts-1", "ts-2", "ts-3", "ts-4"], FixedFeeReview = new HashSet<string> { "ts-3" } };
        var first = await RunAsync(factory, tenant, source, ct);
        Assert.Equal(4L, first.Created);
        Dictionary<string, Guid> ids;
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var timeExpense = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            ids = await timeExpense.TimeEntries.AsNoTracking().ToDictionaryAsync(e => e.LegacyId!, e => e.Id, ct);
            await timeExpense.TimeEntries.Where(e => e.Id == ids["ts-1"]).ExecuteUpdateAsync(u => u.SetProperty(e => e.OnPreBill, true), ct);
            await timeExpense.TimeEntries.Where(e => e.Id == ids["ts-2"])
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Billed).SetProperty(e => e.InvoiceRef, Guid.NewGuid()), ct);

            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var now = DateTimeOffset.UtcNow;
            var open = AddPrebill(billing, 990101, arrangement, Guid.Parse(client), Guid.Parse(matter), new DateOnly(2026, 10, 1), ids["ts-1"], now);
            var canceled = AddPrebill(billing, 990102, arrangement, Guid.Parse(client), Guid.Parse(matter), new DateOnly(2026, 9, 1), ids["ts-3"], now);
            await billing.SaveChangesAsync(ct);
            await billing.Prebills.Where(p => p.Id == canceled).ExecuteUpdateAsync(u => u.SetProperty(p => p.State, PrebillState.Canceled), ct);
            Assert.NotEqual(open, canceled);
        }

        // The legacy rows change: 90 minutes on every one.
        source.Minutes = 90m;
        var second = await RunAsync(factory, tenant, source, ct);
        Assert.Equal(["entry-owned-by-platform:ts-1", "entry-owned-by-platform:ts-2"],
            second.Warnings.Where(w => w.Code == "entry-owned-by-platform").Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal(2L, second.Totals["entry-owned-by-platform"]);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var entries = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().ToDictionaryAsync(e => e.LegacyId!, ct);
            Assert.Equal((60, true), (entries["ts-1"].WorkedMinutes, entries["ts-1"].OnPreBill));
            Assert.Equal((60, BillingStatus.Billed), (entries["ts-2"].WorkedMinutes, entries["ts-2"].BillingStatus));
            Assert.Equal((90, true), (entries["ts-3"].WorkedMinutes, entries["ts-3"].OnPreBill)); // the legacy's lock: the legacy decides
            Assert.Equal(90, entries["ts-4"].WorkedMinutes);
        }

        // Still different in the legacy: reported on every run while it differs. Back to what the platform has: nothing to report.
        Assert.Equal(2, (await RunAsync(factory, tenant, source, ct)).Warnings.Count(w => w.Code == "entry-owned-by-platform"));
        source.Minutes = 60m;
        var third = await RunAsync(factory, tenant, source, ct);
        Assert.DoesNotContain(third.Warnings, w => w.Code == "entry-owned-by-platform");
        Assert.Equal(2L, third.Totals["entry-owned-by-platform"]);
    }

    /// <summary>A one-line Pre-bill of ours holding <paramref name="entryId"/>; its id.</summary>
    private static Guid AddPrebill(BillingDbContext db, long number, Guid arrangement, Guid client, Guid matter, DateOnly from, Guid entryId, DateTimeOffset now)
    {
        var prebill = Prebill.Generate(number, arrangement, client, from, from.AddMonths(1).AddDays(-1), "Fees", "BRL", null, null, "{}", "prebill-math/2", null, null, "ana.admin", now);
        var section = PrebillMatter.Create(prebill.Id, matter, 1, 400m, 0m, 0m, 1, 60, now);
        db.PrebillLines.Add(PrebillLine.Create(prebill.Id, 1, 1, new PrebillDraftLine(PrebillLineKind.Time, entryId, matter, from, 400m, Minutes: 60, Rate: 400m, RateCurrency: "BRL",
            ReviewState: "Pending/Pending", WorkedMinutes: 60), now));
        prebill.Totals([section], 1, 60);
        db.Prebills.Add(prebill);
        db.PrebillMatters.Add(section);
        return prebill.Id;
    }

    private static async Task<EntityReport> RunAsync(ApiFactory factory, string tenant, FakeSource source, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateTenantScope(tenant);
        var step = scope.ServiceProvider.GetServices<IPreloadStep>().Single(s => s.Name == "time-expense.time-entries");
        var report = new PreloadReport();
        await step.RunAsync(new PreloadContext(source, dryRun: false, report), ct);
        Assert.Empty(report.For("time-entry").Problems);
        return report.For("time-entry");
    }

    private static async Task<string> IdAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {body}");
        return (string)JsonNode.Parse(body)!["id"]!;
    }

    /// <summary>One Activity Type and the entries (one by default), whose minutes the test changes between runs. Synthetic values only.</summary>
    private sealed class FakeSource : ILegacySource
    {
        public decimal Minutes { get; set; } = 37.5m;

        /// <summary>The entries' legacy ids (<c>ID_TIMESHEET</c>), all alike but for the id.</summary>
        public IReadOnlyList<string> Entries { get; init; } = ["ts-1"];

        /// <summary>The entries under a legacy fixed-fee review (<c>ID_REVISAO_FIXO</c>): locked by the legacy itself.</summary>
        public IReadOnlySet<string> FixedFeeReview { get; init; } = new HashSet<string>();

        /// <summary>HORA_REVISADA; null sends the worked time, as LegalDesk 12 stores it until a reviewer changes it.</summary>
        public decimal? Revised { get; set; }

        public string Schema => "LDESK";

        public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            if (sql.Contains("cad_tipoatividade a", StringComparison.Ordinal))
            {
                yield return new Dictionary<string, object?> { ["ID_TIPOATIVIDADE"] = "act-1", ["DESCRICAO"] = "Pesquisa", ["ATIVO"] = "S" };
            }
            else if (sql.Contains("fat_timesheet t", StringComparison.Ordinal))
            {
                foreach (var id in Entries)
                {
                    yield return new Dictionary<string, object?>
                    {
                        ["ID_TIMESHEET"] = id,
                        ["ID_CASO"] = "m-1",
                        ["DIA"] = "2024-03-04",
                        ["ID_PROFISSIONAL_TRAB"] = "prof-1",
                        ["ID_PROFISSIONAL_REV"] = "prof-1",
                        ["ID_TIPOATIVIDADE"] = "act-1",
                        ["HORA_TRABALHADA"] = Minutes,
                        ["HORA_REVISADA"] = Revised ?? Minutes,
                        ["DESCRICAO"] = "Análise fictícia",
                        ["OBSERVACAO"] = null,
                        ["COBRAVEL"] = "S",
                        ["SITUACAO"] = "P",
                        ["REVISAO_FATURAMENTO"] = "N",
                        ["ID_PREFATURA"] = null,
                        ["ID_REVISAO_FIXO"] = FixedFeeReview.Contains(id) ? "rf-1" : null,
                        ["CASO_LEGADO"] = "m-1",
                        ["TRAB_LEGADO"] = "prof-1",
                        ["REV_LEGADO"] = "prof-1",
                    };
                }
            }
        }

        public Task<IReadOnlyList<LegacyTable>> ListTablesAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> CountAsync(LegacyTable table, CancellationToken cancellationToken) => throw new NotSupportedException();

        public IAsyncEnumerable<LegacyRow> ReadTableAsync(LegacyTable table, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
