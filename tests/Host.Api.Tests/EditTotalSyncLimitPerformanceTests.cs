using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// What a synchronous Edit Total costs at its limit, and above it once the path allows (docs/specs/prebill-review.md §3.5 rule 9; the
/// owner's question of 2026-12-05: can the limit go above 500?). One synthetic Pre-bill of Matter sections of the sizes below (20
/// Professionals, October 2026, entries of 12 to 60 minutes at 400,00/h, Billing Increment 6, so that halving every entry is a whole number of increments), created through the API so it runs the
/// same on PostgreSQL and Oracle. With the limit raised to the largest size (<see cref="EditTotalLimits"/>), the Faturista previews and
/// applies a cut by half of each section and undoes it. Each request's wall time and answer size go to the output (the apply holds its
/// section's lock for its transaction). Every size is measured before anything is asserted, so a failure at one size still reports the
/// others. Every line must change and the target be met exactly; at ≤ 500 lines the best run of preview, apply and undo must each
/// meet §4's target for the database (PostgreSQL 1 s, Oracle 2 s). Then the layers must equal a full recompute. Runs with <c>LEGALDESK_PERF=1</c> (Performance workflow, suite
/// <c>edit-total</c>, on demand on both databases).
/// </summary>
public sealed class EditTotalSyncLimitPerformanceTests(DatabaseFixture database)
{
    private static bool Enabled => Environment.GetEnvironmentVariable("LEGALDESK_PERF") == "1";

    /// <summary>
    /// The sections' sizes, <c>LEGALDESK_PERF_EDIT_TOTAL_SIZES</c> (comma-separated), 500 three times by default. Above 500 the synchronous
    /// path can't run yet: Time &amp; Expense takes at most 500 entries per act (<c>PrebillEntryEdits.MaxEntries</c>) and the review path
    /// reads in IN lists of ≤ 500, so 2,000 and 5,000 answer 500 until plan step 11's batches; run them then with this variable.
    /// </summary>
    private static readonly int[] Sizes = (Environment.GetEnvironmentVariable("LEGALDESK_PERF_EDIT_TOTAL_SIZES") ?? "500,500,500")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    private const int Professionals = 20;

