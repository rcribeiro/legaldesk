using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-bill Parity Run on the synthetic SISJURI pre-bills and invoices (infra/legacy-oracle/init/03-rcr-prebills-synthetic.sql;
/// docs/specs/prebill-emission.md §7.1): one unit per outcome, Matter and Payor amounts kept, and a re-run that keeps two runs.
/// Runs when LEGALDESK_TEST_LEGACY=1.
/// </summary>
[Collection(nameof(LegacyMutations))] // its fixed units depend on LD_BACKOFFICE, which the SISJURI tests switch: never alongside them
public sealed class PrebillParityPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Parity_Run_classifies_every_open_and_invoiced_legacy_prebill()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var report = await PreloadRunner.RunAsync(services, "prebill_parity", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var parity = report.For("prebill-parity");
        Assert.Equal(23L, parity.Read); // 14 open (7299 is closed and not invoiced), 5 invoiced (9006 is canceled) and 4 fixed invoice groups

        await using (var scope = services.CreateTenantScope("prebill_parity"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var units = await db.PrebillParityUnits.AsNoTracking().ToDictionaryAsync(u => u.Number, ct);
            Assert.Equal<IDictionary<long, string>>(
                new Dictionary<long, string>
                {
                    [7001] = PrebillParityOutcome.ReviewEditNotSynced,
                    [7201] = PrebillParityOutcome.Equal,
                    [7202] = PrebillParityOutcome.PayorCent,
                    [7203] = PrebillParityOutcome.ValuationExplained,
                    [7205] = PrebillParityOutcome.ItemMissing,
                    [7206] = PrebillParityOutcome.OutOfScope,
                    [7207] = PrebillParityOutcome.GroupDiffers,
                    [7208] = PrebillParityOutcome.TermsChanged,
                    [7209] = PrebillParityOutcome.ValuationFlagged,
                    [7210] = PrebillParityOutcome.Differs,
                    [7211] = PrebillParityOutcome.Equal, // per-invoice cap cut 50,00 (05-rcr-caps-synthetic.sql), replayed with the cap it implies
                    [7212] = PrebillParityOutcome.OutOfScope, // no entries: only the independent cap check below
                    [7213] = PrebillParityOutcome.OutOfScope,
                    [7301] = PrebillParityOutcome.Equal,
                    [7302] = PrebillParityOutcome.PayorCent,
                    [7303] = PrebillParityOutcome.LegacyValueTyped,
                    // In dollars, its entry valued in reais: replayed at the rate its invoice froze (08-rcr-parity-conversion-synthetic.sql).
                    [7306] = PrebillParityOutcome.Equal,
                    // Fixed units (04-ssjr-instalments-synthetic.sql): LegalDesk 12 is this copy's back-office, so SISJURI's instalments are
                    // archived only and every fixed unit's instalment is missing; SisjuriInstalmentsPreloadTests compares them migrated.
                    [7304] = PrebillParityOutcome.ItemMissing,
                    [4001] = PrebillParityOutcome.ItemMissing,
                    [4003] = PrebillParityOutcome.OutOfScope, // its Caso has no Matter
                    [4004] = PrebillParityOutcome.ItemMissing,
                    [4005] = PrebillParityOutcome.ItemMissing, // the EXITO-flagged instalment's invoice
                    [7305] = PrebillParityOutcome.OutOfScope,
                },
                units.ToDictionary(u => u.Key, u => u.Value.Outcome),
                new OutcomesByNumber());
            Assert.Equal(("flat-fee-services", "fixed-open-prebill", "matter-not-migrated"), (units[7206].Reason, units[7305].Reason, units[4003].Reason));
            Assert.Equal("rcr.fatura:1/4001", units[4001].UnitKey); // a fixed emission with no pre-bill: its Payor invoices 4001 and 4002
            Assert.Equal((ParityUnitKind.Invoiced, ParityUnitKind.Open), (units[7301].Kind, units[7201].Kind));

            // Matter and Payor amounts side by side; an open pre-bill's Payors are SISJURI's formula, predicted.
            var payors = await db.PrebillParityAmounts.AsNoTracking().Where(a => a.UnitId == units[7202].Id && a.Level == ParityLevel.Payor).OrderBy(a => a.LegacyKey).ToListAsync(ct);
            Assert.Equal([118.13m, 118.13m], payors.Select(p => p.LegacyGross));
            Assert.Equal(236.25m, payors.Sum(p => p.OurGross));
            Assert.All(payors, p => Assert.True(p.Predicted));
            var capped = await db.PrebillParityAmounts.AsNoTracking().SingleAsync(a => a.UnitId == units[7211].Id && a.Level == ParityLevel.Matter, ct);
            Assert.Equal((400m, 400m), (capped.LegacyGross, capped.OurGross));
            var invoiced = await db.PrebillParityAmounts.AsNoTracking().Where(a => a.UnitId == units[7301].Id).ToListAsync(ct);
            Assert.Equal((450m, 450m), (invoiced.Single(a => a.Level == ParityLevel.Matter).LegacyGross, invoiced.Single(a => a.Level == ParityLevel.Matter).OurGross));
            Assert.All(invoiced.Where(a => a.Level == ParityLevel.Payor), p => Assert.False(p.Predicted));

            // The lines that differ carry the valuation Parity Run's outcome, or say the item wasn't migrated.
            var lines = await db.PrebillParityLines.AsNoTracking().Where(l => l.UnitId == units[7203].Id || l.UnitId == units[7205].Id)
                .OrderBy(l => l.LegacyId).Select(l => new { l.LegacyId, l.Outcome }).ToListAsync(ct);
            Assert.Equal(
                [("100001", "valuation-legacy-zero"), ("100004", "valuation-rounding"), ("199999", PrebillParityOutcome.ItemMissing)],
                lines.Select(l => (l.LegacyId, l.Outcome)));

            // The checks: the Caso's 10% isn't on its migrated arrangement until the SISJURI arrangement mapping lands.
            Assert.All(units.Values.Where(u => u.Outcome != PrebillParityOutcome.OutOfScope), u => Assert.NotNull(u.TermsDiffer));
        }

        // The invoice's frozen rate against the migrated rates (billing-methods-m3b.md §6.3): none migrated for that day.
        Assert.Equal((1L, 0L), (parity.Totals.GetValueOrDefault("check:rate-not-migrated"), parity.Totals.GetValueOrDefault("check:rate-typed-on-invoice")));
        Assert.False(parity.Totals.ContainsKey("out-of-scope:conversion"));

        // The report: codes and legacy keys only; explained outcomes are warnings, the rest Issues.
        Assert.Contains("prebill-payor-cent:rcr.pre_fatura:7202", parity.Warnings.Select(w => $"{w.Code}:{w.LegacyId}"));
        Assert.Contains("prebill-item-missing:rcr.pre_fatura:7205", parity.Issues.Select(i => $"{i.Code}:{i.LegacyId}"));

        // The independent cap check (billing-methods-m3.md §6): m-7's state rebuilt as of 2025-09-01 from SISJURI's terms and invoices.
        // 7212 cut as the platform's rule cuts; 7213 is a cap group's multi-payer pre-bill, where SISJURI drew nothing (OBJ:12888).
        Assert.Equal((1L, 1L), (parity.Totals["cap-check:same"], parity.Totals["cap-check:invoice-cap-multipayer-draw"]));
        Assert.Contains("invoice-cap-multipayer-draw:rcr.pre_fatura:7213", parity.Warnings.Select(w => $"{w.Code}:{w.LegacyId}"));
        Assert.DoesNotContain(parity.Issues, i => i.Code == "prebill-cap-rule-differs");

        // The last two runs are kept: a second run keeps both, a third deletes the first, once it is complete.
        Guid first;
        await using (var scope = services.CreateTenantScope("prebill_parity"))
        {
            first = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillParityUnits.Select(u => u.RunId).FirstAsync(ct);
        }

        await PreloadRunner.RunAsync(services, "prebill_parity", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await using (var scope = services.CreateTenantScope("prebill_parity"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal(2, await db.PrebillParityUnits.Select(u => u.RunId).Distinct().CountAsync(ct));
        }

        await PreloadRunner.RunAsync(services, "prebill_parity", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await using (var scope = services.CreateTenantScope("prebill_parity"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal(2, await db.PrebillParityUnits.Select(u => u.RunId).Distinct().CountAsync(ct));
            Assert.False(await db.PrebillParityUnits.AnyAsync(u => u.RunId == first, ct));
            Assert.False(await db.PrebillParityAmounts.AnyAsync(a => a.RunId == first, ct));
        }
    }
}

/// <summary>Compares the outcomes per pre-bill and, on failure, lists every one (the default message cuts dictionaries short).</summary>
internal sealed class OutcomesByNumber : IEqualityComparer<IDictionary<long, string>>
{
    public bool Equals(IDictionary<long, string>? x, IDictionary<long, string>? y)
    {
        if (Text(x) != Text(y))
        {
            throw new Xunit.Sdk.XunitException($"Expected {Text(x)}\nActual   {Text(y)}");
        }

        return true;
    }

    public int GetHashCode(IDictionary<long, string> obj) => 0;

    private static string Text(IDictionary<long, string>? d) => d is null ? "" : string.Join(", ", d.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"));
}

