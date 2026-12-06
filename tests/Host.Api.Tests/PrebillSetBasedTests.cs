using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Set-based emission gives exactly what item-by-item emission gives (docs/specs/prebill-review.md §4 "How it is tested"): the same
/// Pre-bills generated twice, once through the Item Stage and once entry by entry (after cancelling the first), have the same lines
/// (kind, entry, Matter and position, day, value, minutes, rate, currency, Categories, fingerprint, states), sections, discount lines,
/// Payor totals, rounding groups, totals and Minimum Periods. Vectors: an hourly arrangement over two Matters split by month (a Matter
/// discount that changes in October) with a percentage and a fixed discount and two Payors (one with its own discount), and a Valor
/// mínimo arrangement whose September is topped up. Synthetic data: table PAD (BRL), CF (SR, 400,00/h), Matters M1, M2, M3.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillSetBasedTests(DatabaseFixture database)
{
    [Fact(Timeout = 240_000)]
    public async Task Set_based_emission_gives_exactly_the_item_by_item_lines_and_amounts()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pe_setbased";
        var options = new EmissionOptions();
        await using var baseFactory = new ApiFactory(database);
        await using var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(TestJob.Options);
            services.AddSingleton(options);
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(api, ct); // required before a Pre-bill Batch (ADR-0060 §3)
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        async Task<string> Id(Task<HttpResponseMessage> call) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct));
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct));
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        var cf = await Id(api.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carlos Fictício", taxId = "11144477735" }, ct)),
            initials = "CF",
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = sr, partner = false, dailyHours = 8m },
        }, ct));
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct));
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05" }, ct));
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct));
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Tributário Fictício", openedOn = "2026-01-05" }, ct));
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct));
        var holding = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "45.997.418/0001-53" }, ct));

        // A: M1 and M2, hourly; standard 10% and a fixed 50,00; Payors 70/30, the holding with its own 15%; M1's own discount 10% in
        // September and 5% from October, so the Pre-bill is split by month.
        var a = await api.OwnArrangementAsync(m1, ct);
        var aId = (string)a["id"]!;
        await api.PostAsJsonAsync($"/api/matters/{m2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = aId, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct).OkAsync(ct);
        a = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{aId}", ct))!;
        var owner = (string)a["payors"]![0]!["personId"]!;
        a = await api.PutAsJsonAsync($"/api/billing-arrangements/{aId}", new
        {
            version = (int)a["version"]!,
            name = (string)a["name"]!,
            feeTypeId = (string?)a["feeType"]?["id"],
            currency = "BRL",
            invoiceLanguage = (string)a["invoiceLanguage"]!,
            payors = new object[] { new { personId = owner, share = 70m }, new { personId = holding, share = 30m, overrides = new { discount = 15m } } },
            discounts = new object[] { new { label = "Desconto contratual", kind = "Percentage", value = 10m }, new { label = "Desconto fixo", kind = "FixedAmount", value = 50m } },
        }, ct).OkAsync(ct);
        var rows = a["coverage"]!.AsArray().SelectMany(c => (string)c!["itemKind"]! == "Fees" && (string)c["matterId"]! == m1
            ? new object[]
            {
                new { matterId = m1, itemKind = "Fees", fromMonth = (string)c["fromMonth"]!, toMonth = (string?)"2026-09-01", matterDiscountPercent = (decimal?)10m },
                new { matterId = m1, itemKind = "Fees", fromMonth = "2026-10-01", toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)5m },
            }
            : [new { matterId = (string)c!["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]!, toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)null }]).ToList();
        await api.PutAsJsonAsync($"/api/billing-arrangements/{aId}/coverage", new { version = (int)a["version"]!, coverage = rows }, ct).OkAsync(ct);

        // B: M3 on MINIMO, 1.000,00 a month from September (plain), 10% discount.
        var b = await api.OwnArrangementAsync(m3, ct);
        var bId = (string)b["id"]!;
        var minimo = (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        await api.PutAsJsonAsync($"/api/billing-arrangements/{bId}", new
        {
            version = (int)b["version"]!,
            name = (string)b["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)b["invoiceLanguage"]!,
            payors = b["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "None" },
            discounts = new[] { new { label = "Desconto contratual", kind = "Percentage", value = 10m } },
        }, ct).OkAsync(ct);

        // Odd minutes, so the groups round (raw values), spread over both months; November stays Unbilled.
        var entries = new List<(string Matter, string Day, int Minutes)>();
        for (var i = 0; i < 24; i++)
        {
            entries.Add((i % 3 == 0 ? m2 : m1, $"2026-{9 + (i % 2):00}-{1 + (i % 28):00}", 7 + (i * 11 % 53)));
        }

        entries.AddRange([(m3, "2026-09-02", 37), (m3, "2026-09-10", 41), (m3, "2026-10-05", 125), (m3, "2026-10-06", 119), (m3, "2026-11-03", 60)]);
        foreach (var (matter, day, minutes) in entries)
        {
            await api.PostAsJsonAsync("/api/time-entries",
                new { professionalId = cf, matterId = matter, activityTypeId = activity, workedOn = day, minutes, narrative = "Pesquisa fictícia", billable = true }, ct)
                .OkAsync(ct, HttpStatusCode.Created);
        }

        async Task BatchAsync()
        {
            var batch = (string)(await api.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { aId, bId }, feesTo = "2026-10-31" }, ct)
                .OkAsync(ct, HttpStatusCode.Accepted))["id"]!;

            // The batch and its units run by their handlers directly, so a unit's exception fails the test with its message (the queue
            // would retry it and record only a code); then the queue finds them done.
            async Task RunAsync(string kind, string subject)
            {
                await using var scope = factory.Services.CreateTenantScope(tenant);
                var handler = scope.ServiceProvider.GetServices<LegalDesk.Platform.Jobs.Contracts.IJobHandler>().Single(h => h.Kind == kind);
                await handler.RunAsync(new LegalDesk.Platform.Jobs.Contracts.JobRun(Guid.NewGuid(), Guid.Parse(subject), 1, "ana.admin"), ct);
            }

            await RunAsync("prebill-batch", batch);
            foreach (var unit in (await api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}/units", ct))!["items"]!.AsArray())
            {
                await RunAsync("prebill-unit", (string)unit!["id"]!);
            }

            var runner = factory.Services.GetRequiredService<JobRunner>();
            for (var pass = 0; pass < 50; pass++)
            {
                await runner.StartDueAsync([tenant], ct);
                await runner.DrainAsync();
                if ((string)(await api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["state"]! == "Finished")
                {
                    return;
                }

                await Task.Delay(100, ct);
            }

            Assert.Fail($"Batch {batch} did not finish.");
        }

        async Task<List<string>> ReadAsync()
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var open = await db.Prebills.AsNoTracking().Where(p => p.State == PrebillState.InReview).OrderBy(p => p.ArrangementId).ToListAsync(ct);
            Assert.Equal(2, open.Count);
            var read = new List<string>();
            foreach (var p in open)
            {
                read.Add($"prebill {p.ArrangementId} {p.FeesGross} {p.Discounts} {p.FeesNet} {p.LineCount} {p.Minutes} {p.MatterCount} {p.MathTerms is not null}");
                read.AddRange((await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == p.Id).ToListAsync(ct))
                    .Select(l => $"line {l.Kind} {l.SourceId} {l.MatterId} {l.MatterPosition} {l.Day} {l.Value} {l.Minutes} {l.Rate} {l.RateCurrency} {l.CategoryId} {l.InvoiceCategoryId} {l.Factor} {l.Fingerprint} {l.ReviewState} {l.Instalment} {l.WorkedMinutes} {l.WorkedById} {l.ActivityTypeId} {l.ProductiveMinutes}")
                    .Order(StringComparer.Ordinal));
                read.AddRange((await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == p.Id).ToListAsync(ct))
                    .Select(s => $"section {s.MatterId} {s.Position} {s.FeesGross} {s.Discounts} {s.FeesNet} {s.Lines} {s.Minutes}").Order(StringComparer.Ordinal));
                read.AddRange((await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == p.Id).ToListAsync(ct))
                    .Select(d => $"discount {d.MatterId} {d.PayorId} {d.Source} {d.SourceId} {d.Label} {d.Percent} {d.Base} {d.Amount} {d.Position} {d.Month}").Order(StringComparer.Ordinal));
                read.AddRange((await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == p.Id).ToListAsync(ct))
                    .Select(t => $"payor {t.PayorId} {t.PayorPosition} {t.Gross} {t.Discounts} {t.Net}").Order(StringComparer.Ordinal));
                read.AddRange((await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == p.Id).ToListAsync(ct))
                    .Select(g => $"group {g.GroupKey} {g.MatterPosition} {g.Lines} {g.Minutes} {g.ValueSum} {g.Amount}").Order(StringComparer.Ordinal));
                read.AddRange((await db.BillingPeriods.AsNoTracking().Where(x => x.PrebillId == p.Id).ToListAsync(ct))
                    .Select(x => $"period {x.Id} {x.FromMonth} {x.State} {x.BilledAmount}").Order(StringComparer.Ordinal));
            }

            return read;
        }

        await BatchAsync();
        var setBased = await ReadAsync();
        Assert.Contains(setBased, l => l.StartsWith("line MinimumAdjustment", StringComparison.Ordinal));
        Assert.Contains(setBased, l => l.StartsWith("discount", StringComparison.Ordinal) && l.Contains(" payor ", StringComparison.Ordinal));
        Assert.Equal(28, setBased.Count(l => l.StartsWith("line Time", StringComparison.Ordinal)));

        // Cancel both (the entries go back, the periods open again) and generate them entry by entry.
        foreach (var arrangement in new[] { aId, bId })
        {
            var row = (await api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}", ct))!["items"]![0]!;
            await api.PostAsJsonAsync($"/api/prebills/{row["id"]}/cancel", new { version = (int)row["version"]!, reason = "Comparar" }, ct).OkAsync(ct);
        }

        options.ItemByItem = true;
        await BatchAsync();
        var itemByItem = await ReadAsync();
        Assert.Equal(itemByItem, setBased);
    }
}
