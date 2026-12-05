using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The issue path's runs, clocks and scale (docs/specs/invoices.md §3.4.3): fencing an older run, the job ending mid-unit, workers'
/// clocks behind or across midnight, a unit failing on every start, and two jobs numbering 200 Drafts or 200 Invoices at once. One Tenant serves the
/// class (<see cref="DraftInvoiceIssueRunTenant"/>): each test gets its own office, whose draft series starts at 731, so its numbers,
/// dates and series are its own; the clock and checkpoints are reset before each. Split from <see cref="DraftInvoiceApiTests"/> so the
/// Oracle shards can spread them and the Tenant is provisioned once. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class DraftInvoiceIssueRunTests(DraftInvoiceIssueRunTenant tenant) : IClassFixture<DraftInvoiceIssueRunTenant>
{
    /// <summary>
    /// invoices.md §3.4.3 item i: a run that outlived its lease (attempt 1, held inside its chunk of Issuance rows: written under its
    /// fence, not committed) meets the newer run (attempt 2), whose stamp waits for that chunk, deletes its rows and issues: the older run
    /// stops at its next write (its commit), and the
    /// Draft is numbered once with rows that add up to it.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task An_older_run_that_outlived_its_lease_stops_at_its_next_write_and_the_newer_run_issues_once()
    {
        var s = await tenant.ForTestAsync("FEN");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A"]);
        var requestId = Guid.Parse(await IssueAsync(diego, p[0])); // queued, never run by the job runner here
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var holds = 0;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.InRows && id == p[0] && Interlocked.Increment(ref holds) == 1)
            {
                held.SetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            }
        };
        try
        {
            await using var older = s.Factory.Services.CreateTenantScope(s.Tenant);
            var olderRun = Task.Run(async () => await UnitAsync(older, requestId, attempt: 1), ct);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);

            await using var newer = s.Factory.Services.CreateTenantScope(s.Tenant);
            var newerRun = Task.Run(async () => await UnitAsync(newer, requestId, attempt: 2), ct);
            await Task.Delay(TimeSpan.FromSeconds(1), ct); // the newer run's stamp is waiting for the older chunk's row lock
            Assert.False(newerRun.IsCompleted);
            release.SetResult();
            var (issuance, refusal, numbers) = await newerRun;
            Assert.Null(refusal);
            Assert.Equal([731L], numbers.Select(n => n.Number));
            Assert.NotNull(issuance);
            await Assert.ThrowsAsync<IssueFencedException>(() => olderRun);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Equal([731L], await DraftNumbersAsync(diego, p[0]));
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var issued = await db.Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == p[0], ct);
        Assert.Equal((IssuanceState.Done, 2), (issued.State, issued.RunAttempt));
        var draft = await db.DraftInvoices.AsNoTracking().SingleAsync(d => d.PrebillId == p[0], ct);
        Assert.Equal(draft.Gross, await db.IssuanceAmounts.Where(a => a.IssuanceId == issued.Id).SumAsync(a => a.Gross, ct));
        Assert.Equal(1, await db.IssuanceAmounts.CountAsync(a => a.IssuanceId == issued.Id, ct));
    }

    /// <summary>
    /// invoices.md §3.4.3 items i and vi, Fable F3 and F4: the job ends (timed out) while a run is still writing a chunk of Issuance rows.
    /// Failing the unit waits for the Issuance's row, so the chunk commits first and its rows are deleted with the others: the Issuance
    /// ends failed with no row, the Pre-bill back to Encaminhada para minuta, the unit refused not-run and the request ended with its count.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_job_ending_while_a_chunk_is_written_fails_the_Issuance_without_rows_and_ends_the_request()
    {
        var s = await tenant.ForTestAsync("END");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A"]);
        var job = await IssueAsync(diego, p[0]);
        var requestId = Guid.Parse(job);
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var holds = 0;
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.InRows && id == p[0] && Interlocked.Increment(ref holds) == 1)
            {
                held.SetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            }
        };
        try
        {
            await using var running = s.Factory.Services.CreateTenantScope(s.Tenant);
            var run = Task.Run(async () => await UnitAsync(running, requestId, attempt: 1), ct);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);

            await using var ending = s.Factory.Services.CreateTenantScope(s.Tenant);
            var issuer = ending.ServiceProvider.GetServices<LegalDesk.Platform.Jobs.Contracts.IJobHandler>().OfType<DraftInvoiceIssuer>().Single();
            var end = Task.Run(() => issuer.EndedAsync(new LegalDesk.Platform.Jobs.Contracts.JobEnd(Guid.NewGuid(), requestId, LegalDesk.Platform.Jobs.Contracts.JobOutcome.TimedOut, "timeout"), ct), ct);
            await Task.Delay(TimeSpan.FromSeconds(1), ct); // waiting for the Issuance's row, which the chunk holds
            Assert.False(end.IsCompleted);
            release.SetResult();
            await end;
            var (_, refusal, numbers) = await run;
            Assert.Empty(numbers);
            Assert.NotNull(refusal);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var failed = await db.Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == p[0], ct);
        Assert.Equal((IssuanceState.Failed, "not-finished"), (failed.State, failed.FailureCode));
        Assert.Equal(0, await db.IssuanceAmounts.CountAsync(a => a.IssuanceId == failed.Id, ct));
        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal(("Ended", 0, 1), ((string)request["state"]!, (int)request["issued"]!, (int)request["refused"]!));
        Assert.Equal(("Refused", "not-run"), ((string)request["units"]![0]!["outcome"]!, (string)request["units"]![0]!["code"]!));
        var view = await IssueViewAsync(diego, p[0]);
        Assert.Equal(("ForwardedDraft", 0), ((string)view["state"]!, view["drafts"]!.AsArray().Count));
    }

    /// <summary>
    /// invoices.md §3.4.3 item ii, whatever the workers' clocks say (Fable F1): after a Draft numbered on Wednesday 6 January, a worker
    /// whose clock still reads Tuesday 23:59 dates its unit Tuesday at the start, and the commit re-dates it to Wednesday (the series'
    /// last date), never leaving a higher number dated earlier; a unit dated Wednesday and resumed by a worker still on Tuesday keeps
    /// Wednesday, never dated back.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_worker_whose_clock_is_behind_never_dates_a_higher_number_earlier_nor_dates_a_unit_back()
    {
        var s = await tenant.ForTestAsync("SKW");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A", "Cliente B", "Cliente C"]);
        var wednesday = new DateTimeOffset(2027, 1, 6, 0, 0, 30, TimeSpan.FromHours(-3)).ToUniversalTime();
        var tuesdayLate = new DateTimeOffset(2027, 1, 5, 23, 59, 50, TimeSpan.FromHours(-3)).ToUniversalTime();

        s.Clock.Now = wednesday;
        await IssueAsync(diego, p[0]);
        await RunJobsAsync(s);

        s.Clock.Now = tuesdayLate; // a worker behind: its start dates Tuesday
        await IssueAsync(diego, p[1]);
        await RunJobsAsync(s);

        s.Clock.Now = wednesday;
        var failedOnce = 0;
        s.Checkpoints.At = (point, id) =>
        {
            if (point == IssueCheckpoint.AfterSave && id == p[2] && Interlocked.Exchange(ref failedOnce, 1) == 0)
            {
                s.Clock.Now = tuesdayLate; // the unit dated Wednesday is resumed by a worker still on Tuesday
                throw new InvalidOperationException("simulated: the commit fails once, the unit resumes");
            }

            return Task.CompletedTask;
        };
        try
        {
            await IssueAsync(diego, p[2]);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        var drafts = new List<(long Number, string Date)>();
        foreach (var prebill in p)
        {
            var draft = (await IssueViewAsync(diego, prebill))["drafts"]![0]!;
            drafts.Add(((long)draft["number"]!, (string)draft["issueDate"]!));
        }

        Assert.Equal([(731L, "2027-01-06"), (732L, "2027-01-06"), (733L, "2027-01-06")], drafts);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var issuances = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issuances.AsNoTracking()
            .Where(i => p.Contains(i.PrebillId) && i.State == IssuanceState.Done).ToDictionaryAsync(i => i.PrebillId, ct);
        Assert.Null(issuances[p[0]].RedatedAt);
        Assert.NotNull(issuances[p[1]].RedatedAt); // Tuesday → Wednesday at its commit
        Assert.Null(issuances[p[2]].RedatedAt);    // kept Wednesday when resumed on Tuesday
        var series = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AsNoTracking()
            .SingleAsync(x => x.OfficeId == Guid.Parse(s.Office) && x.Document == SeriesDocument.Draft, ct);
        Assert.Equal(new DateOnly(2027, 1, 6), series.LastIssueDate);
    }

    /// <summary>
    /// invoices.md §3.4.3 item ii: a unit started at 23:59 that reaches its commit after midnight is re-dated to the new day before it
    /// keeps a number (the first take rolls back), and its due date follows the new issue date.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_unit_committing_after_midnight_is_dated_the_day_its_number_is_taken()
    {
        var s = await tenant.ForTestAsync("MID");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente A"]);
        var evening = new DateTimeOffset(2027, 1, 5, 23, 59, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
        s.Clock.Now = evening;
        var takes = 0;
        s.Checkpoints.At = (point, id) =>
        {
            if (point == IssueCheckpoint.AfterTake && id == p[0] && Interlocked.Increment(ref takes) == 1)
            {
                s.Clock.Now = evening.AddMinutes(2); // 00:01 on Wednesday 6 January, while the series is held
            }

            return Task.CompletedTask;
        };
        try
        {
            await IssueAsync(diego, p[0]);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Equal(2, takes);
        var view = await IssueViewAsync(diego, p[0]);
        var draft = view["drafts"]![0]!;
        Assert.Equal(("DraftIssued", 731L, "2027-01-06"), ((string)view["state"]!, (long)draft["number"]!, (string)draft["issueDate"]!));
        Assert.Equal(DateOnly.Parse((string)draft["issueDate"]!, System.Globalization.CultureInfo.InvariantCulture).AddDays(30),
            DateOnly.Parse((string)draft["dueDate"]!, System.Globalization.CultureInfo.InvariantCulture));
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var issuance = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issuances.AsNoTracking().SingleAsync(i => i.PrebillId == p[0], ct);
        Assert.Equal((new DateOnly(2027, 1, 6), evening.AddMinutes(2)), (issuance.IssueDate, issuance.RedatedAt!.Value));
    }

    /// <summary>
    /// invoices.md §3.4.3 item vi: a unit whose commit fails technically on every start is refused <c>failed</c> after its third start,
    /// keeping no number, and the next Pre-bill of the same request is issued with the first number.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_unit_failing_on_every_start_is_refused_failed_and_the_requests_other_units_are_issued()
    {
        var s = await tenant.ForTestAsync("POI");
        var ct = TestContext.Current.CancellationToken;
        var elisa = s.As("elisa.billingadmin");
        var p = await ForwardedAsync(s, elisa, ["Cliente A", "Cliente B"]);
        var failures = 0;
        s.Checkpoints.At = (point, id) =>
        {
            if (point == IssueCheckpoint.AfterSave && id == p[0])
            {
                Interlocked.Increment(ref failures);
                throw new InvalidOperationException("simulated: a defect that fails this Pre-bill's commit every time");
            }

            return Task.CompletedTask;
        };
        string job;
        try
        {
            job = (string)(await PostAsync(elisa, "/api/prebills/issue", new { prebillIds = new[] { p[0], p[1] } }, HttpStatusCode.Accepted))["jobId"]!;
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        Assert.Equal(IssueRequestUnit.MaxAttempts, failures);
        var request = (await elisa.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal((1, 1), ((int)request["issued"]!, (int)request["refused"]!));
        Assert.Equal(("Refused", "failed"), ((string)request["units"]![0]!["outcome"]!, (string)request["units"]![0]!["code"]!));
        Assert.Equal(("Issued", 731L), ((string)request["units"]![1]!["outcome"]!, (long)request["units"]![1]!["firstNumber"]!));
        var failed = await IssueViewAsync(elisa, p[0]);
        Assert.Equal(("ForwardedDraft", 0), ((string)failed["state"]!, failed["drafts"]!.AsArray().Count));

        // Fixed, it issues with the next number: the failed unit kept none.
        await IssueAsync(elisa, p[0]);
        await RunJobsAsync(s);
        Assert.Equal([732L], await DraftNumbersAsync(elisa, p[0]));
    }

    /// <summary>
    /// invoices.md §4 "How it is tested", §3.4.3 item iii, §3.4.4: two issue jobs run at once over 20 Pre-bills of ten Payors each (200
    /// Drafts, or 200 Invoices, in one office's series) while the day turns at midnight half way: the numbers are one contiguous range
    /// with no repeat, each Pre-bill's documents are consecutive in Payor order, and along the series a higher number never has an earlier
    /// issue date.
    /// </summary>
    [Theory(Timeout = 600_000)]
    [InlineData("draft")]
    [InlineData("invoice")]
    public async Task Two_concurrent_issue_jobs_across_midnight_number_200_documents_gapless_and_chronological(string document)
    {
        var s = await tenant.ForTestAsync("SC" + document[0]);
        var ct = TestContext.Current.CancellationToken;
        var (diego, elisa) = (s.As("diego.billing"), s.As("elisa.billingadmin"));
        var payors = new List<string> { s.ClientPerson, s.HoldingPerson };
        for (var i = 0; i < 8; i++)
        {
            payors.Add(await PayorPersonAsync(s, $"Pagador Fictício {document} {i:D2}", (document == "invoice" ? 210 : 200) + i)); // CPFs of its own per run
        }

        var arrangements = new List<string>();
        for (var a = 0; a < 20; a++)
        {
            arrangements.Add(await PayorsArrangementAsync(s, $"Contrato {document} {a:D2}", [.. payors.Select(person => (person, 10m, (Guid?)null))]));
        }

        var p = await GenerateAsync(s, [.. arrangements]);
        foreach (var prebill in p)
        {
            await ConcludeAllAsync(s, prebill);
            await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document }, HttpStatusCode.OK);
        }

        var evening = new DateTimeOffset(2027, 1, 5, 23, 59, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
        s.Clock.Now = evening;
        var commits = 0;
        var turned = 0;
        var inFlight = new HashSet<Guid>();
        var overlap = 0;
        s.Checkpoints.At = (point, id) =>
        {
            lock (inFlight)
            {
                if (point == IssueCheckpoint.BeforeRows)
                {
                    inFlight.Add(id);
                    overlap = Math.Max(overlap, inFlight.Count);
                }
                else if (point == IssueCheckpoint.AfterCommit)
                {
                    inFlight.Remove(id);
                }
            }

            if (point == IssueCheckpoint.AfterCommit)
            {
                Interlocked.Increment(ref commits);
            }

            // The day turns at the take of the first unit after 10 commits: that unit was dated on the 5th at its start and its commit
            // reads the clock after this checkpoint, so it is always re-dated, however the two jobs interleave (a turn between units, as
            // at the 10th commit before, could miss every started unit under load).
            if (point == IssueCheckpoint.BeforeTake && Volatile.Read(ref commits) >= 10 && Interlocked.Exchange(ref turned, 1) == 0)
            {
                s.Clock.Now = evening.AddMinutes(2);
            }

            return Task.CompletedTask;
        };
        try
        {
            await PostAsync(diego, "/api/prebills/issue", new { prebillIds = p.Where((_, i) => i % 2 == 0), document }, HttpStatusCode.Accepted);
            await PostAsync(elisa, "/api/prebills/issue", new { prebillIds = p.Where((_, i) => i % 2 == 1), document }, HttpStatusCode.Accepted);
            await RunJobsAsync(s);
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var drafts = document == "invoice"
            ? await billing.Invoices.AsNoTracking().Where(d => p.Contains(d.PrebillId)).Select(d => new { d.PrebillId, d.PayorPosition, d.Number, d.IssueDate }).ToListAsync(ct)
            : await billing.DraftInvoices.AsNoTracking().Where(d => p.Contains(d.PrebillId)).Select(d => new { d.PrebillId, d.PayorPosition, d.Number, d.IssueDate }).ToListAsync(ct);
        Assert.Equal(document == "invoice" ? 0 : 200, await billing.DraftInvoices.CountAsync(d => p.Contains(d.PrebillId), ct));
        Assert.All(await billing.Prebills.AsNoTracking().Where(x => p.Contains(x.Id)).Select(x => x.State).ToListAsync(ct),
            state => Assert.Equal(document == "invoice" ? PrebillState.Invoiced : PrebillState.DraftIssued, state));
        Assert.Equal(200, drafts.Count);
        var byNumber = drafts.OrderBy(d => d.Number).ToList();
        Assert.Equal(Enumerable.Range(731, 200).Select(n => (long)n), byNumber.Select(d => d.Number));
        for (var i = 1; i < byNumber.Count; i++)
        {
            Assert.True(byNumber[i - 1].IssueDate <= byNumber[i].IssueDate, $"{byNumber[i].Number} is dated before {byNumber[i - 1].Number}");
        }

        foreach (var group in drafts.GroupBy(d => d.PrebillId))
        {
            var ordered = group.OrderBy(d => d.PayorPosition).Select(d => d.Number).ToList();
            Assert.Equal(Enumerable.Range((int)ordered[0], 10).Select(n => (long)n), ordered);
        }

        Assert.Equal([new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 6)], drafts.Select(d => d.IssueDate).Distinct().Order());
        Assert.True(overlap >= 2, "The two jobs never had units in flight at the same time.");
        Assert.True(await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issuances.AnyAsync(i => p.Contains(i.PrebillId) && i.RedatedAt != null, ct),
            "No unit was in flight when the day turned: the re-date was not exercised.");
    }

    /// <summary>
    /// invoices.md §3.4.3 "Bookkeeping" (Opus and Fable follow-up 4): the job ends while a unit's commit holds the Pre-bill's header past
    /// the 5 s lock timeout. Failing the unit meets <c>busy</c> and tries again instead of leaving the Pre-bill <i>Emitindo</i>; by then
    /// the commit has issued the unit, so the end leaves it issued and ends the request with it counted.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_job_ending_while_a_commit_holds_the_Pre_bill_past_the_lock_timeout_tries_again_and_keeps_the_unit_issued()
    {
        var s = await tenant.ForTestAsync("BSY");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var p = await ForwardedAsync(s, diego, ["Cliente Ocupado"]);
        var job = await IssueAsync(diego, p[0]);
        var requestId = Guid.Parse(job);
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.BeforeTake && id == p[0])
            {
                held.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            }
        };
        try
        {
            await using var running = s.Factory.Services.CreateTenantScope(s.Tenant);
            var run = Task.Run(async () => await UnitAsync(running, requestId, attempt: 1), ct);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);

            await using var ending = s.Factory.Services.CreateTenantScope(s.Tenant);
            var issuer = ending.ServiceProvider.GetServices<LegalDesk.Platform.Jobs.Contracts.IJobHandler>().OfType<DraftInvoiceIssuer>().Single();
            var end = Task.Run(() => issuer.EndedAsync(new LegalDesk.Platform.Jobs.Contracts.JobEnd(Guid.NewGuid(), requestId, LegalDesk.Platform.Jobs.Contracts.JobOutcome.TimedOut, "timeout"), ct), ct);
            await Task.Delay(TimeSpan.FromSeconds(7), ct); // past the first try's 5 s lock timeout: it met busy and waits to try again
            Assert.False(end.IsCompleted);
            release.SetResult();
            var (_, refusal, numbers) = await run;
            Assert.Null(refusal);
            Assert.Equal([731L], numbers.Select(n => n.Number));
            await end;
        }
        finally
        {
            s.Checkpoints.At = null;
        }

        var request = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoice-jobs/{job}", ct))!;
        Assert.Equal(("Ended", 1, 0), ((string)request["state"]!, (int)request["issued"]!, (int)request["refused"]!));
        Assert.Equal("Issued", (string)request["units"]![0]!["outcome"]!);
        Assert.Equal([731L], await DraftNumbersAsync(diego, p[0]));
    }
}

