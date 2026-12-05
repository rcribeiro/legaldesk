using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// A Time Entries Pre-load re-run leaves alone the entries the platform owns (docs/specs/prebill-emission.md §6.4; #331 and #335
/// reviews): on one of our Pre-bills, linked by real generation, or billed by our Invoice. It compares the legacy row with what the
/// last run applied, never with the entry, so a Pre-bill review edit is no divergence. A fake legacy source lets the rows change
/// between runs.
/// </summary>
public sealed partial class TimeEntriesPreloadOwnedTests(DatabaseFixture database) : PrebillEmissionTestBase(database)
{
    [Fact]
    public async Task A_rerun_leaves_the_entries_the_platform_owns_alone()
    {
        var s = await SetupAsync("te_owned", routed: true);
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Four entries recorded here and valued: ts-1 on M1, ts-2 to ts-4 on M2. They are then marked as migrated from the fake rows.
        var e1 = await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var e2 = await s.EntryAsync(s.M2, s.Cf, "2026-10-06", 60);
        var e3 = await s.EntryAsync(s.M2, s.Cf, "2026-10-07", 60);
        var e4 = await s.EntryAsync(s.M2, s.Cf, "2026-10-08", 60);
        await s.DrainValuationsAsync();
        var legacy = new Dictionary<string, string> { [e1] = "ts-1", [e2] = "ts-2", [e3] = "ts-3", [e4] = "ts-4" };
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            foreach (var (matter, id) in new[] { (s.M1, "m-1"), (s.M2, "m-2") })
            {
                await legal.Matters.Where(m => m.Id == Guid.Parse(matter)).ExecuteUpdateAsync(u => u.SetProperty(m => m.LegacySource, LegalLegacySources.Matter).SetProperty(m => m.LegacyId, id), ct);
            }

            var timeExpense = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            await timeExpense.Professionals.Where(p => p.Id == Guid.Parse(s.Cf))
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.LegacySource, "ldesk.cad_profissional").SetProperty(p => p.LegacyId, "prof-1"), ct);
            await timeExpense.ActivityTypes.Where(a => a.Id == Guid.Parse(s.Activity))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.LegacySource, "ldesk.cad_tipoatividade").SetProperty(a => a.LegacyId, "act-1"), ct);
            foreach (var (entry, id) in legacy)
            {
                await timeExpense.TimeEntries.Where(e => e.Id == Guid.Parse(entry))
                    .ExecuteUpdateAsync(u => u.SetProperty(e => e.LegacySource, "ldesk.fat_timesheet").SetProperty(e => e.LegacyId, id), ct);
            }
        }

        // M2's Pre-bill is generated and canceled: its lines stay on a canceled Pre-bill of ours, which holds nothing.
        var m2 = (string)(await s.Api.OwnArrangementAsync(s.M2, ct))["id"]!;
        await s.BatchAsync(new { arrangementIds = new[] { m2 }, feesTo = "2026-10-31" });
        var canceled = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={m2}", ct))!["items"]![0]!;
        await s.Api.PostAsJsonAsync($"/api/prebills/{canceled["id"]}/cancel", new { version = (int)canceled["version"]!, reason = "Período errado" }, ct).OkAsync(ct);

        // First run: the rows as they are here, but ts-2 rejected with a reason and a fractional time (a Data Issue), ts-3 under a
        // legacy fixed-fee review (locked by the legacy itself).
        var source = new FakeSource();
        foreach (var (id, day) in new[] { ("ts-1", "2026-10-05"), ("ts-2", "2026-10-06"), ("ts-3", "2026-10-07"), ("ts-4", "2026-10-08") })
        {
            source.Rows[id] = new FakeRow(id, id == "ts-1" ? "m-1" : "m-2", day) { FixedFeeReview = id == "ts-3" };
        }

        source.Rows["ts-2"] = source.Rows["ts-2"] with { Minutes = 30.5m, Rejected = true };
        source.Reasons.Add(("ts-2", "mr-1"));
        var first = await RunAsync(s, source, ct);
        Assert.Equal((4L, 0L), (first.Read, first.Created));
        Assert.Contains(first.Issues, i => i.Code == "fractional-minutes" && i.LegacyId == "ts-2");

        // M1's Pre-bill takes ts-1 by real generation; ts-2 is billed by an Invoice of ours. Carla, M1's Section Reviewer, edits
        // ts-1's Narrative: the entry differs from the legacy row now, through the platform.
        var m1 = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        await s.BatchAsync(new { arrangementIds = new[] { m1 }, feesTo = "2026-10-31" });
        var prebill = Guid.Parse((string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={m1}", ct))!["items"]![0]!["id"]!);
        var line = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines?matterId={s.M1}&kind=Time", ct))!["items"]![0]!["id"]!;
        var version = (int)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", ct))!["items"]!.AsArray()
            .First(x => (string)x!["matterId"]! == s.M1)!["review"]!["contentVersion"]!;
        using (var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review")
        {
            Content = JsonContent.Create(new { action = "edit-narrative", lineIds = new[] { line }, sectionVersions = new Dictionary<string, int> { [s.M1] = version }, narrative = "Pesquisa revisada" }),
        })
        {
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            var edited = await s.Factory.CreateClient().As("carla.partner", s.Tenant, "user").SendAsync(request, ct);
            Assert.True(edited.StatusCode == HttpStatusCode.OK, await edited.Content.ReadAsStringAsync(ct));
        }

        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse(e2))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Billed).SetProperty(e => e.InvoiceRef, Guid.NewGuid()), ct);
        }

        // Second run, the legacy unchanged: the owned entries are kept, counted as updated, and nothing is reported, the review edit
        // included. The reconciliation balances.
        var writes = new ConcurrentQueue<string>();
        var second = await RunAsync(s, source, ct, writes);
        Assert.DoesNotContain(second.Warnings, w => w.Code == "entry-owned-by-platform");
        Assert.Equal(2L, second.Totals["entry-owned-by-platform"]);
        Assert.Equal(second.Read, second.Created + second.Updated + second.Merged + second.Problems.Count);
        // Nothing changed in the legacy, so nothing is written to the entries or their reasons: no lock, no delete, no update.
        Assert.DoesNotContain(writes, c => EntryWrite().IsMatch(c));

        // The legacy changes every row: 90 minutes, ts-1 approved there, ts-2's rejection reason and fractional time gone.
        foreach (var id in source.Rows.Keys.ToList())
        {
            source.Rows[id] = source.Rows[id] with { Minutes = 90m };
        }

        source.Rows["ts-1"] = source.Rows["ts-1"] with { Approved = true };
        source.Rows["ts-2"] = source.Rows["ts-2"] with { Rejected = false };
        source.Reasons.Clear();
        var changed = new ConcurrentQueue<string>();
        var third = await RunAsync(s, source, ct, changed);
        Assert.Contains(changed, c => EntryWrite().IsMatch(c)); // the capture sees writes when there are some
        Assert.Equal(["ts-1", "ts-2"], third.Warnings.Where(w => w.Code == "entry-owned-by-platform").Select(w => w.LegacyId).Order(StringComparer.Ordinal));
        Assert.Equal(third.Read, third.Created + third.Updated + third.Merged + third.Problems.Count);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var timeExpense = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var entries = await timeExpense.TimeEntries.AsNoTracking().Where(e => e.LegacyId != null).ToDictionaryAsync(e => e.LegacyId!, ct);
            // ts-1: on our Pre-bill, with the review's Narrative and its own approval.
            Assert.Equal((60, true, "Pesquisa revisada", ApprovalStatus.Pending),
                (entries["ts-1"].WorkedMinutes, entries["ts-1"].OnPreBill, entries["ts-1"].Narrative, entries["ts-1"].ApprovalStatus));
            // ts-2: billed by our Invoice, still rejected, with its reason and its open Data Issue.
            Assert.Equal((31, BillingStatus.Billed, ApprovalStatus.Rejected), (entries["ts-2"].WorkedMinutes, entries["ts-2"].BillingStatus, entries["ts-2"].ApprovalStatus));
            Assert.Single(await timeExpense.TimeEntryRejectionReasons.AsNoTracking().Where(r => r.TimeEntryId == entries["ts-2"].Id).ToListAsync(ct));
            var issue = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .SingleAsync(i => i.RecordId == entries["ts-2"].Id && i.Code == "fractional-minutes", ct);
            Assert.Equal(DataIssueStatus.Open, issue.Status);
            // ts-3: locked by the legacy and only on a canceled Pre-bill of ours: the legacy decides. ts-4: free.
            Assert.Equal((90, true), (entries["ts-3"].WorkedMinutes, entries["ts-3"].OnPreBill));
            Assert.Equal(90, entries["ts-4"].WorkedMinutes);
        }
    }

    /// <summary>An insert, update or delete of a time entry or its rejection reasons, on PostgreSQL or Oracle (any quoting, any case).</summary>
    [GeneratedRegex(@"^\s*(INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+\S*time_entry(_rejection_reason)?\b", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex EntryWrite();

    /// <summary>Runs the step; with <paramref name="commands"/>, the text of the database commands it sends that may have written.</summary>
    private static async Task<EntityReport> RunAsync(Setup s, FakeSource source, CancellationToken ct, ConcurrentQueue<string>? commands = null)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var step = scope.ServiceProvider.GetServices<IPreloadStep>().Single(x => x.Name == "time-expense.time-entries");
        var report = new PreloadReport();
        using var run = new Activity("time-entries-preload-test").Start();
        var tag = Guid.NewGuid().ToString();
        run.SetTag(CommandCapture.Tag, tag);
        using (commands is null ? null : CommandCapture.Start(tag, commands))
        {
            await step.RunAsync(new PreloadContext(source, dryRun: false, report), ct);
        }

        Assert.Empty(report.For("time-entry").Problems);
        return report.For("time-entry");
    }

    /// <summary>
    /// The text of the EF Core commands sent under one Activity tag (the test's run only, never a parallel test's) that may have
    /// written: every command but a statement that reported 0 rows affected (an UPDATE whose filter kept no row writes nothing).
    /// </summary>
    private static class CommandCapture
    {
        public const string Tag = "preload.test";
        private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> Runs = new(StringComparer.Ordinal);
        private static int _subscribed;

        public static IDisposable Start(string tag, ConcurrentQueue<string> into)
        {
            Runs[tag] = into;
            if (Interlocked.Exchange(ref _subscribed, 1) == 0)
            {
                DiagnosticListener.AllListeners.Subscribe(new Observer<DiagnosticListener>(listener =>
                {
                    if (listener.Name == "Microsoft.EntityFrameworkCore")
                    {
                        listener.Subscribe(new Observer<KeyValuePair<string, object?>>(e =>
                        {
                            if (e.Value is CommandExecutedEventData data && !(data.Result is int rows && rows == 0))
                            {
                                for (var activity = Activity.Current; activity is not null; activity = activity.Parent)
                                {
                                    if (activity.GetTagItem(Tag) is string t && Runs.TryGetValue(t, out var queue))
                                    {
                                        queue.Enqueue(data.Command.CommandText);
                                        return;
                                    }
                                }
                            }
                        }), name => name == "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted");
                    }
                }));
            }

            return new Stop(tag);
        }

        private sealed class Stop(string tag) : IDisposable
        {
            public void Dispose() => Runs.TryRemove(tag, out _);
        }

        private sealed class Observer<T>(Action<T> next) : IObserver<T>
        {
            public void OnCompleted()
            {
            }

            public void OnError(Exception error)
            {
            }

            public void OnNext(T value) => next(value);
        }
    }

    /// <summary>One legacy time row; synthetic values only.</summary>
    private sealed record FakeRow(string Id, string Matter, string Day)
    {
        public decimal Minutes { get; init; } = 60m;
        public bool Rejected { get; init; }
        public bool Approved { get; init; }
        public bool FixedFeeReview { get; init; }
    }

    private sealed class FakeSource : ILegacySource
    {
        public Dictionary<string, FakeRow> Rows { get; } = new(StringComparer.Ordinal);

        /// <summary>The rejection reasons of the rejected rows (<c>FAT_TIMESHEET_FLUXO_APROV</c>).</summary>
        public List<(string Entry, string Reason)> Reasons { get; } = [];

        public string Schema => "LDESK";

        public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            if (sql.Contains("cad_tipoatividade a", StringComparison.Ordinal))
            {
                yield return new Dictionary<string, object?> { ["ID_TIPOATIVIDADE"] = "act-1", ["DESCRICAO"] = "Pesquisa", ["ATIVO"] = "S" };
            }
            else if (sql.Contains("cad_motivo_reprovacao r", StringComparison.Ordinal))
            {
                yield return new Dictionary<string, object?> { ["ID_MOTIVO_REPROVACAO"] = "mr-1", ["DESCRICAO"] = "Falta detalhe", ["ATIVO"] = "S" };
            }
            else if (sql.Contains("fat_timesheet_fluxo_aprov f", StringComparison.Ordinal))
            {
                foreach (var (entry, reason) in Reasons)
                {
                    yield return new Dictionary<string, object?> { ["ID_TIMESHEET"] = entry, ["ID_MOTIVO_REPROVACAO"] = reason };
                }
            }
            else if (sql.Contains("fat_timesheet t", StringComparison.Ordinal))
            {
                foreach (var row in Rows.Values.OrderBy(r => r.Id, StringComparer.Ordinal))
                {
                    yield return new Dictionary<string, object?>
                    {
                        ["ID_TIMESHEET"] = row.Id,
                        ["ID_CASO"] = row.Matter,
                        ["DIA"] = row.Day,
                        ["ID_PROFISSIONAL_TRAB"] = "prof-1",
                        ["ID_PROFISSIONAL_REV"] = "prof-1",
                        ["ID_TIPOATIVIDADE"] = "act-1",
                        ["HORA_TRABALHADA"] = row.Minutes,
                        ["HORA_REVISADA"] = row.Minutes,
                        ["DESCRICAO"] = "Pesquisa fictícia",
                        ["OBSERVACAO"] = null,
                        ["COBRAVEL"] = "S",
                        ["SITUACAO"] = "P",
                        ["REVISAO_FATURAMENTO"] = "N",
                        ["ID_PREFATURA"] = null,
                        ["ID_REVISAO_FIXO"] = row.FixedFeeReview ? "rf-1" : null,
                        ["FLUXO_APROVACAO"] = row.Rejected ? "R" : row.Approved ? "A" : null,
                        ["MOTIVO_REPROVACAO"] = row.Rejected ? "Falta detalhe" : null,
                        ["CASO_LEGADO"] = row.Matter,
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
