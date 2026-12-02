using System.Diagnostics;
using System.Globalization;
using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Performance.Tests;

/// <summary>
/// The Matter picker's response-time targets (docs/specs/matter-search.md, "Volumes and performance"), measured on a
/// synthetic Tenant at <c>LEGALDESK_PERF_SIZE</c> (pilot, large or limit: 3 million Matters) on the database of
/// <c>LEGALDESK_TEST_DATABASE</c>. Server time of the search, warm cache, a new scope (DbContext) per request as in the API.
/// Runs when LEGALDESK_TEST_PERFORMANCE=1 (the weekly performance workflow), never on every PR.
/// </summary>
public sealed class MatterSearchPerformanceTests(DatabaseFixture database)
{
    private const int Warmup = 5;
    private const int Runs = 100;

    /// <summary>(p95, p99) in milliseconds, per kind of request.</summary>
    private static readonly Dictionary<string, (double P95, double P99)> Targets = new(StringComparer.Ordinal)
    {
        ["code"] = (30, 80),
        ["tax-id"] = (30, 80),
        ["words"] = (150, 400),
        ["client"] = (50, 120),
        // The Matters list searched by common surnames only (broad words: a bounded seed set, flagged partial), first page of 25 in
        // the default order: one surname, and two on the Closed tab (sparse: few matches, the case that would walk the table
        // without the seed). Provisional targets, set from the first weekly runs (docs/specs/matter-search.md).
        ["list-broad"] = (800, 1_500),
        ["list-broad-sparse"] = (800, 1_500),
    };