/// <summary>
/// The one Tenant of <see cref="DraftInvoiceIssueRunTests"/> (the class's tests run one at a time, in the serial Pre-bill collection).
/// </summary>
public sealed class DraftInvoiceIssueRunTenant(DatabaseFixture database) : IAsyncLifetime
{
    private DraftInvoiceHarness.Setup? setup;
    private static readonly int[] Days = [5, 7, 12, 14, 19, 21, 26, 28, 1];
    private int tests = -1;

    public async ValueTask InitializeAsync() => setup = await DraftInvoiceHarness.SetupAsync(database, "di_issue_run");

    public async ValueTask DisposeAsync()
    {
        if (setup is not null)
        {
            await setup.DisposeAsync();
        }
    }

    /// <summary>A test's own office with its draft and invoice series from 731; the clock back at <see cref="DraftInvoiceHarness.Now"/>, no checkpoint.</summary>
    internal async Task<DraftInvoiceHarness.Setup> ForTestAsync(string code)
    {
        var s = setup!;
        s.Clock.Now = DraftInvoiceHarness.Now;
        s.Checkpoints.At = null;
        s.DatabaseClock.Behind = TimeSpan.Zero;
        var office = (string)(await s.Admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "IR-" + code, name = "Unidade fictícia " + code }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created))["id"]!;
        foreach (var document in new[] { "Draft", "Invoice" })
        {
            await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = office, document, kind = "Standard", firstNumber = 731 }, s.Ct)
                .OkAsync(s.Ct, HttpStatusCode.Created);
        }

        // Two weekdays of October per test, so the shared Professional's days stay under 24 hours (the scale test records 20 h a day).
        // Never reused: a day shared with another test could pass 24 h and fail far from the cause; add a day for a new test.
        var n = Interlocked.Increment(ref tests);
        return n < Days.Length
            ? s with { Office = office, FirstDay = Days[n] }
            : throw new InvalidOperationException($"DraftInvoiceIssueRunTests has more tests than days in Days ({Days.Length}): add a day.");
    }
}
