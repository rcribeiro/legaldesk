using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Time Entries marked billed, plan step 4c (docs/specs/invoices.md §3.4 step 7, §3.4.1): the Invoice issue's commit starts an
/// item-status generation, Time &amp; Expense's consumer applies it in batches (here of 4) and Billing records it done; Draft Invoices start
/// none. The property test interleaves generations of every target with redeliveries, stale messages, crashes before a batch's commit and
/// runs cut short by their deadline. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillItemStatusTests(DatabaseFixture database)
{
    private const int Entries = 9;

    [Fact(Timeout = 300_000)]
    public async Task An_invoice_issue_marks_every_time_entry_billed_with_its_first_invoice_and_the_generation_done()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "pis_issue");
        s.Factory.Services.GetRequiredService<PrebillItemSyncOptions>().BatchSize = 4;
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego);
        Assert.Equal((1, 0), await GenerationAsync(s, prebill));
        var marking = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["itemStatus"]!;
        Assert.Equal((1, 0), ((int)marking["generation"]!, (int)marking["done"]!));
        Assert.NotNull((int?)marking["progress"]);

        await DrainAsync(s, PrebillItemStatus.Kind);
        var first = await FirstInvoiceAsync(s, prebill);
        var entries = await EntryStatesAsync(s, prebill);
        Assert.Equal(Entries, entries.Count);
        Assert.All(entries, e => Assert.Equal((BillingStatus.Billed, (Guid?)first, true), (e.BillingStatus, e.InvoiceRef, e.OnPreBill)));
        Assert.Equal(Entries, await HistoryAsync(s, "billed"));
        Assert.All(await ValuationsAsync(s, prebill), v => Assert.Equal((ValuationState.Current, (DateTimeOffset?)null), (v.State, v.FrozenAt)));

        // Billing's done handler freezes the valuations (ADR-0041 §5), then records the generation done.
        await DrainAsync(s, PrebillItemStatusDone.Kind);
        Assert.Equal((1, 1), await GenerationAsync(s, prebill));
        var frozen = await ValuationsAsync(s, prebill);
        Assert.Equal(Entries, frozen.Count);
        Assert.All(frozen, v => Assert.True(v.State == ValuationState.Frozen && v.FrozenAt is not null));
        var done = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["itemStatus"]!;
        Assert.Equal((1, 1, (int?)null), ((int)done["generation"]!, (int)done["done"]!, (int?)done["progress"]));

        // A redelivery changes nothing: every entry already has the target's status.
        Assert.True(await HandleAsync(s, new PrebillItemStatus(prebill, 1, PrebillItemTargets.Billed, first), DateTimeOffset.MaxValue));
        Assert.Equal(Entries, await HistoryAsync(s, "billed"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Draft_invoices_start_no_item_status_generation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "pis_drafts");
        var diego = s.As("diego.billing");
        var prebill = (await GenerateAsync(s, [await TimeArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);
        Assert.Equal((0, 0), await GenerationAsync(s, prebill));
        Assert.All(await EntryStatesAsync(s, prebill), e => Assert.Equal((BillingStatus.Unbilled, (Guid?)null), (e.BillingStatus, e.InvoiceRef)));
    }

    [Fact(Timeout = 300_000)]
    public async Task An_issue_while_a_generation_is_still_marking_is_refused_at_the_request_and_at_the_job_s_start()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "pis_marking");
        var diego = s.As("diego.billing");
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var prebill = (await GenerateAsync(s, [await TimeArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);

        // A generation not yet done, set behind the API (the Invoice cancels that start one come with step 7): refused at once.
        await StartAsync(s, prebill, 0);
        Assert.Equal(DraftInvoiceIssuer.ItemsStillMarking,
            await ConflictAsync(diego, $"/api/prebills/{prebill}/issue", new { version = (int)(await IssueViewAsync(diego, prebill))["version"]!, document = "invoice" }));

        // Done, the request passes; a generation started between the request and the job refuses the unit, and the Pre-bill goes back.
        await DoneAsync(s, prebill, 1);
        var job = await IssueAsync(diego, prebill, "invoice");
        await StartAsync(s, prebill, 1);
        await RunJobsAsync(s);
        Assert.Contains(DraftInvoiceIssuer.ItemsStillMarking, (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("ForwardedInvoice", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        Assert.False(await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Invoices.AnyAsync(i => i.PrebillId == prebill, ct));
    }

    /// <summary>
    /// For several seeds: acts start generations one at a time (only when <i>d</i> = <i>g</i>, as the commit checks); between them, messages
    /// of the current and older generations are delivered in any order, some crash before a batch commits, some stop after one batch.
    /// Whenever <i>d</i> = <i>g</i>, every entry has exactly the status of generation <i>g</i>'s target.
    /// </summary>
    [Fact(Timeout = 600_000)]
    public async Task Interleaved_generations_redeliveries_and_crashes_always_end_with_the_last_generation_s_status()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var s = await SetupAsync(database, "pis_property");
        var options = s.Factory.Services.GetRequiredService<PrebillItemSyncOptions>();
        options.BatchSize = 4;
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego);
        var invoice = await FirstInvoiceAsync(s, prebill);
        await DrainAsync(s, PrebillItemStatus.Kind);
        await DrainAsync(s, PrebillItemStatusDone.Kind);

        foreach (var seed in new[] { 7, 41, 2027 })
        {
            var random = new Random(seed);
            var sent = new List<PrebillItemStatus>();
            var (generation, _) = await GenerationAsync(s, prebill);
            for (var act = 0; act < 5; act++)
            {
                // The act's commit: the next generation and its message. Released ends the Pre-bill's life, so only the last act releases.
                var target = act == 4 && seed == 2027 ? PrebillItemTargets.Released : random.Next(2) == 0 ? PrebillItemTargets.Billed : PrebillItemTargets.OnPrebill;
                generation = await StartAsync(s, prebill, generation);
                var message = new PrebillItemStatus(prebill, generation, target, target == PrebillItemTargets.Billed ? invoice : null);
                sent.Add(message);

                // Deliveries in any order: older (stale) ones, the current one cut short or crashing before a commit.
                for (var step = 0; step < 6; step++)
                {
                    var pick = sent[random.Next(sent.Count)];
                    var crashAt = random.Next(4) == 0 ? random.Next(3) : -1;
                    options.BeforeCommit = (_, batch) => batch == crashAt ? throw new InvalidOperationException("crash") : Task.CompletedTask;
                    try
                    {
                        await HandleAsync(s, pick, random.Next(2) == 0 ? DateTimeOffset.MinValue : DateTimeOffset.MaxValue);
                    }
                    catch (InvalidOperationException e) when (e.Message == "crash")
                    {
                    }

                    options.BeforeCommit = null;
                    await DrainAsync(s, PrebillItemStatusDone.Kind);
                    await AssertConsistentAsync(s, prebill, sent);
                }

                // The redeliveries the dispatcher keeps making until the message is handled.
                while (!await HandleAsync(s, message, DateTimeOffset.MinValue))
                {
                }

                await DrainAsync(s, PrebillItemStatusDone.Kind);
                Assert.Equal((generation, generation), await GenerationAsync(s, prebill));
                await AssertConsistentAsync(s, prebill, sent);
                if (target == PrebillItemTargets.Released)
                {
                    break;
                }
            }
        }
    }

    /// <summary>When the Pre-bill's generation is done, every entry has its target's status, invoice and link to the Pre-bill.</summary>
    private static async Task AssertConsistentAsync(Setup s, Guid prebill, List<PrebillItemStatus> sent)
    {
        var (generation, done) = await GenerationAsync(s, prebill);
        if (done != generation)
        {
            return;
        }

        var last = sent.Single(m => m.Generation == generation);
        var expected = last.Target switch
        {
            PrebillItemTargets.Billed => (BillingStatus.Billed, last.InvoiceRef, true),
            PrebillItemTargets.OnPrebill => (BillingStatus.Unbilled, (Guid?)null, true),
            _ => (BillingStatus.Unbilled, (Guid?)null, false),
        };
        Assert.All(await EntryStatesAsync(s, prebill), e => Assert.Equal(expected, (e.BillingStatus, e.InvoiceRef, e.OnPreBill)));
        var state = last.Target == PrebillItemTargets.Billed ? ValuationState.Frozen : ValuationState.Current;
        Assert.All(await ValuationsAsync(s, prebill), v => Assert.Equal((state, state == ValuationState.Frozen), (v.State, v.FrozenAt is not null)));
    }

    /// <summary>The Pre-bill's time entries' valuations (one per entry, written when the entries were valued).</summary>
    private static async Task<List<TimeEntryValuation>> ValuationsAsync(Setup s, Guid prebill)
    {
        var ids = (await EntryStatesAsync(s, prebill)).Select(e => e.Id).ToList();
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Valuations.AsNoTracking().Where(v => ids.Contains(v.TimeEntryId)).ToListAsync(s.Ct);
    }

    private static async Task DoneAsync(Setup s, Guid prebill, int generation)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Prebills.Where(p => p.Id == prebill)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ItemStatusDone, generation), s.Ct);
    }

    /// <summary>An act's commit as Billing writes it: <i>g</i> + 1 (behind the API: the Invoice cancels that start the other targets come later).</summary>
    private static async Task<int> StartAsync(Setup s, Guid prebill, int generation)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal(1, await db.Prebills.Where(p => p.Id == prebill && p.ItemStatusGeneration == generation && p.ItemStatusDone == generation)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ItemStatusGeneration, generation + 1), s.Ct));
        return generation + 1;
    }

    private static async Task<bool> HandleAsync(Setup s, PrebillItemStatus status, DateTimeOffset deadline)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().Single(h => h.Kind == PrebillItemStatus.Kind);
        return await handler.HandleAsync(OutboxMessage.Create(PrebillItemStatus.Kind, status.ToJson(), DateTimeOffset.UtcNow), () => Task.CompletedTask, deadline, s.Ct);
    }

    private static async Task DrainAsync(Setup s, string kind)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<IOutboxDrain>().DrainAsync(kind, s.Ct);
    }

    /// <summary>A Matter of the office on its own arrangement (the Client its Payor) with <see cref="Entries"/> hours of time.</summary>
    private static async Task<string> TimeArrangementAsync(Setup s)
    {
        var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.Client, title = "Contencioso Fictício", openedOn = "2026-01-05", officeId = s.Office }, s.Ct), s.Ct);
        await EntriesAsync(s, matter, Entries, 60);
        return (string)(await s.Admin.OwnArrangementAsync(matter, s.Ct))["id"]!;
    }

    /// <summary>A Pre-bill of <see cref="Entries"/> time entries, its Invoices issued from the office's series at 1001.</summary>
    private static async Task<Guid> IssuedAsync(Setup s, HttpClient diego)
    {
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created);
        var prebill = (await GenerateAsync(s, [await TimeArrangementAsync(s)]))[0];
        await ValuedAsync(s);
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        return prebill;
    }

    /// <summary>The entries' valuations written before the issue, so only the done handler can freeze them.</summary>
    private static Task ValuedAsync(Setup s) => DrainAsync(s, "valuation");

    private static async Task<(int Generation, int Done)> GenerationAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var p = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Prebills.AsNoTracking().SingleAsync(x => x.Id == prebill, s.Ct);
        return (p.ItemStatusGeneration, p.ItemStatusDone);
    }

    private static async Task<Guid> FirstInvoiceAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Invoices.AsNoTracking()
            .Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).Select(i => i.Id).FirstAsync(s.Ct);
    }

    private static async Task<List<TimeEntry>> EntryStatesAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var ids = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time).Select(l => l.SourceId).ToListAsync(s.Ct);
        return await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(s.Ct);
    }

    private static async Task<int> HistoryAsync(Setup s, string action)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntryApprovalChanges.CountAsync(c => c.Action == action, s.Ct);
    }
}
