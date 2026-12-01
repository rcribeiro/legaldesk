using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Exports.Application;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Exports performance suite (docs/specs/exports.md §3, "How it is tested"): synthetic Time Entries at the largest expected
/// volume (1,000,000 by default; <c>LEGALDESK_PERF_ROWS</c>), exported in the worker. It asserts the Spec's budgets: memory held per
/// Export under 64 MB, the total within 1.5× the Spec's 3 minutes, database time linear in the rows (the whole set takes less than
/// 12× a tenth of it) and no OFFSET in any statement. Runs with <c>LEGALDESK_PERF=1</c> (nightly on PostgreSQL, weekly on Oracle).
/// </summary>
public sealed class ExportPerformanceTests(DatabaseFixture database)
{
    private static bool Enabled => Environment.GetEnvironmentVariable("LEGALDESK_PERF") == "1";

    private static int Rows => int.TryParse(Environment.GetEnvironmentVariable("LEGALDESK_PERF_ROWS"), out var rows) ? rows : 1_000_000;

    [Fact]
    public async Task A_million_time_entries_export_in_the_worker_within_budget_in_constant_memory_and_without_OFFSET()
    {
        Assert.SkipUnless(Enabled, "Set LEGALDESK_PERF=1 to run the performance suite.");
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "perf_exports";
        await using var baseFactory = new ApiFactory(database);
        await using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton(TestJob.Options);
            s.AddScoped<LegalDesk.Platform.Storage.Contracts.IFileStore, DiscardingFileStore>(); // the file itself must not count as the worker's memory
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm Perf", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var (professional, matter, type) = await SetupAsync(admin, ct);
        var days = await SeedAsync(factory.Services, tenant, professional, matter, type, ct);
        factory.Services.GetRequiredService<ExportsOptions>().InlineRowLimit = 0;

        var commands = new ConcurrentBag<string>();
        using var _ = SqlCapture.Start(commands);

        // A tenth of the rows (a date range), then all of them.
        var tenth = await ExportAsync(factory, admin, tenant, $"from={days[0]:yyyy-MM-dd}&to={days[days.Count / 10 - 1]:yyyy-MM-dd}", ct);
        var all = await ExportAsync(factory, admin, tenant, "", ct);

        Assert.Equal(Rows, all.Rows);
        Assert.InRange(all.Elapsed, TimeSpan.Zero, TimeSpan.FromMinutes(3 * 1.5 * Rows / 1_000_000.0 + 0.5));
        Assert.True(all.Elapsed < tenth.Elapsed * 12, $"{Rows} rows took {all.Elapsed}; a tenth took {tenth.Elapsed}: not linear");
        Assert.True(all.PeakBytes < 64L * 1024 * 1024, $"Held up to {all.PeakBytes / 1024 / 1024} MB while exporting");
        Assert.DoesNotContain(commands, c => c.Contains(" OFFSET ", StringComparison.OrdinalIgnoreCase));

        // E-billing codes (docs/specs/ebilling.md, Volumes and performance): a Tenant-wide filter by task code, with no date range,
        // scans time_entry (no index on the codes, on purpose) and must stay within 5 s per million entries.
        var filter = System.Diagnostics.Stopwatch.StartNew();
        var coded = await admin.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>("/api/time-entries?f=ebillingTask:eq:L110", ct);
        filter.Stop();
        Assert.Equal((Rows + 2) / 3, (int)coded!["total"]!);
        Assert.InRange(filter.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5 * Math.Max(1, Rows / 1_000_000.0)));
    }

    private static async Task<(int Rows, TimeSpan Elapsed, long PeakBytes)> ExportAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, HttpClient admin, string tenant, string query, CancellationToken ct)
    {
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var started = await admin.PostAsJsonAsync("/api/exports", new { list = "time-entries", query }, ct);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var id = (string)(await started.Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!;
        var runner = factory.Services.GetRequiredService<JobRunner>();
        var watch = Stopwatch.StartNew();
        await runner.StartDueAsync([tenant], ct);
        var drain = runner.DrainAsync();
        long peak = 0;
        while (!drain.IsCompleted)
        {
            peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true) - baseline);
            await Task.WhenAny(drain, Task.Delay(1000, ct));
        }

        watch.Stop();
        var export = (await admin.GetFromJsonAsync<JsonObject>($"/api/exports/{id}", ct))!;
        Assert.True((string?)export["state"] == "Ready", export.ToJsonString());
        return ((int)export["rowsWritten"]!, watch.Elapsed, peak);
    }

    private static async Task<(Guid Professional, Guid Matter, Guid Type)> SetupAsync(HttpClient admin, CancellationToken ct)
    {
        async Task<JsonObject> PostAsync(string path, object body)
        {
            var response = await admin.PostAsJsonAsync(path, body, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            Assert.True(response.StatusCode == HttpStatusCode.Created, text);
            return JsonNode.Parse(text)!.AsObject();
        }

        var category = (string)(await PostAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }))["id"]!;
        var person = (string)(await PostAsync("/api/persons", new { kind = "Individual", name = "Profissional Fictício", taxId = "39053344705" }))["id"]!;
        var professional = (string)(await PostAsync("/api/professionals",
            new { personId = person, initials = "PF", startedOn = "2020-01-02", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }))["id"]!;
        var client = (string)(await PostAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }))["id"]!;
        var matter = (string)(await PostAsync("/api/matters", new { clientId = client, title = "Contencioso Fictício", openedOn = "2020-01-02" }))["id"]!;
        var type = (string)(await PostAsync("/api/activity-types", new { name = "Pesquisa" }))["id"]!;
        return (Guid.Parse(professional), Guid.Parse(matter), Guid.Parse(type));
    }

    /// <summary>Deterministic synthetic entries, 8 a day from 2021 on, saved 10,000 at a time. Returns the days used, in order.</summary>
    private static async Task<List<DateOnly>> SeedAsync(IServiceProvider services, string tenant, Guid professional, Guid matter, Guid type, CancellationToken ct)
    {
        var first = new DateOnly(2021, 1, 1);
        var now = DateTimeOffset.UtcNow;
        for (var done = 0; done < Rows;)
        {
            await using var scope = services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            var batch = Math.Min(10_000, Rows - done);
            for (var i = 0; i < batch; i++, done++)
            {
                // A third of the entries carry e-billing codes (ADR-0037 §4), for the code filter's budget below.
                db.TimeEntries.Add(TimeEntry.Create(new TimeEntryData(professional, matter, type, first.AddDays(done / 8), 30 + done % 7 * 10,
                    $"Atividade sintética número {done:D7}: análise de documentos e preparação de minuta para o caso de teste", null, done % 5 != 0,
                    Ebilling: done % 3 == 0 ? new EbillingCodes("UTBMS-LIT-1997", "L100", "L110", "A102") : null), "perf", now));
            }

            await db.SaveChangesAsync(ct);
        }

        return Enumerable.Range(0, (Rows + 7) / 8).Select(first.AddDays).ToList();
    }

    /// <summary>
    /// A store that keeps nothing, as S3 holds the file outside the worker, but buffers each 8 MB part as the S3 upload does, so
    /// the memory measured includes the part in flight.
    /// </summary>
    private sealed class DiscardingFileStore : LegalDesk.Platform.Storage.Contracts.IFileStore
    {
        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Stream> OpenAsync(string key, CancellationToken cancellationToken) => throw new FileNotFoundException(key);

        public Task<LegalDesk.Platform.Storage.Contracts.IFileUpload> OpenWriteAsync(string key, string contentType, CancellationToken cancellationToken) =>
            Task.FromResult<LegalDesk.Platform.Storage.Contracts.IFileUpload>(new Upload());

        public Task DeleteAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Uri?> GetDownloadLinkAsync(string key, string fileName, TimeSpan lifetime, CancellationToken cancellationToken) => Task.FromResult<Uri?>(null);

        private sealed class Upload : Stream, LegalDesk.Platform.Storage.Contracts.IFileUpload
        {
            private const int PartSize = 8 * 1024 * 1024;
            private readonly MemoryStream part = new();
            private long length;

            public Stream Content => this;

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => length;
            public override long Position { get => length; set => throw new NotSupportedException(); }

            public Task CompleteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public override void Write(byte[] buffer, int offset, int count)
            {
                while (count > 0)
                {
                    var take = (int)Math.Min(count, PartSize - part.Length);
                    part.Write(buffer, offset, take);
                    (offset, count, length) = (offset + take, count - take, length + take);
                    if (part.Length == PartSize)
                    {
                        part.SetLength(0); // "sent"
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                part.Dispose();
                base.Dispose(disposing);
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }

    /// <summary>Every SQL statement EF Core runs while it is started (the performance suite runs alone).</summary>
    private sealed class SqlCapture : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly ConcurrentBag<string> commands;
        private readonly List<IDisposable> subscriptions = [];

        private SqlCapture(ConcurrentBag<string> commands) => this.commands = commands;

        public static SqlCapture Start(ConcurrentBag<string> commands)
        {
            var capture = new SqlCapture(commands);
            capture.subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(capture));
            return capture;
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.EntityFrameworkCore")
            {
                lock (subscriptions)
                {
                    subscriptions.Add(listener.Subscribe(this));
                }
            }
        }

        public void OnNext(KeyValuePair<string, object?> e)
        {
            if (e.Value is Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData data)
            {
                commands.Add(data.Command.CommandText);
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose()
        {
            lock (subscriptions)
            {
                subscriptions.ForEach(s => s.Dispose());
            }
        }
    }
}