    [Fact]
    public async Task Matter_search_meets_its_targets_at_volume()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("LEGALDESK_TEST_PERFORMANCE") == "1",
            "Set LEGALDESK_TEST_PERFORMANCE=1 (and LEGALDESK_PERF_SIZE=pilot|large|limit) to run the performance suite.");
        var ct = TestContext.Current.CancellationToken;
        var volume = SyntheticVolume.FromEnvironment();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }).Build();
        await using var services = PreloadRunner.BuildServices(configuration);
        var tenant = $"perf_{volume.Name}";
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic performance Tenant", ct);
        }

        var load = Stopwatch.StartNew();
        await using (var scope = services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            await volume.LoadAsync(db, database.Provider == LegalDesk.Platform.Tenancy.Contracts.DatabaseProvider.Oracle, ct);
        }

        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"{database.Provider}, {volume.Name}: {volume.Clients:N0} Clients, {volume.Matters:N0} Matters loaded in {load.Elapsed.TotalSeconds:N0} s");

        // The id the generator gave Client c (md5-based), read back through Legal before the clock starts.
        var clientIds = new Dictionary<int, Guid>();
        Guid ClientId(int c)
        {
            if (!clientIds.TryGetValue(c, out var id))
            {
                using var scope = services.CreateTenantScope(tenant);
                var code = c.ToString(CultureInfo.InvariantCulture);
                clientIds[c] = id = scope.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.Where(x => x.Code == code).Select(x => x.Id).First();
            }

            return id;
        }

        var random = new Random(20261130);
        long AnyMatter() => random.NextInt64(1, volume.Matters + 1);
        int AnyClient() => random.Next(1, volume.Clients + 1);
        var requests = new List<(string Kind, Func<MatterSearch> Make)>
        {
            ("code", () => new MatterSearch($"{AnyClient()}/1")),
            ("code", () => new MatterSearch($"{AnyClient()}-1")),
            ("tax-id", () => new MatterSearch(AnyClient().ToString("00000000", CultureInfo.InvariantCulture), FullTaxIds: true)),
            // Two rare words of one Matter's title; a common title word and a rare one; the common surname alone (capped);
            // a three-letter prefix (many words share it); a rare word and its Client's surname.
            ("words", () => { var t = volume.TitleOf(AnyMatter()); return new MatterSearch($"{t[1]} {t[2]}"); }),
            ("words", () => { var t = volume.TitleOf(AnyMatter()); return new MatterSearch($"{t[0]} {t[3]}"); }),
            ("words", () => new MatterSearch(SyntheticVolume.Common[random.Next(0, 10)])),
            ("words", () => new MatterSearch(volume.TitleOf(AnyMatter())[1][..3])),
            ("words", () => { var g = AnyMatter(); return new MatterSearch($"{volume.TitleOf(g)[2]} {volume.NameOf(volume.ClientOf(g))[2]}"); }),
            // A Client's Matters (the chip): one of the 100 large Clients, or any Client; and a word inside a large Client.
            ("client", () => new MatterSearch(null, ClientId(1))), // the largest Client (a twentieth of all Matters)
            ("client", () => new MatterSearch(null, ClientId(random.Next(2, 101)))),
            ("client", () => new MatterSearch(null, ClientId(AnyClient()))),
            ("words", () => { var g = AnyMatter() / 10 * 10 + 10; return new MatterSearch(volume.TitleOf(g)[1], ClientId(volume.ClientOf(g))); }),
        };

        // The targets are for a warm cache: read the tables and their indexes once, as a day of use would.
        await using (var scope = services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            _ = await db.Clients.Select(c => c.Code).OrderBy(c => c).CountAsync(ct);
            _ = await db.Persons.Where(p => p.TaxId != null).Select(p => p.TaxId).OrderBy(t => t).CountAsync(ct);
            _ = await db.Matters.Select(m => new { m.ClientId, m.Number }).OrderBy(m => m.ClientId).ThenBy(m => m.Number).CountAsync(ct);
            _ = await db.MatterSearchTerms.Select(t => new { t.Term, t.ClientId, t.MatterId }).OrderBy(t => t.Term).CountAsync(ct);
            _ = await db.MatterSearchTerms.Select(t => new { t.ClientId, t.Term, t.MatterId }).OrderBy(t => t.ClientId).CountAsync(ct);
            _ = await db.ClientSearchTerms.Select(t => t.Term).OrderBy(t => t).CountAsync(ct);
        }

        // One pass over every kind first: plans, connection pools and the JIT warm up before anything is measured.
        foreach (var (_, make) in requests)
        {
            await using var scope = services.CreateTenantScope(tenant);
            await scope.ServiceProvider.GetRequiredService<IMatterSearch>().SearchAsync(make(), ct);
        }

        var timings = new Dictionary<string, List<double>>(StringComparer.Ordinal);
        var index = 0;
        foreach (var (kind, make) in requests)
        {
            var own = new List<double>();
            index++;
            for (var i = 0; i < Warmup + Runs; i++)
            {
                var search = make();
                await using var scope = services.CreateTenantScope(tenant);
                var service = scope.ServiceProvider.GetRequiredService<IMatterSearch>();
                var watch = Stopwatch.StartNew();
                await service.SearchAsync(search, ct);
                watch.Stop();
                if (i >= Warmup)
                {
                    (timings.TryGetValue(kind, out var list) ? list : timings[kind] = []).Add(watch.Elapsed.TotalMilliseconds);
                    own.Add(watch.Elapsed.TotalMilliseconds);
                }
            }

            own.Sort();
            output?.WriteLine($"  request {index} ({kind}): p50={own[own.Count / 2]:N1} ms max={own[^1]:N1} ms");
        }

        // The Matters list (not the picker) searched by common surnames only: the broad strategy, dense and sparse.
        Assert.True(LegalDesk.Modules.Legal.Application.MatterService.Fields.TryParse(null, null, out var listCriteria, out _));
        foreach (var (kind, search, status, found) in new (string, Func<int, string>, OpenStatus?, bool)[]
        {
            ("list-broad", i => SyntheticVolume.Common[i % 10], null, true),
            ("list-broad-sparse", i => $"{SyntheticVolume.Common[i % 10]} {SyntheticVolume.Common[(i + 1) % 10]}", OpenStatus.Closed, false),
        })
        {
            var own = new List<double>();
            for (var i = 0; i < Warmup + 20; i++)
            {
                await using var scope = services.CreateTenantScope(tenant);
                var service = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Application.MatterService>();
                var watch = Stopwatch.StartNew();
                var page = await service.ListAsync(new LegalDesk.Modules.Legal.Application.MatterQuery(null, search(i), status, null, 1, 25), listCriteria, ct);
                watch.Stop();
                Assert.True(page.Partial);
                if (found)
                {
                    Assert.NotEmpty(page.Items);
                }

                if (i >= Warmup)
                {
                    own.Add(watch.Elapsed.TotalMilliseconds);
                }
            }

            timings[kind] = own;
        }

        var failures = new List<string>();
        foreach (var (kind, list) in timings)
        {
            list.Sort();
            double At(double q) => list[Math.Clamp((int)Math.Ceiling(q * list.Count) - 1, 0, list.Count - 1)];
            var (p95, p99) = (At(0.95), At(0.99));
            var target = Targets[kind];
            output?.WriteLine($"{kind,-7} n={list.Count,4} p50={At(0.5),7:N1} ms p95={p95,7:N1} ms (target {target.P95}) p99={p99,7:N1} ms (target {target.P99})");
            if (p95 > target.P95 || p99 > target.P99)
            {
                failures.Add($"{kind}: p95 {p95:N1} ms / p99 {p99:N1} ms over {target.P95} / {target.P99}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
