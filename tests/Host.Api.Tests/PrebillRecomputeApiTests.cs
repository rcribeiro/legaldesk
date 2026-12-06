using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The stored layers and their recompute on the database (docs/specs/prebill-review.md §3.8, plan step 5): generation fills the groups,
/// the totals row and the terms; a local edit recomputes its section and the Payor and Pre-bill totals by difference, equal to a full run;
/// with terms that span Matters the edit marks its section and the re-spread job settles every section; two sections edited at once both
/// succeed, the same section answers <c>stale</c>; an edit on a canceled Pre-bill is refused; the idempotency key replays; the nightly
/// check finds and repairs drift. Synthetic data: table PAD (BRL), Professional CF (SR, 400,00/h), Matters M1 and M2 on one arrangement.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillRecomputeApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 180_000)]
    public async Task A_local_edit_recomputes_its_section_and_the_totals_by_difference_as_a_full_run_would()
    {
        var s = await SetupAsync("pr_local");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var holding = await Id(s.Api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "45.997.418/0001-53" }, ct), ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto contratual", kind = "Percentage", value = 10m }],
            owner => [new { personId = owner, share = 60m }, (object)new { personId = holding, share = 40m, overrides = new { discount = 20m } }]);

        // Generation: the groups add up to the lines, the totals row is the header's, the terms are kept; nothing to repair.
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var header = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == prebill, ct);
            Assert.NotNull(header.MathTerms);
            Assert.False(PrebillMathTerms.FromJson(header.MathTerms!).SpansMatters);
            var lines = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time).ToListAsync(ct);
            var groups = await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == prebill).ToListAsync(ct);
            Assert.Equal((lines.Count, lines.Sum(l => l.Minutes ?? 0), lines.Sum(l => l.Value)), (groups.Sum(g => g.Lines), groups.Sum(g => g.Minutes), groups.Sum(g => g.ValueSum)));
            var totals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, ct);
            var sections = await db.PrebillMatters.AsNoTracking().Where(m => m.PrebillId == prebill).ToListAsync(ct);
            Assert.Equal((sections.Sum(m => m.FeesGross), sections.Sum(m => m.Discounts), sections.Sum(m => m.FeesNet), sections.Sum(m => m.Lines), 0L),
                (totals.FeesGross, totals.Discounts, totals.FeesNet, totals.LineCount, totals.RespreadGeneration));
            Assert.Equal(totals.FeesGross, groups.Sum(g => g.Amount));

            // The Professionals tab reads the per-Professional totals generation stored: they are the lines' aggregate, their totals the
            // groups' (each rate's value rounded once), and every line kept its entry's Worked Time.
            Assert.Equal(await ProfessionalTotalWrites.FromLinesAsync(db, prebill, ct), await ProfessionalTotalWrites.StoredAsync(db, prebill, ct));
            var service = scope.ServiceProvider.GetRequiredService<PrebillService>();
            var actor = new LegalDesk.Modules.Billing.Application.Actor("ana.admin", LegalDesk.Platform.Identity.Contracts.Permissions.All.Select(p => p.Key).ToHashSet());
            var summary = (await service.ProfessionalsAsync(prebill, null, 100, actor, ct)).Value!;
            Assert.NotEmpty(summary.Items);
            var byRate = groups.GroupBy(g => (g.BilledAsId, g.Rate, g.RateCurrency, g.Factor)).Sum(g => Money.Round(g.Sum(x => x.ValueSum) * g.Key.Factor));
            Assert.Equal((groups.Sum(g => g.Lines), groups.Sum(g => g.Minutes), (decimal?)byRate), (summary.Totals.Lines, summary.Totals.Minutes, summary.Totals.Value));
            Assert.All(lines, l => Assert.NotNull(l.WorkedMinutes));
            Assert.Equal(lines.Sum(l => l.WorkedMinutes!.Value), summary.Totals.WorkedMinutes);
        }

        Assert.Empty(await s.CheckAsync());
        Assert.False((await DriftAsync(s, prebill)).Any);

        // An edit of M1's first line: 60 → 90 min, 400,00 → 600,00. Only M1's section moves; the totals change by difference.
        var (m1, m2) = await SectionsAsync(s, prebill);
        var before = await FirstLineValueAsync(s, prebill, m1.MatterId);
        var outcome = Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 90, 600m));
        Assert.False(outcome.RespreadNeeded);
        var edited = Assert.Single(outcome.Sections);
        Assert.Equal((m1.Position, 2, 2, false), (edited.Position, edited.ContentVersion, edited.AmountsVersion, edited.SpreadPending));
        Assert.Equal(m1.FeesGross + 600m - before, edited.FeesGross);
        Assert.Equal(2, outcome.Payors.Count);
        Assert.False((await DriftAsync(s, prebill)).Any); // equal to a full run of the money function, to the cent
        await using (var scope = s.Scope())
        {
            // The per-Professional totals moved by the same difference: equal to the lines' aggregate.
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var stored = await ProfessionalTotalWrites.StoredAsync(db, prebill, s.Ct);
            Assert.Equal(await ProfessionalTotalWrites.FromLinesAsync(db, prebill, s.Ct), stored);

            // A stored row that drifted from the lines: the layer check finds it, logs and rebuilds it from the lines.
            await db.PrebillProfessionalTotals.Where(t => t.PrebillId == prebill).ExecuteUpdateAsync(u => u.SetProperty(t => t.Minutes, t => t.Minutes + 1), s.Ct);
        }

        Assert.Contains(prebill, await s.CheckAsync());
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal(await ProfessionalTotalWrites.FromLinesAsync(db, prebill, s.Ct), await ProfessionalTotalWrites.StoredAsync(db, prebill, s.Ct));
        }
        var (m1After, m2After) = await SectionsAsync(s, prebill);
        Assert.Equal((m2.ContentVersion, m2.AmountsVersion, m2.FeesNet), (m2After.ContentVersion, m2After.AmountsVersion, m2After.FeesNet));
        Assert.Equal(m1.Lines, m1After.Lines);

        // The same section with the version the client read before: stale, nothing saved.
        Assert.Equal(new RecomputeStale(m1.Position, 2), await EditAsync(s, prebill, m1.MatterId, 30, 200m, contentVersion: 1));
        Assert.False((await DriftAsync(s, prebill)).Any);

        // Two reviewers on two sections at once: both succeed (they share only the totals row, last).
        var both = await Task.WhenAll(EditAsync(s, prebill, m1.MatterId, 120, 800m), EditAsync(s, prebill, m2.MatterId, 120, 800m));
        Assert.All(both, o => Assert.IsType<RecomputeDone>(o));
        Assert.False((await DriftAsync(s, prebill)).Any);

        // Two edits of the same section at once, read at the same version: one wins, the other answers stale.
        var (m1Now, _) = await SectionsAsync(s, prebill);
        var race = await Task.WhenAll(EditAsync(s, prebill, m1.MatterId, 6, 40m, m1Now.ContentVersion), EditAsync(s, prebill, m1.MatterId, 12, 80m, m1Now.ContentVersion));
        Assert.Single(race.OfType<RecomputeDone>());
        Assert.Single(race.OfType<RecomputeStale>());
        Assert.False((await DriftAsync(s, prebill)).Any);
        Assert.Empty(await s.CheckAsync());

        // Canceled: no edit commits after the state changed (cancel locks every section after the header, §3.8.8).
        var version = (int)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["version"]!;
        await s.Api.PostAsJsonAsync($"/api/prebills/{prebill}/cancel", new { version, reason = "Teste" }, ct).OkAsync(ct);
        Assert.Equal(new RecomputeRefused(PrebillRecompute.NotInReview), await EditAsync(s, prebill, m1.MatterId, 6, 40m));
    }

    [Fact(Timeout = 180_000)]
    public async Task With_a_fixed_discount_an_edit_marks_its_section_and_the_respread_settles_every_section()
    {
        var s = await SetupAsync("pr_spread");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto fixo", kind = "FixedAmount", value = 100m }], owner => [new { personId = owner, share = 100m }]);
        var (m1, m2) = await SectionsAsync(s, prebill);

        var outcome = Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 180, 1200m));
        Assert.True(outcome.RespreadNeeded);
        Assert.True(outcome.Totals.Recalculating);
        Assert.True(Assert.Single(outcome.Sections).SpreadPending);
        Assert.Empty(outcome.Payors);
        Assert.True((await DriftAsync(s, prebill)).Any); // the spread amounts wait for the job

        // A second edit while it is behind coalesces: still one job's worth of work.
        Assert.False(Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 240, 1600m)).RespreadNeeded);

        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        Assert.False((await DriftAsync(s, prebill)).Any);
        var (m1After, m2After) = await SectionsAsync(s, prebill);
        Assert.False(m1After.SpreadPending);
        // M2's share of the fixed discount moved, so its amounts did; what its reviewer edits did not.
        Assert.Equal(m2.ContentVersion, m2After.ContentVersion);
        Assert.Equal(m2.AmountsVersion + 1, m2After.AmountsVersion);
        Assert.NotEqual(m2.Discounts, m2After.Discounts);
        Assert.Equal(100m, m1After.Discounts + m2After.Discounts);
        await using (var scope = s.Scope())
        {
            var totals = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct);
            Assert.Equal((2L, 2L), (totals.RespreadGeneration, totals.CleanGeneration));
            Assert.Equal(m1After.FeesNet + m2After.FeesNet, totals.FeesNet);
        }

        // Run again: nothing left to write.
        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        Assert.Equal(m2After.AmountsVersion, (await SectionsAsync(s, prebill)).Item2.AmountsVersion);
    }

    [Fact(Timeout = 180_000)]
    public async Task The_nightly_check_finds_drift_and_repairs_it_and_requests_replay_by_key()
    {
        var s = await SetupAsync("pr_check");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto contratual", kind = "Percentage", value = 10m }], owner => [new { personId = owner, share = 100m }]);
        var (m1, _) = await SectionsAsync(s, prebill);
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.PrebillMatters.Where(x => x.Id == m1.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.FeesNet, 1m), s.Ct);
            var tampered = await db.PrebillGroups.Where(g => g.PrebillId == prebill).OrderBy(g => g.MatterPosition).Select(g => g.Id).FirstAsync(s.Ct);
            await db.PrebillGroups.Where(g => g.Id == tampered).ExecuteUpdateAsync(u => u.SetProperty(g => g.ValueSum, g => g.ValueSum + 1m), s.Ct);
        }

        Assert.Equal([prebill], await s.CheckAsync());
        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        Assert.False((await DriftAsync(s, prebill)).Any);
        Assert.Equal(m1.FeesNet, (await SectionsAsync(s, prebill)).Item1.FeesNet);
        Assert.Empty(await s.CheckAsync());

        // Idempotency (§3.8.3): the same key and body replays; another body is refused; old keys are purged.
        await using (var scope = s.Scope())
        {
            var requests = scope.ServiceProvider.GetRequiredService<PrebillReviewRequests>();
            var hash = PrebillReviewRequests.Hash("{\"minutes\":90}");
            Assert.Null(await requests.SeenAsync(prebill, "key-1", hash, s.Ct));
            requests.Record(prebill, "key-1", hash, 200, "{\"ok\":true}");
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().SaveChangesAsync(s.Ct);
            var replay = Assert.IsType<ReviewRequestReplay>(await requests.SeenAsync(prebill, "key-1", hash, s.Ct));
            Assert.Equal((200, "{\"ok\":true}"), (replay.Status, replay.Outcome.Replace(" ", "", StringComparison.Ordinal)));
            Assert.IsType<ReviewRequestKeyReused>(await requests.SeenAsync(prebill, "key-1", PrebillReviewRequests.Hash("{\"minutes\":30}"), s.Ct));
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.PrebillReviewRequests.ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedAt, DateTimeOffset.UtcNow.AddDays(-8)), s.Ct);
        }

        await s.CheckAsync();
        await using (var scope = s.Scope())
        {
            Assert.False(await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillReviewRequests.AnyAsync(s.Ct));
        }

        // A raw value and rate keep their 10 decimals on the line (Money.RawScale; they were cut to 6), on both databases.
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var lineId = await db.PrebillLines.Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time).OrderBy(l => l.Id).Select(l => l.Id).FirstAsync(s.Ct);
            await db.PrebillLines.Where(l => l.Id == lineId).ExecuteUpdateAsync(u => u.SetProperty(l => l.Value, 123.4567891234m).SetProperty(l => l.Rate, 400.1234567891m), s.Ct);
            var stored = await db.PrebillLines.AsNoTracking().Where(l => l.Id == lineId).Select(l => new { l.Value, l.Rate }).FirstAsync(s.Ct);
            Assert.Equal((123.4567891234m, (decimal?)400.1234567891m), (stored.Value, stored.Rate));
        }
    }

    /// <summary>
    /// Seeded random edits, two sections at a time in parallel, on a Pre-bill with a per-invoice cap (its excess carried, the Carried Balance
    /// moving with every edit) and a percentage discount; after each round the re-spread job settles it, and the stored layers and the Cap
    /// Ledger equal a full run of the money function over the current lines (spec §3.8.4 "Correctness rule").
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Random_concurrent_edits_under_a_cap_settle_to_a_full_run()
    {
        var s = await SetupAsync("pr_random");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto contratual", kind = "Percentage", value = 10m }], owner => [new { personId = owner, share = 100m }],
            "HORA-LF", new { invoiceAmount = 1000m });
        var random = new Random(20261203);
        for (var round = 0; round < 6; round++)
        {
            var (m1, m2) = await SectionsAsync(s, prebill);
            var edits = await Task.WhenAll(
                EditAsync(s, prebill, m1.MatterId, random.Next(1, 40) * 6, random.Next(1, 200_000) / 100m),
                EditAsync(s, prebill, m2.MatterId, random.Next(1, 40) * 6, random.Next(1, 200_000) / 100m));
            Assert.All(edits, e => Assert.IsType<RecomputeDone>(e));
            await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
            Assert.False((await DriftAsync(s, prebill)).Any, $"round {round}");
        }

        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var totals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct);
        Assert.Equal(totals.RespreadGeneration, totals.CleanGeneration);
        Assert.Null(totals.RespreadLeaseUntil);
        Assert.False(await db.PrebillMatters.AnyAsync(x => x.PrebillId == prebill && x.SpreadPending, s.Ct));
    }

    /// <summary>
    /// Edits submitted while re-spread jobs run, two jobs at a time on the same Pre-bill (the lease lets one work, the other leaves), on a
    /// Pre-bill with a per-invoice cap and a fixed discount: once settled, the layers and the Cap Ledger equal a full run.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Edits_racing_two_respread_jobs_settle_to_a_full_run_with_the_cap()
    {
        var s = await SetupAsync("pr_race");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto fixo", kind = "FixedAmount", value = 100m }], owner => [new { personId = owner, share = 100m }],
            "HORA-LF", new { invoiceAmount = 1000m });
        var random = new Random(20261204);
        for (var round = 0; round < 5; round++)
        {
            var (m1, m2) = await SectionsAsync(s, prebill);
            var work = new List<Task>
            {
                s.RunHandlerAsync(PrebillRespread.Kind, prebill),
                s.RunHandlerAsync(PrebillRespread.Kind, prebill),
                EditAsync(s, prebill, m1.MatterId, random.Next(1, 40) * 6, random.Next(1, 300_000) / 100m),
                EditAsync(s, prebill, m2.MatterId, random.Next(1, 40) * 6, random.Next(1, 300_000) / 100m),
            };
            await Task.WhenAll(work);
        }

        // The fence itself: an edit lands between a pass's computation and its write. The pass writes nothing (Retry), the next one
        // computes again from the edited groups.
        var retried = 0;
        var edited = 0;
        var (s1, _) = await SectionsAsync(s, prebill);
        PrebillLayerWriter.RetriedForTests = id => { if (id == prebill) { Interlocked.Increment(ref retried); } };
        PrebillLayerWriter.BeforeFenceForTests = async id =>
        {
            if (id == prebill && Interlocked.Exchange(ref edited, 1) == 0)
            {
                await EditAsync(s, prebill, s1.MatterId, 42, 777.77m);
            }
        };
        try
        {
            await EditAsync(s, prebill, s1.MatterId, 36, 555.55m);
            await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        }
        finally
        {
            PrebillLayerWriter.BeforeFenceForTests = null;
            PrebillLayerWriter.RetriedForTests = null;
        }

        Assert.True(retried >= 1, "the fenced write never found an edit since its read");
        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        Assert.False((await DriftAsync(s, prebill)).Any); // sections, lines, Payor totals, totals and the Cap Ledger
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var totals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct);
        Assert.Equal((totals.RespreadGeneration, (Guid?)null), (totals.CleanGeneration, totals.RespreadLeaseToken));
        Assert.False(await db.PrebillMatters.AnyAsync(x => x.PrebillId == prebill && x.SpreadPending, s.Ct));
    }

    /// <summary>
    /// A lease whose holder died (lapsed, another job's token) is taken over by the next job, which settles the Pre-bill and gives the
    /// lease back; the dead holder's late release (its own token) never frees a lease another job holds.
    /// </summary>
    [Fact(Timeout = 180_000)]
    public async Task A_lapsed_respread_lease_is_taken_over_and_a_stale_release_never_frees_the_new_holder()
    {
        var s = await SetupAsync("pr_lease");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto fixo", kind = "FixedAmount", value = 100m }], owner => [new { personId = owner, share = 100m }]);
        var (m1, _) = await SectionsAsync(s, prebill);
        Assert.True(Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 60, 1234.56m)).RespreadNeeded);

        var dead = Guid.NewGuid();
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var writer = scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await writer.TryLeaseAsync(prebill, dead, now.AddMinutes(-10), PrebillRespread.Lease, s.Ct)); // lapsed 5 min ago
            Assert.False(await writer.TryLeaseAsync(prebill, Guid.NewGuid(), now.AddMinutes(-6), PrebillRespread.Lease, s.Ct)); // still held then
        }

        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        Assert.False((await DriftAsync(s, prebill)).Any);
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var writer = scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>();
            var totals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct);
            Assert.Equal((totals.RespreadGeneration, (Guid?)null, (DateTimeOffset?)null), (totals.CleanGeneration, totals.RespreadLeaseToken, totals.RespreadLeaseUntil));

            // A new holder; the dead one's release comes late: the lease stays the new holder's, renewable only by it.
            var holder = Guid.NewGuid();
            Assert.True(await writer.TryLeaseAsync(prebill, holder, DateTimeOffset.UtcNow, PrebillRespread.Lease, s.Ct));
            await writer.ReleaseLeaseAsync(prebill, dead, s.Ct);
            Assert.False(await writer.RenewLeaseAsync(prebill, dead, DateTimeOffset.UtcNow.AddMinutes(5), s.Ct));
            Assert.True(await writer.RenewLeaseAsync(prebill, holder, DateTimeOffset.UtcNow.AddMinutes(5), s.Ct));
            Assert.Equal(holder, (await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct)).RespreadLeaseToken);
            await writer.ReleaseLeaseAsync(prebill, holder, s.Ct);
        }
    }

    /// <summary>
    /// A Pre-bill canceled while its re-spread is still owed: the next job clears its sections' marks and its generation, queues
    /// nothing, and nothing counts it dirty again (no endless chain of jobs). And a chain that never reaches clean stops at its cap.
    /// </summary>
    [Fact(Timeout = 180_000)]
    public async Task A_Pre_bill_canceled_while_its_respread_is_owed_queues_no_more_jobs()
    {
        var s = await SetupAsync("pr_cancelq");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto fixo", kind = "FixedAmount", value = 100m }], owner => [new { personId = owner, share = 100m }]);
        var (m1, _) = await SectionsAsync(s, prebill);
        Assert.True(Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 60, 1234.56m)).RespreadNeeded);
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", s.Ct))!;
        await s.Api.PostAsJsonAsync($"/api/prebills/{prebill}/cancel", new { version = (int)row["version"]!, reason = "Refazer" }, s.Ct).OkAsync(s.Ct);

        async Task<int> QueuedAsync()
        {
            await using var scope = s.Scope();
            return await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Jobs.Infrastructure.JobsDbContext>().Jobs
                .CountAsync(j => j.Kind == PrebillRespread.Kind && j.SubjectId == prebill && j.State == LegalDesk.Platform.Jobs.Domain.JobState.Queued, s.Ct);
        }

        var before = await QueuedAsync();
        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
        Assert.Equal(before, await QueuedAsync());
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var writer = scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>();
            Assert.False(await db.PrebillMatters.AnyAsync(x => x.PrebillId == prebill && x.SpreadPending, s.Ct));
            var totals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct);
            Assert.Equal((totals.RespreadGeneration, 0), (totals.CleanGeneration, totals.RespreadRequeues));
            Assert.False(await writer.DirtyAsync(prebill, s.Ct));

            // The cap: counted one by one up to MaxRequeues, then refused (the chain stops; the nightly check starts a new one).
            for (var n = 1; n <= PrebillRespread.MaxRequeues; n++)
            {
                Assert.Equal(n, await writer.CountRequeueAsync(prebill, PrebillRespread.MaxRequeues, s.Ct));
            }

            Assert.Null(await writer.CountRequeueAsync(prebill, PrebillRespread.MaxRequeues, s.Ct));
        }
    }

    /// <summary>
    /// A chain that stopped at its cap (or whose job failed) starts again: by the next edit of the dirty Pre-bill, and by an act refused
    /// with recalculating; either way the Pre-bill reaches clean.
    /// </summary>
    [Fact(Timeout = 180_000)]
    public async Task A_stopped_respread_chain_starts_again_on_the_next_edit_or_a_recalculating_refusal()
    {
        var s = await SetupAsync("pr_kick");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var prebill = await GenerateAsync(s, [new { label = "Desconto fixo", kind = "FixedAmount", value = 100m }], owner => [new { personId = owner, share = 100m }]);
        var (m1, _) = await SectionsAsync(s, prebill);

        async Task<int> QueuedAsync()
        {
            await using var scope = s.Scope();
            return await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Jobs.Infrastructure.JobsDbContext>().Jobs
                .CountAsync(j => j.Kind == PrebillRespread.Kind && j.SubjectId == prebill && j.State == LegalDesk.Platform.Jobs.Domain.JobState.Queued, s.Ct);
        }

        // Dirty, its chain stopped at the cap: the counter at MaxRequeues and no job left.
        async Task StopTheChainAsync()
        {
            await using var scope = s.Scope();
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Jobs.Infrastructure.JobsDbContext>().Jobs
                .Where(j => j.Kind == PrebillRespread.Kind && j.SubjectId == prebill).ExecuteDeleteAsync(s.Ct);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillTotals.Where(t => t.PrebillId == prebill)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadRequeues, PrebillRespread.MaxRequeues), s.Ct);
            Assert.Equal(0, await QueuedAsync());
        }

        async Task SettledAsync()
        {
            Assert.Equal(1, await QueuedAsync());
            await using (var scope = s.Scope())
            {
                Assert.Equal(0, (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct)).RespreadRequeues);
            }

            await s.RunHandlerAsync(PrebillRespread.Kind, prebill);
            await using var after = s.Scope();
            Assert.False(await after.ServiceProvider.GetRequiredService<PrebillLayerWriter>().DirtyAsync(prebill, s.Ct));
            Assert.False((await DriftAsync(s, prebill)).Any);
        }

        // The next edit: already dirty, so not the clean-to-dirty enqueue; the kick starts a new chain.
        Assert.True(Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 60, 1234.56m)).RespreadNeeded);
        await StopTheChainAsync();
        var again = Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 66, 1300.00m));
        Assert.Equal((false, true), (again.RespreadNeeded, again.Spanning));
        await SettledAsync();

        // A conclusion refused with recalculating (its section waits for its spread amounts) starts one too.
        Assert.True(Assert.IsType<RecomputeDone>(await EditAsync(s, prebill, m1.MatterId, 72, 1400.00m)).RespreadNeeded);
        await StopTheChainAsync();
        var refused = await s.Api.PostAsJsonAsync($"/api/prebills/{prebill}/sections/{m1.MatterId}/conclude", new { }, s.Ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("recalculating", await refused.Content.ReadAsStringAsync(s.Ct), StringComparison.Ordinal);
        await SettledAsync();
    }

    /// <summary>Query budgets (spec §4): a local edit of one line, and one re-spread pass, whatever the Pre-bill's size.</summary>
    [Fact(Timeout = 180_000)]
    [QueryBudget("Pre-bill edit, one line")]
    [QueryBudget("Pre-bill re-spread, one pass")]
    public async Task An_edit_and_a_respread_stay_within_their_query_budgets()
    {
        var s = await SetupAsync("pr_budget");
        await using var _ = s;
        Assert.Equal(TestContext.Current.CancellationToken, s.Ct);
        var local = await GenerateAsync(s, [new { label = "Desconto contratual", kind = "Percentage", value = 10m }], owner => [new { personId = owner, share = 100m }]);
        var (m1, _) = await SectionsAsync(s, local);
        await QueryBudgets.MeasuredWorkAsync("Pre-bill edit, one line", async () => Assert.IsType<RecomputeDone>(await EditAsync(s, local, m1.MatterId, 90, 600m)));

        var t = await SetupAsync("pr_budget_spread");
        await using var __ = t;
        var spanning = await GenerateAsync(t, [new { label = "Desconto fixo", kind = "FixedAmount", value = 100m }], owner => [new { personId = owner, share = 100m }]);
        var (n1, _) = await SectionsAsync(t, spanning);
        Assert.True(Assert.IsType<RecomputeDone>(await EditAsync(t, spanning, n1.MatterId, 180, 1200m)).RespreadNeeded);
        await QueryBudgets.MeasuredWorkAsync("Pre-bill re-spread, one pass", () => t.RunHandlerAsync(PrebillRespread.Kind, spanning));
    }

    /// <summary>An edit of the first line of a section: its minutes and value, through the recompute, as the review's edits will call it.</summary>
    private static async Task<RecomputeOutcome> EditAsync(Setup s, Guid prebillId, Guid matterId, int minutes, decimal value, int? contentVersion = null)
    {
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var recompute = scope.ServiceProvider.GetRequiredService<PrebillRecompute>();
        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.MathTerms, p.Currency }).FirstAsync(s.Ct);
        var terms = PrebillMathTerms.FromJson(header.MathTerms!);
        var section = await db.PrebillMatters.AsNoTracking().FirstAsync(x => x.PrebillId == prebillId && x.MatterId == matterId, s.Ct);
        await using var transaction = await db.Database.BeginTransactionAsync(s.Ct);
        try
        {
            // Its section's lock first (§3.8.8), then the line read and written under it, then the layers.
            if (await recompute.LockAsync(prebillId, [new SectionEdit(section.Position, contentVersion ?? section.ContentVersion)], s.Ct) is { } refused)
            {
                await transaction.RollbackAsync(s.Ct);
                return refused;
            }

            var line = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.MatterId == matterId && l.Kind == PrebillLineKind.Time).OrderBy(l => l.Id).FirstAsync(s.Ct);
            var key = PrebillRecompute.KeyOf(terms, line.MatterId, line.BilledAsId!.Value, line.Rate!.Value, line.InvoiceCategoryId, line.RateCurrency ?? header.Currency, line.Factor, line.Day);
            await db.PrebillLines.Where(l => l.Id == line.Id).ExecuteUpdateAsync(u => u.SetProperty(l => l.Minutes, minutes).SetProperty(l => l.Value, value), s.Ct);
            // The per-Professional totals by difference, as the review edit does (saved by the recompute's save).
            var counted = ProfessionalLine.Of(line)!;
            await ProfessionalTotalWrites.ApplyAsync(db, prebillId, [(counted, counted with { Minutes = minutes, Value = value })], DateTimeOffset.UtcNow, s.Ct);
            var outcome = await recompute.ApplyAsync(prebillId, [(new GroupedLine(key, line.Minutes ?? 0, line.Value), new GroupedLine(key, minutes, value))], s.Ct);
            await transaction.CommitAsync(s.Ct);
            await recompute.AfterCommitAsync(prebillId, outcome, "ana.admin", s.Ct);
            return outcome;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>The value of the line <see cref="EditAsync"/> edits (the section's first time line by id).</summary>
    private static async Task<decimal> FirstLineValueAsync(Setup s, Guid prebillId, Guid matterId)
    {
        await using var scope = s.Scope();
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebillId && l.MatterId == matterId && l.Kind == PrebillLineKind.Time).OrderBy(l => l.Id).Select(l => l.Value).FirstAsync(s.Ct);
    }

    private static async Task<LayerDrift> DriftAsync(Setup s, Guid prebillId)
    {
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.MathTerms, p.ArrangementId }).FirstAsync(s.Ct);
        return await scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>()
            .WriteAsync(prebillId, header.ArrangementId, PrebillMathTerms.FromJson(header.MathTerms!), write: false, "test", DateTimeOffset.UtcNow, s.Ct);
    }

    private static async Task<(PrebillMatter, PrebillMatter)> SectionsAsync(Setup s, Guid prebillId)
    {
        await using var scope = s.Scope();
        var sections = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillMatters.AsNoTracking().Where(x => x.PrebillId == prebillId)
            .OrderBy(x => x.Position).ToListAsync(s.Ct);
        Assert.Equal(2, sections.Count);
        return (sections[0], sections[1]);
    }

    /// <summary>M1's arrangement, covering M2's fees too, with these discounts and Payors; 3 entries on M1 and 2 on M2; its Pre-bill.</summary>
    private static async Task<Guid> GenerateAsync(Setup s, object[] discounts, Func<string, object[]> payors, string? feeType = null, object? caps = null)
    {
        var ct = s.Ct;
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var id = (string)arrangement["id"]!;
        await s.Api.PostAsJsonAsync($"/api/matters/{s.M2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = id, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
            .OkAsync(ct);
        arrangement = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", ct))!;
        var owner = (string)arrangement["payors"]![0]!["personId"]!;
        await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{id}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = feeType is null ? (string?)arrangement["feeType"]?["id"]
                : (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == feeType)!["id"]!,
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = payors(owner),
            caps,
            discounts,
        }, ct).OkAsync(ct);
        foreach (var (matter, day, minutes) in new[] { (s.M1, "2026-10-05", 60), (s.M1, "2026-10-06", 45), (s.M1, "2026-10-07", 30), (s.M2, "2026-10-05", 50), (s.M2, "2026-10-08", 70) })
        {
            await s.EntryAsync(matter, day, minutes);
        }

        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        return Guid.Parse((string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!["id"]!);
    }

    private static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private async Task<Setup> SetupAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        var cf = await Id(api.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carlos Fictício", taxId = "11144477735" }, ct), ct),
            initials = "CF",
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = sr, partner = false, dailyHours = 8m },
        }, ct), ct);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05" }, ct), ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct), ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        return new Setup(baseFactory, factory, api, ct, tenant, m1, m2, cf, activity);
    }

    private sealed record Setup(ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Api, CancellationToken Ct, string Tenant, string M1, string M2, string Cf, string Activity)
        : IAsyncDisposable
    {
        public AsyncServiceScope Scope() => Factory.Services.CreateTenantScope(Tenant);

        public async Task EntryAsync(string matter, string day, int minutes) =>
            await Api.PostAsJsonAsync("/api/time-entries",
                new { professionalId = Cf, matterId = matter, activityTypeId = Activity, workedOn = day, minutes, narrative = "Pesquisa fictícia", billable = true }, Ct)
                .OkAsync(Ct, HttpStatusCode.Created);

        public async Task BatchAsync(object body)
        {
            var batch = (string)(await Api.PostAsJsonAsync("/api/prebill-batches", body, Ct).OkAsync(Ct, HttpStatusCode.Accepted))["id"]!;
            var runner = Factory.Services.GetRequiredService<JobRunner>();
            for (var pass = 0; pass < 50; pass++)
            {
                await runner.StartDueAsync([Tenant], Ct);
                await runner.DrainAsync();
                if ((string)(await Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", Ct))!["state"]! == "Finished")
                {
                    return;
                }

                await Task.Delay(100, Ct);
            }

            Assert.Fail($"Batch {batch} did not finish.");
        }

        public async Task RunHandlerAsync(string kind, Guid subjectId)
        {
            await using var scope = Scope();
            var handler = scope.ServiceProvider.GetServices<IJobHandler>().Single(h => h.Kind == kind);
            await handler.RunAsync(new JobRun(Guid.NewGuid(), subjectId, 1, "ana.admin"), Ct);
        }

        /// <summary>The nightly layer check, now; the Pre-bills it found drift on.</summary>
        public async Task<IReadOnlyList<Guid>> CheckAsync()
        {
            await using var scope = Scope();
            var check = scope.ServiceProvider.GetServices<IPeriodicJob>().OfType<PrebillLayerCheck>().Single();
            return await check.RunNowAsync(Ct);
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
