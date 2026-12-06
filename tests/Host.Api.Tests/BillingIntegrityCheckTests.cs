using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Integrity;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The nightly billing integrity check (docs/specs/billing-integrity-check.md): a Tenant billed through the API gives no finding; each
/// check is then made to fail by changing one stored copy behind the API, and must report exactly its code and subject, pending on the
/// first run and confirmed on the second; corrected, the next run resolves it. The check writes nothing but its findings and runs.
/// Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class BillingIntegrityCheckTests(DatabaseFixture database)
{
    [Fact(Timeout = 300_000)]
    public async Task Pre_bill_totals_against_sections_and_payors_pending_then_confirmed_then_resolved()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested(); // s.Ct carries it into every call
        await using var s = await SetupAsync(database, "bic_totals");
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await RunJobsAsync(s);

        var counts = await BillingRowsAsync(s);
        var clean = await RunAsync(s);
        Assert.Empty(await OpenAsync(s));
        Assert.True(clean.Checked >= 1);
        Assert.Equal(counts, await BillingRowsAsync(s)); // read-only: only its run row was added (counted apart)

        // A detail over the limit is replaced by one that still parses, never cut mid-document.
        var huge = IntegrityFinding.Found(IntegrityChecks.PrebillTotalsSections, "prebill", prebill, "{\"x\":\"" + new string('9', 5_000) + "\"}", s.Clock.Now);
        Assert.True(System.Text.Json.Nodes.JsonNode.Parse(huge.Detail)!["truncated"]!.GetValue<bool>());

        // A section 0,01 above what the totals row holds (the Payor totals still agree with the totals). With its check at its cap the
        // finding is counted in the run, not stored; then pending on the first run, confirmed on the second.
        var section = await WithBillingAsync(s, db => db.PrebillMatters.Where(m => m.PrebillId == prebill).Select(m => m.Id).FirstAsync(s.Ct));
        await WithBillingAsync(s, db => db.PrebillMatters.Where(m => m.Id == section).ExecuteUpdateAsync(u => u.SetProperty(m => m.FeesGross, m => m.FeesGross + 0.01m), s.Ct));
        var options = s.Factory.Services.GetRequiredService<IntegrityCheckOptions>();
        options.OpenPerCheck = 0;
        try
        {
            var capped = await RunAsync(s);
            Assert.Empty(await OpenAsync(s));
            Assert.Equal((1, 0), (capped.Dropped, capped.Found));
        }
        finally
        {
            options.OpenPerCheck = new IntegrityCheckOptions().OpenPerCheck;
        }

        await RunAsync(s);
        var pending = Assert.Single(await OpenAsync(s));
        Assert.Equal((IntegrityChecks.PrebillTotalsSections, "prebill", prebill, 1), (pending.CheckCode, pending.SubjectKind, pending.SubjectId, pending.Occurrences));
        Assert.Contains("\"field\":\"gross\"", pending.Detail);
        await RunAsync(s);
        var totals = Assert.Single(await OpenAsync(s));
        Assert.True(totals.Confirmed);

        // Corrected: resolved on the next run.
        await WithBillingAsync(s, db => db.PrebillMatters.Where(m => m.Id == section).ExecuteUpdateAsync(u => u.SetProperty(m => m.FeesGross, m => m.FeesGross - 0.01m), s.Ct));
        var fixedRun = await RunAsync(s);
        Assert.Empty(await OpenAsync(s));
        Assert.Equal(1, fixedRun.Resolved);

        // A Payor total off by 0,01: prebill-totals-payors only (the sections still add up).
        await WithBillingAsync(s, db => db.PrebillPayorTotals.Where(p => p.PrebillId == prebill && p.PayorPosition == 1)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Net, p => p.Net + 0.01m), s.Ct));
        await RunAsync(s);
        var payors = Assert.Single(await OpenAsync(s));
        Assert.Equal((IntegrityChecks.PrebillTotalsPayors, prebill), (payors.CheckCode, payors.SubjectId));

        // While a re-spread is pending the Payor totals are the re-spread's to write: not compared.
        await WithBillingAsync(s, db => db.PrebillTotals.Where(t => t.PrebillId == prebill)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.RespreadGeneration, t => t.CleanGeneration + 1), s.Ct));
        await RunAsync(s);
        Assert.Equal(1, Assert.Single(await OpenAsync(s)).Occurrences); // neither seen again nor resolved
    }

    [Fact(Timeout = 300_000)]
    public async Task Invoices_entries_amounts_and_series_numbers()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested(); // s.Ct carries it into every call
        await using var s = await SetupAsync(database, "bic_invoices");
        var diego = s.As("diego.billing");
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created);
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        await DrainAsync(s, PrebillItemStatus.Kind);
        await DrainAsync(s, PrebillItemStatusDone.Kind);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);

        await RunAsync(s);
        Assert.Empty(await OpenAsync(s));

        // Entries still being marked: the Pre-bill is carried to the next runs whatever their window; the same generation still not
        // done on the next run is entries-still-marking, confirmed on the one after (by then outside the window); done, it resolves.
        await WithBillingAsync(s, db => db.Prebills.Where(p => p.Id == prebill)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ItemStatusDone, p => p.ItemStatusGeneration - 1), s.Ct));
        var carried = await RunAsync(s);
        Assert.Equal(1, carried.Skipped);
        Assert.Empty(await OpenAsync(s));
        s.Clock.Now = s.Clock.Now.AddDays(3);
        await RunAsync(s);
        s.Clock.Now = s.Clock.Now.AddDays(3);
        var outside = await RunAsync(s);
        Assert.True(outside.WindowFrom > s.Clock.Now.AddDays(-4)); // the issue is no longer in the window
        var stuck = Assert.Single(await OpenAsync(s));
        Assert.Equal((IntegrityChecks.EntriesStillMarking, prebill, true), (stuck.CheckCode, stuck.SubjectId, stuck.Confirmed));
        await WithBillingAsync(s, db => db.Prebills.Where(p => p.Id == prebill)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ItemStatusDone, p => p.ItemStatusGeneration), s.Ct));
        Assert.Equal(0, (await RunAsync(s)).Skipped);
        Assert.Empty(await OpenAsync(s));

        // The issue is now out of the window, which the corruptions below rely on: forget the runs so the next is a first run again.
        await WithBillingAsync(s, db => db.IntegrityCheckRuns.ExecuteDeleteAsync(s.Ct));

        var (first, second, series) = await InvoicesAsync(s, prebill);
        var entry = await FirstEntryAsync(s, prebill);

        // One entry back to Unbilled; the second Invoice's net 0,01 off its Issuance rows; the series' highest issued below its numbers.
        await WithTimeAsync(s, db => db.TimeEntries.Where(e => e.Id == entry)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Unbilled).SetProperty(e => e.InvoiceRef, (Guid?)null), s.Ct));
        await WithBillingAsync(s, db => db.Invoices.Where(i => i.Id == second).ExecuteUpdateAsync(u => u.SetProperty(i => i.Net, i => i.Net + 0.01m), s.Ct));
        await WithBillingAsync(s, db => db.InvoiceSeries.Where(x => x.Id == series).ExecuteUpdateAsync(u => u.SetProperty(x => x.HighestIssued, (long?)1001), s.Ct));
        await RunAsync(s);
        var found = (await OpenAsync(s)).ToDictionary(f => f.CheckCode);
        Assert.Equal([IntegrityChecks.EntriesNotBilled, IntegrityChecks.InvoiceHighestIssued, IntegrityChecks.IssuanceAmounts], found.Keys.Order());
        Assert.Equal(prebill, found[IntegrityChecks.EntriesNotBilled].SubjectId);
        Assert.Contains(entry.ToString(), found[IntegrityChecks.EntriesNotBilled].Detail);
        Assert.Equal((second, "invoice"), (found[IntegrityChecks.IssuanceAmounts].SubjectId, found[IntegrityChecks.IssuanceAmounts].SubjectKind));
        Assert.Equal(series, found[IntegrityChecks.InvoiceHighestIssued].SubjectId);

        // A gap: the second Invoice renumbered 1030 and the series' mark put back to 1001, so the next run reads 1030 right above it
        // and misses 1002 to 1029, kept as ranges.
        await WithBillingAsync(s, db => db.Invoices.Where(i => i.Id == second).ExecuteUpdateAsync(u => u.SetProperty(i => i.Number, 1030L), s.Ct));
        await WithBillingAsync(s, db => db.IntegrityCheckRuns.ExecuteUpdateAsync(u => u.SetProperty(r => r.Marks, "{\"" + series + "\":1001}"), s.Ct));
        await RunAsync(s);
        var gap = (await OpenAsync(s)).Single(f => f.CheckCode == IntegrityChecks.InvoiceNumberGap);
        Assert.Equal(series, gap.SubjectId);
        Assert.Contains("\"first\":1002,\"count\":28,\"ranges\":[[1002,1029]]", gap.Detail);

        // A Tenant Admin moves the next number from 1003 to 1010 through the series edit: 1003 to 1009 are explained, every other
        // number of the open gap is read again (the mark moved past them all) and confirmed.
        var seriesVersion = await WithBillingAsync(s, db => db.InvoiceSeries.Where(x => x.Id == series).Select(x => x.Version).SingleAsync(s.Ct));
        (await s.Admin.PutAsJsonAsync($"/api/invoice-series/{series}", new { version = seriesVersion, nextNumber = 1010L, active = true }, s.Ct)).EnsureSuccessStatusCode();
        await RunAsync(s);
        gap = (await OpenAsync(s)).Single(f => f.CheckCode == IntegrityChecks.InvoiceNumberGap);
        Assert.Contains("\"first\":1002,\"count\":21,\"ranges\":[[1002,1002],[1010,1029]]", gap.Detail);
        Assert.True(gap.Confirmed);

        // Reserved ranges over the rest explain them: resolved.
        foreach (var (from, to) in new[] { (1002L, 1002L), (1010L, 1029L) })
        {
            var version = await WithBillingAsync(s, db => db.InvoiceSeries.Where(x => x.Id == series).Select(x => x.Version).SingleAsync(s.Ct));
            (await s.Admin.PostAsJsonAsync($"/api/invoice-series/{series}/reserved", new { version, from, to, reason = "Talonário" }, s.Ct)).EnsureSuccessStatusCode();
        }

        await RunAsync(s);
        Assert.DoesNotContain(await OpenAsync(s), f => f.CheckCode == IntegrityChecks.InvoiceNumberGap);

        // Both Invoices cancelled (behind the API: the cancel ships with invoices.md step 7) while an entry still points to the first as
        // Billed: entries-billed-by-canceled; with no live Invoice, entries-not-billed no longer applies and resolves.
        await WithBillingAsync(s, db => db.Invoices.Where(i => i.PrebillId == prebill)
            .ExecuteUpdateAsync(u => u.SetProperty(i => i.State, InvoiceState.Canceled).SetProperty(i => i.CanceledAt, (DateTimeOffset?)s.Clock.Now), s.Ct));
        await WithTimeAsync(s, db => db.TimeEntries.Where(e => e.Id == entry)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Billed).SetProperty(e => e.InvoiceRef, (Guid?)first), s.Ct));
        await RunAsync(s);
        var open = await OpenAsync(s);
        Assert.Contains(open, f => f.CheckCode == IntegrityChecks.EntriesBilledByCanceled && f.SubjectId == prebill);
        Assert.DoesNotContain(open, f => f.CheckCode == IntegrityChecks.EntriesNotBilled);

        // The admin page: Tenant Admin only, the confirmed ones under "open", the first sightings under "pending".
        var page = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/billing/integrity-findings?tab=open", s.Ct))!;
        Assert.NotEmpty(page["items"]!.AsArray());
        Assert.All(page["items"]!.AsArray(), i => Assert.True((bool)i!["confirmed"]!));
        Assert.NotNull(page["lastRun"]);
        Assert.True((int)page["counts"]!["resolved"]! >= 1);
        var pendingPage = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/billing/integrity-findings?tab=pending", s.Ct))!;
        Assert.Contains(pendingPage["items"]!.AsArray(), i => (string)i!["checkCode"]! == IntegrityChecks.EntriesBilledByCanceled);
        Assert.Equal(HttpStatusCode.Forbidden, (await diego.GetAsync("/api/billing/integrity-findings", s.Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync("/api/billing/integrity-findings?tab=nope", s.Ct)).StatusCode);
    }

    [Fact(Timeout = 300_000)]
    public async Task Invoices_from_drafts_issued_days_before_are_checked_and_the_job_runs_once_a_day()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested(); // s.Ct carries it into every call
        await using var s = await SetupAsync(database, "bic_drafts");
        var diego = s.As("diego.billing");
        var created = await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created);
        var series = Guid.Parse((string)created["id"]!);
        // Number 1001 lost before the series' first Invoice: with no mark yet, the check starts from the first number.
        await WithBillingAsync(s, db => db.InvoiceSeries.Where(x => x.Id == series).ExecuteUpdateAsync(u => u.SetProperty(x => x.NextNumber, 1002L), s.Ct));
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);

        // Once a Tenant day: the second call of the day does nothing.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var job = scope.ServiceProvider.GetServices<IPeriodicJob>().OfType<BillingIntegrityCheck>().Single();
            await job.RunAsync(s.Ct);
            await job.RunAsync(s.Ct);
        }

        Assert.Equal(1, await WithBillingAsync(s, db => db.IntegrityCheckRuns.CountAsync(s.Ct)));
        Assert.Empty(await OpenAsync(s));

        // Two runs later the Drafts' Issuance is out of the window; then the Drafts are approved and their Invoices issued.
        s.Clock.Now = s.Clock.Now.AddDays(2);
        await RunAsync(s);
        s.Clock.Now = s.Clock.Now.AddDays(2);
        await RunAsync(s);
        foreach (var draft in (await IssueViewAsync(diego, prebill))["drafts"]!.AsArray())
        {
            var current = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/draft-invoices/{draft!["id"]}", s.Ct))!;
            var version = (int)(current["version"] ?? current["draft"]?["version"])!;
            await PostAsync(s.Admin, $"/api/draft-invoices/{draft["id"]}/approve", new { version, approverName = "Compras do cliente" }, HttpStatusCode.OK);
        }

        await PostAsync(diego, "/api/draft-invoices/issue-invoices", new { prebillIds = new[] { prebill } }, HttpStatusCode.Accepted);
        await RunJobsAsync(s);
        await DrainAsync(s, PrebillItemStatus.Kind);
        await DrainAsync(s, PrebillItemStatusDone.Kind);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        var run = await RunAsync(s);
        var gap = Assert.Single(await OpenAsync(s));
        Assert.Equal((IntegrityChecks.InvoiceNumberGap, series), (gap.CheckCode, gap.SubjectId));
        Assert.Contains("\"first\":1001,\"count\":1", gap.Detail);
        Assert.True(run.Checked >= 4); // the Invoices and their Drafts were read through the Drafts' Issuance

        // A Draft 0,01 off its Invoice: draft-invoice-mismatch on the Draft (and issuance-amounts, the Draft no longer the sum of its
        // rows), confirmed on the next run, resolved once corrected.
        var (invoice, _, _) = await InvoicesAsync(s, prebill);
        var draftId = await WithBillingAsync(s, db => db.DraftInvoices.Where(d => d.InvoiceId == invoice).Select(d => d.Id).SingleAsync(s.Ct));
        await WithBillingAsync(s, db => db.DraftInvoices.Where(d => d.Id == draftId).ExecuteUpdateAsync(u => u.SetProperty(d => d.Net, d => d.Net - 0.01m), s.Ct));
        s.Clock.Now = s.Clock.Now.AddDays(2);
        await RunAsync(s);
        s.Clock.Now = s.Clock.Now.AddDays(2);
        await RunAsync(s);
        var mismatch = (await OpenAsync(s)).Single(f => f.CheckCode == IntegrityChecks.DraftInvoiceMismatch);
        Assert.Equal((draftId, "draft-invoice", true), (mismatch.SubjectId, mismatch.SubjectKind, mismatch.Confirmed));
        Assert.Contains(invoice.ToString(), mismatch.Detail);
        Assert.Contains(await OpenAsync(s), f => f.CheckCode == IntegrityChecks.IssuanceAmounts && f.SubjectId == draftId);
        await WithBillingAsync(s, db => db.DraftInvoices.Where(d => d.Id == draftId).ExecuteUpdateAsync(u => u.SetProperty(d => d.Net, d => d.Net + 0.01m), s.Ct));
        await RunAsync(s);
        Assert.DoesNotContain(await OpenAsync(s), f => f.SubjectId == draftId);
    }

    [Fact(Timeout = 300_000)]
    public async Task A_reissued_invoice_keeps_its_entries_and_a_preload_floors_the_gaps_at_its_legacy_last()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested(); // s.Ct carries it into every call
        await using var s = await SetupAsync(database, "bic_reissue");
        var diego = s.As("diego.billing");
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created);
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        await DrainAsync(s, PrebillItemStatus.Kind);
        await DrainAsync(s, PrebillItemStatusDone.Kind);
        var (first, _, series) = await InvoicesAsync(s, prebill);
        var entry = await FirstEntryAsync(s, prebill);
        Assert.Equal(first, await WithTimeAsync(s, db => db.TimeEntries.Where(e => e.Id == entry).Select(e => e.InvoiceRef).SingleAsync(s.Ct)));

        // Reemitir the first Invoice: the entries keep pointing to it (Reemitir touches no item), and its replacement shares its Issuance
        // and Payor position, so nothing is found.
        var old = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{first}", s.Ct))!;
        await PostAsync(diego, $"/api/invoices/{first}/reissue", new { version = (int)old["invoice"]!["version"]!, reason = "Endereço novo" }, HttpStatusCode.OK);
        await RunAsync(s);
        Assert.Empty(await OpenAsync(s));

        // The replacement cancelled behind the API while the other Payor's Invoice stays live: the entries are Billed by a cancelled
        // Invoice no live one replaces, which a live Invoice of the Pre-bill no longer excuses.
        var replacement = await WithBillingAsync(s, db => db.Invoices.Where(i => i.ReplacesId == first).Select(i => new { i.Id, i.Number }).SingleAsync(s.Ct));
        await WithBillingAsync(s, db => db.Invoices.Where(i => i.Id == replacement.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(i => i.State, InvoiceState.Canceled).SetProperty(i => i.CanceledAt, (DateTimeOffset?)s.Clock.Now), s.Ct));
        await RunAsync(s);
        var billed = Assert.Single(await OpenAsync(s), f => f.CheckCode == IntegrityChecks.EntriesBilledByCanceled);
        Assert.Equal(prebill, billed.SubjectId);
        Assert.Contains(entry.ToString(), billed.Detail);

        // A Pre-load run after the platform issued records the platform's next number; the floor is its legacy last (none above the
        // first number here), so a platform gap below that next number is still found on a first run.
        await WithBillingAsync(s, db => db.Invoices.Where(i => i.Id == replacement.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.Number, replacement.Number + 2), s.Ct));
        await WithBillingAsync(s, async db =>
        {
            db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series, "preloaded", $"legacy last 1000, next {replacement.Number + 10}", "preload", s.Clock.Now));
            await db.SaveChangesAsync(s.Ct);
            return await db.IntegrityCheckRuns.ExecuteDeleteAsync(s.Ct);
        });
        await RunAsync(s);
        var gap = Assert.Single(await OpenAsync(s), f => f.CheckCode == IntegrityChecks.InvoiceNumberGap);
        Assert.Contains($"\"ranges\":[[{replacement.Number},{replacement.Number + 1}]]", gap.Detail);
    }

    private static async Task<IntegrityCheckRun> RunAsync(Setup s)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingIntegrityCheck>().RunNowAsync(s.Ct);
    }

    private static Task<List<IntegrityFinding>> OpenAsync(Setup s) =>
        WithBillingAsync(s, db => db.IntegrityFindings.AsNoTracking().Where(f => f.ResolvedAt == null).ToListAsync(s.Ct));

    /// <summary>Row counts of the billing tables the check reads, to show it changes none.</summary>
    private static Task<long[]> BillingRowsAsync(Setup s) => WithBillingAsync(s, async db => new long[]
    {
        await db.Prebills.LongCountAsync(s.Ct), await db.PrebillMatters.LongCountAsync(s.Ct), await db.PrebillPayorTotals.LongCountAsync(s.Ct),
        await db.PrebillLines.LongCountAsync(s.Ct), await db.Invoices.LongCountAsync(s.Ct), await db.DraftInvoices.LongCountAsync(s.Ct),
        await db.IssuanceAmounts.LongCountAsync(s.Ct), await db.IntegrityFindings.LongCountAsync(s.Ct),
    });

    private static async Task<(Guid First, Guid Second, Guid Series)> InvoicesAsync(Setup s, Guid prebill)
    {
        var invoices = await WithBillingAsync(s, db => db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill && i.State == InvoiceState.Issued)
            .OrderBy(i => i.Number).Select(i => new { i.Id, i.SeriesId }).ToListAsync(s.Ct));
        return (invoices[0].Id, invoices.Count > 1 ? invoices[1].Id : Guid.Empty, invoices[0].SeriesId);
    }

    private static Task<Guid> FirstEntryAsync(Setup s, Guid prebill) =>
        WithBillingAsync(s, db => db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time)
            .OrderBy(l => l.SourceId).Select(l => l.SourceId).FirstAsync(s.Ct));

    private static async Task<T> WithBillingAsync<T>(Setup s, Func<BillingDbContext, Task<T>> work)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await work(scope.ServiceProvider.GetRequiredService<BillingDbContext>());
    }

    private static async Task<T> WithTimeAsync<T>(Setup s, Func<TimeExpenseDbContext, Task<T>> work)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await work(scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>());
    }

    private static async Task DrainAsync(Setup s, string kind)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<IOutboxDrain>().DrainAsync(kind, s.Ct);
    }
}