    [Fact]
    public async Task Edit_total_of_a_section_at_the_synchronous_limit_in_one_request()
    {
        Assert.SkipUnless(Enabled, "Set LEGALDESK_PERF=1 to run the performance suite.");
        var ct = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        // The test output shows only on failure, so the lines also go to LEGALDESK_PERF_REPORT, which CI prints and puts on its summary.
        var summary = Environment.GetEnvironmentVariable("LEGALDESK_PERF_REPORT");
        void Report(string line)
        {
            output?.WriteLine(line);
            if (!string.IsNullOrEmpty(summary))
            {
                File.AppendAllText(summary, $"- {line}{Environment.NewLine}");
            }
        }

        const string tenant = "perf_edit_total";
        await using var baseFactory = new ApiFactory(database);
        await using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(TestJob.Options);
            services.Replace(ServiceDescriptor.Singleton(new EditTotalLimits(Sizes.Max())));
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm Perf Edit Total", ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        async Task<string> Id(Task<HttpResponseMessage> call) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

        var setup = Stopwatch.StartNew();
        var settings = (await api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await api.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.billingIncrementMinutes"] = 6 } }, ct).OkAsync(ct);
        var category = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "AS", name = "Associado" }, ct));
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct));
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = category, rate = 400m } } }, ct)
            .OkAsync(ct);
        var office = await StaffReferences.OfficeAsync(api);
        var group = await StaffReferences.PracticeGroupAsync(api);
        var professionals = new List<string>();
        for (var p = 0; p <= Professionals; p++)
        {
            var person = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = $"Profissional Fictício {p:00}", taxId = Cpf(p + 1) }, ct));
            var id = await Id(api.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials = $"P{p:00}",
                startedOn = "2024-01-02",
                login = p == Professionals ? "diego.billing" : null,
                period = new { officeId = office, practiceGroupId = group, categoryId = category, partner = false, dailyHours = 8m },
            }, ct));
            if (p < Professionals)
            {
                professionals.Add(id);
            }
        }

        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.BillingClerk, ["diego.billing"], ct);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct));
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct));
        var matters = new List<string>();
        for (var m = 0; m < Sizes.Length; m++)
        {
            matters.Add(await Id(api.PostAsJsonAsync("/api/matters", new { officeId = office, clientId = client, title = $"Caso Fictício {m + 1} de {Sizes[m]} lançamentos", openedOn = "2026-01-05" }, ct)));
        }

        var arrangement = (string)(await api.OwnArrangementAsync(matters[0], ct))["id"]!;
        foreach (var matter in matters.Skip(1))
        {
            await api.PostAsJsonAsync($"/api/matters/{matter}/billing-coverage/move", new { itemKind = "Fees", arrangementId = arrangement, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
                .OkAsync(ct);
        }

        // Each Professional works at most ≈ 5 h a day: entries spread over 20 Professionals and the 31 days of October.
        var n = 0;
        for (var m = 0; m < Sizes.Length; m++)
        {
            for (var i = 0; i < Sizes[m]; i++, n++)
            {
                await api.PostAsJsonAsync("/api/time-entries", new
                {
                    professionalId = professionals[n % Professionals],
                    matterId = matters[m],
                    activityTypeId = activity,
                    workedOn = new DateOnly(2026, 10, 1).AddDays(n / Professionals % 31).ToString("yyyy-MM-dd"),
                    minutes = 12 + (n % 5 * 12),
                    narrative = "Trabalho fictício",
                    billable = true,
                }, ct).OkAsync(ct, HttpStatusCode.Created);
            }
        }

        var prebill = await GenerateAsync(factory, api, tenant, arrangement, ct);
        Report($"Setup: {n:N0} entries through the API and the Pre-bill, {setup.Elapsed.TotalSeconds:N0} s ({database.Provider})");

        var diego = factory.CreateClient().As("diego.billing", tenant, "user");
        var failures = new List<string>();
        var timings = new List<(int Size, long Preview, long Apply, long Undo)>();
        for (var m = 0; m < Sizes.Length; m++)
        {
            var size = Sizes[m];
            try
            {
                // The current gross, from a first preview (it also warms the session); then the measured preview of a cut by half: every
                // entry (12 to 60 minutes) halves to a whole number of increments, so every line is written and the target is met exactly.
                var (_, first, _) = await EditTotalAsync(diego, prebill, new { scope = "section", matterId = matters[m], target = 0m, preview = true }, null, ct);
                var gross = (decimal)first["grossBefore"]!;
                var target = decimal.Round(gross * 0.5m, 2);
                var (previewMs, preview, previewBytes) = await EditTotalAsync(diego, prebill, new { scope = "section", matterId = matters[m], target, preview = true }, null, ct);
                var (applyMs, applied, applyBytes) = await EditTotalAsync(diego, prebill,
                    new { scope = "section", matterId = matters[m], target, sectionVersions = preview["sectionVersions"], justification = "Teste de desempenho" }, Guid.NewGuid().ToString(), ct);
                var undo = Stopwatch.StartNew();
                using (var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/acts/{(string)applied["eventId"]!}/undo"))
                {
                    request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                    await diego.SendAsync(request, ct).OkAsync(ct);
                }

                undo.Stop();
                Report($"{size,5:N0} lines: preview {previewMs,6:N0} ms ({previewBytes / 1024.0:N0} KB), apply {applyMs,6:N0} ms ({applyBytes / 1024.0:N0} KB), "
                    + $"undo {undo.ElapsedMilliseconds,6:N0} ms; adjusted {(int)applied["adjusted"]!:N0}, gross {gross:N2} → {(decimal)applied["grossAfter"]!:N2}, "
                    + $"residue {(decimal)applied["residue"]!:N2}");
                timings.Add((size, previewMs, applyMs, undo.ElapsedMilliseconds));
                Assert.Equal((size, 0m), ((int)applied["adjusted"]!, (decimal)applied["residue"]!));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Report($"{size,5:N0} lines: FAILED, {e.GetType().Name}: {e.Message.Split('\n')[0]}");
                failures.Add($"{size}: {e.Message.Split('\n')[0]}");
            }
        }

        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var header = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == prebill, ct);
            var drift = await scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>()
                .WriteAsync(prebill, header.ArrangementId, LegalDesk.Modules.Billing.Domain.PrebillMathTerms.FromJson(header.MathTerms!), write: false, "perf", DateTimeOffset.UtcNow, ct);
            Assert.False(drift.Any);
        }

        Assert.Empty(failures);

        // §4's target for 500 lines, per database (coordinator decision 2026-12-05): PostgreSQL 1 s, Oracle 2 s on the shared runner until
        // the Oracle write path is sped up (follow-up issue); never raised without the owner. Each of preview, apply and undo; the best run
        // of each size is asserted, so one slow sample on a shared runner doesn't fail the job, a regression that slows every run does.
        // Larger sizes are reported only.
        var targetMs = database.Provider == DatabaseProvider.Oracle ? 2_000 : 1_000;
        foreach (var bySize in timings.Where(t => t.Size <= PrebillReviewEdits.MaxLines).GroupBy(t => t.Size))
        {
            Assert.True(bySize.Min(t => t.Preview) <= targetMs, $"{bySize.Key} lines: preview {bySize.Min(t => t.Preview)} ms, target {targetMs} ms");
            Assert.True(bySize.Min(t => t.Apply) <= targetMs, $"{bySize.Key} lines: apply {bySize.Min(t => t.Apply)} ms, target {targetMs} ms");
            Assert.True(bySize.Min(t => t.Undo) <= targetMs, $"{bySize.Key} lines: undo {bySize.Min(t => t.Undo)} ms, target {targetMs} ms");
        }
    }

    /// <summary>One <c>POST …/edit-total</c>: its wall time, its answer and the answer's size in bytes. Not 200 throws with the body.</summary>
    private static async Task<(long Ms, JsonObject Answer, long Bytes)> EditTotalAsync(HttpClient client, Guid prebill, object body, string? key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/edit-total") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());

        var watch = Stopwatch.StartNew();
        using var response = await client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        watch.Stop();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {text[..Math.Min(text.Length, 400)]}");
        }

        return (watch.ElapsedMilliseconds, JsonNode.Parse(text)!.AsObject(), text.Length);
    }

    /// <summary>The arrangement's Pre-bill for October 2026, through the batch jobs as the worker runs them.</summary>
    private static async Task<Guid> GenerateAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, HttpClient api, string tenant, string arrangement,
        CancellationToken ct)
    {
        var batch = (string)(await api.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" }, ct)
            .OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
        var runner = factory.Services.GetRequiredService<JobRunner>();
        for (var pass = 0; pass < 600; pass++)
        {
            await runner.StartDueAsync([tenant], ct);
            await runner.DrainAsync();
            if ((string)(await api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["state"]! == "Finished")
            {
                return Guid.Parse((string)(await api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}", ct))!["items"]![0]!["id"]!);
            }

            await Task.Delay(200, ct);
        }

        Assert.Fail($"Batch {batch} did not finish.");
        return default;
    }

    private static string Cpf(int n)
    {
        var digits = $"{n + 330:D3}{n + 440:D3}{n + 550:D3}".Select(c => c - '0').ToList();
        for (var round = 0; round < 2; round++)
        {
            var sum = digits.Select((d, i) => d * (digits.Count + 1 - i)).Sum();
            var check = sum * 10 % 11;
            digits.Add(check == 10 ? 0 : check);
        }

        return string.Concat(digits);
    }
}
