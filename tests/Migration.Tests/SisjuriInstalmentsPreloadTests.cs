using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// SISJURI's Fixed-fee Instalments and fixed-fee preferences (docs/specs/prebill-emission.md §6.1.1), on the synthetic rows of
/// 04-ssjr-instalments-synthetic.sql, with SISJURI as the back-office (LD_BACKOFFICE switched to S and restored). Runs when
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job), on PostgreSQL and Oracle.
/// </summary>
[Collection(nameof(LegacyMutations))] // changes the shared synthetic legacy database (or a static setting): runs alone
public sealed class SisjuriInstalmentsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Sisjuri_instalments_land_on_the_arrangement_billing_their_month_with_SISJURIs_status_never_billed_twice_and_stable_numbers()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'S' WHERE nome = 'LD_BACKOFFICE'", ct);
        try
        {
            // Readiness Scan: the 13 instalment rows read (the EXITO-flagged one is an instalment, OBJ:383), the Caso without a Matter a Problem.
            var scan = await PreloadRunner.RunAsync(services, "si_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
            var scanned = scan.For("fixed-fee-instalment");
            Assert.Equal((13L, 12L), (scanned.Read, scanned.Created));
            Assert.Equal(["instalment-without-matter:100/99/1"], scanned.Problems.Select(p => $"{p.Code}:{p.LegacyId}"));

            // Two rows per page, so pages and the next-number dictionary are crossed; then a re-run that changes nothing.
            BillingArrangementsPreload.SisjuriInstalmentsPerPage = 2;
            try
            {
                await PreloadRunner.RunAsync(services, "si_s", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            }
            finally
            {
                BillingArrangementsPreload.SisjuriInstalmentsPerPage = 500;
            }

            var second = await PreloadRunner.RunAsync(services, "si_s", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Equal((0L, 12L), (second.For("fixed-fee-instalment").Created, second.For("fixed-fee-instalment").Updated));

            await using (var tenant = services.CreateTenantScope("si_s"))
            {
                var billing = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
                var matters = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking().Where(m => m.LegacyId != null)
                    .ToDictionaryAsync(m => m.LegacyId!, m => m.Id, ct);
                var group = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ssjr.pasta" && a.LegacyId == "103/1", ct);
                var instalments = await billing.Instalments.AsNoTracking().Where(i => i.LegacySource == BillingArrangementsPreload.SisjuriInstalmentSource).ToListAsync(ct);
                Assert.Equal(12, instalments.Count);

                // The group's nine rows on its arrangement, numbered by due date across its three Casos; each status as SISJURI has it.
                Assert.Equal(
                    [
                        "1:103/3/2:Billed:", "2:103/3/1:WrittenOff:won:77", "3:103/2/1:Billed:", "4:103/1/3:Billed:1/4001; 1/4002", "5:103/1/1:Pending:",
                        "6:103/1/2:Pending:", "7:103/2/2:Pending:", "8:103/1/5:Billed:1/4004", "9:103/1/4:Billed:1/4005",
                    ],
                    instalments.Where(i => i.ArrangementId == group.Id).OrderBy(i => i.Number).Select(i => $"{i.Number}:{i.LegacyId}:{i.Status}:{i.LegacyInvoiceKey}"));
                var first = instalments.Single(i => i.LegacyId == "103/1/1");
                Assert.Equal((matters["m-12"], new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 10), 5000m, true, "BRL"),
                    (first.MatterId, first.ReferenceStart, first.ReferenceEnd, first.DueDate, first.BaseValue, first.Approved, first.Currency));
                Assert.Equal(matters["m-21"], instalments.Single(i => i.LegacyId == "103/3/1").MatterId);

                // Caso 1 of client 102 (m-7, its own arrangement in USD): cents, due date from the period, the Caso's other currency noted.
                var own = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
                var rounded = instalments.Single(i => i.LegacyId == "102/1/1");
                Assert.Equal((own.Id, 1234.57m, new DateOnly(2027, 2, 28), "USD"), (rounded.ArrangementId, rounded.BaseValue, rounded.DueDate, rounded.Currency));
                Assert.Equal([1, 2], instalments.Where(i => i.ArrangementId == own.Id).OrderBy(i => i.DueDate).Select(i => i.Number));

                var issues = (await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .Where(i => i.Entity == BillingDataIssues.Instalment && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct))
                    .Select(i => $"{i.Code}:{i.LegacyId}:{i.LegacyValue}").ToList();
                Assert.Contains("instalment-on-open-legacy-draft:103/1/2:1/812", issues);
                Assert.Contains("instalment-flagged-success:103/1/4:S", issues); // migrated as an instalment, flagged for the firm
                Assert.Contains("instalment-billed-without-invoice:103/2/1:", issues);
                Assert.Contains("instalment-situation-unknown:103/3/2:X", issues);
                Assert.Contains("instalment-value-rounded:102/1/1:1234.567", issues);
                Assert.Contains("instalment-due-date-repaired:102/1/1:", issues);
                Assert.Contains("instalment-currency-differs:102/1/1:MOEDACOND=BRL", issues);
                Assert.Contains("instalment-outside-coverage:102/1/2:2017-01", issues);
                Assert.Contains("instalment-corrected-not-positive:102/1/2:0", issues); // SISJURI never offers a value of 0 (OBJ:488)
                Assert.Contains("instalment-not-offered-in-legacy:102/1/1:TPCOBFIXO=N; ENC_HONOR=S", issues); // OBJ:457-462
                // As SISJURI's billing view sees the Casos (ATU:4156): a mother/child group's child is never offered (CONFERENCIA 'S'); m-4,
                // hourly itself, is a child of contract Caso 1, fixed in dollars, so its instalment is offered, in dollars (ATU:4215).
                Assert.Contains("instalment-not-offered-in-legacy:103/2/2:CONFERENCIA=S", issues);
                Assert.Contains("instalment-currency-differs:100/4/1:MOEDACOND=USD", issues);
                Assert.DoesNotContain(issues, i => i.StartsWith("instalment-not-offered-in-legacy:100/4/1", StringComparison.Ordinal));
                var m4 = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-4", ct);
                Assert.Equal((m4.Id, matters["m-4"]), instalments.Where(i => i.LegacyId == "100/4/1").Select(i => (i.ArrangementId, i.MatterId)).Single());
                Assert.DoesNotContain(issues, i => i.StartsWith("instalment-", StringComparison.Ordinal) && i.Contains(":103/1/1:", StringComparison.Ordinal));

                // SISJURI's preferences: the Tenant's settings, and the Clients' own lead days (client 999 exists only in SISJURI).
                var values = await tenant.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
                Assert.Equal((false, 10L, 30L), (values.Boolean(FixedFeeSettings.FixedFeeConsumesTime), values.Integer(FixedFeeSettings.InstalmentLeadDays),
                    values.Integer(FixedFeeSettings.InstalmentLeadDaysForeign)));
                Assert.True(values.Boolean(CapSettings.BillWhenCapExhausted)); // EMIPREFATLIMTOTALEXCEDIDO = S
                var clientIds = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.AsNoTracking().Where(c => c.LegacyId != null)
                    .ToDictionaryAsync(c => c.LegacyId!, c => c.Id, ct);
                // Per Client (CODIGO1), never per Client and Caso (CODIGO2: CAD_FN_PREFERENCIA passes none) nor for VINCTSFATFIXO (general only).
                var leadDays = await billing.ClientLeadDays.AsNoTracking().ToDictionaryAsync(d => d.ClientId, d => (d.LeadDays, d.LeadDaysForeign), ct);
                Assert.Equal(((int?)5, (int?)null), leadDays[clientIds["c-holding"]]);
                Assert.Equal(((int?)15, (int?)null), leadDays[clientIds["c-globex"]]);
                Assert.Equal(((int?)15, (int?)null), leadDays[clientIds["c-maria"]]);
                Assert.Equal(3, leadDays.Count);
            }

            // The Pre-bill Parity Run compares SISJURI's fixed units with the migrated instalments (prebill-emission.md §7.1): the
            // 60/40 emission of 103/1/3 with no pre-bill, 4004 at a corrected value and fixed pre-bill 7304 equal; 4003's Caso has no
            // Matter; open 7305 counted only.
            await using (var tenant = services.CreateTenantScope("si_s"))
            {
                var parity = tenant.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillParityUnits.AsNoTracking();
                var latest = await parity.MaxAsync(u => u.RunAt, ct);
                var units = await parity
                    .Where(u => u.RunAt == latest && (u.Number == 4001 || u.Number == 4003 || u.Number == 4004 || u.Number == 4005 || u.Number == 7304 || u.Number == 7305))
                    .OrderBy(u => u.Number).Select(u => new { u.UnitKey, u.Outcome, u.Reason, u.LegacyTotal, u.OurTotal }).ToListAsync(ct);
                Assert.Equal(
                    [
                        $"rcr.fatura:1/4001:{PrebillParityOutcome.Equal}:", $"rcr.fatura:1/4003:{PrebillParityOutcome.OutOfScope}:matter-not-migrated",
                        $"rcr.fatura:1/4004:{PrebillParityOutcome.Equal}:", $"rcr.fatura:1/4005:{PrebillParityOutcome.Equal}:",
                        $"rcr.pre_fatura:7304:{PrebillParityOutcome.Equal}:", $"rcr.pre_fatura:7305:{PrebillParityOutcome.OutOfScope}:fixed-open-prebill",
                    ],
                    units.Select(u => $"{u.UnitKey}:{u.Outcome}:{u.Reason}"));
                // 4004 billed 103/1/5 at its corrected 1100 (RCR.CONDICOESCASOSFATURA), which the migrated instalment bills too; 4005 the
                // EXITO-flagged 103/1/4, an ordinary instalment.
                Assert.Equal([(4500m, 4500m), (990m, 990m), (2700m, 2700m), (800m, 800m)], units.Where(u => u.Outcome == PrebillParityOutcome.Equal).Select(u => (u.LegacyTotal, u.OurTotal)));
            }

            Assert.Contains(second.For("fixed-fee-setting").Warnings, w => w.Code == "client-lead-days-not-migrated" && w.LegacyId == "999");
            // 106 names two LegalDesk 12 Clients (their numeric COD_CLIENTE): neither gets its lead days (leadDays.Count above stays 3).
            Assert.Contains(second.For("fixed-fee-setting").Warnings, w => w.Code == "client-code-ambiguous" && w.LegacyId == "106");

            // The delta: SISJURI canceled 103/1/3's invoice (back to N, no invoice, OBJ:777-782) and undid 103/3/1's write-off (ATU:7158-7160):
            // neither is on a Pre-bill of ours, so both are pending again. A pending row gone from SISJURI is kept, with a Data Issue for
            // the firm to decide.
            await LegacyAsync("UPDATE ssjr.fat_condvencimentos SET situacao = 'N', fatura = NULL, orgncodig = NULL WHERE cod_cliente = 103 AND pasta = 1 AND sequencia = 3", ct);
            await LegacyAsync("UPDATE ssjr.fat_condvencimentos SET situacao = 'N', woncodigo = NULL WHERE cod_cliente = 103 AND pasta = 3 AND sequencia = 1", ct);
            // (The test login may only update: the row "goes away" by taking another sequence, restored below.)
            await LegacyAsync("UPDATE ssjr.fat_condvencimentos SET sequencia = 91 WHERE cod_cliente = 103 AND pasta = 1 AND sequencia = 1", ct);
            // Meanwhile one of our Invoices billed 103/1/2, still pending in SISJURI (invoices.md §3.4.4): the delta never makes it pending
            // again, or the next generation would bill it twice.
            // (A Pre-bill row of its arrangement stands for ours: billed_prebill_id references prebill.)
            Guid ourPrebill;
            await using (var tenant = services.CreateTenantScope("si_s"))
            {
                var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
                var arrangement = await db.Instalments.AsNoTracking().Where(i => i.LegacyId == "103/1/2").Select(i => i.ArrangementId).SingleAsync(ct);
                var client = await db.Arrangements.AsNoTracking().Where(a => a.Id == arrangement).Select(a => a.ClientId).SingleAsync(ct);
                var prebill = Prebill.Generate(990_001, arrangement, client, null, new DateOnly(2027, 1, 31), "Fees", "BRL", null, null, "{}", "test", null, null, "test", DateTimeOffset.UtcNow);
                db.Prebills.Add(prebill);
                await db.SaveChangesAsync(ct);
                ourPrebill = prebill.Id;
                await db.Instalments.Where(i => i.LegacyId == "103/1/2")
                    .ExecuteUpdateAsync(u => u.SetProperty(i => i.Status, InstalmentStatus.Billed).SetProperty(i => i.BilledPrebillId, (Guid?)ourPrebill), ct);
            }

            var delta = await PreloadRunner.RunAsync(services, "si_s", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Equal(["instalment-removed-in-legacy:103/1/1"],
                delta.For("fixed-fee-instalment").Issues.Where(i => i.Code == "instalment-removed-in-legacy").Select(i => $"{i.Code}:{i.LegacyId}"));
            await using (var tenant = services.CreateTenantScope("si_s"))
            {
                var reverted = await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().Instalments.AsNoTracking()
                    .Where(i => i.LegacyId == "103/1/3" || i.LegacyId == "103/3/1").OrderBy(i => i.LegacyId).Select(i => new { i.LegacyId, i.Status, i.LegacyInvoiceKey, i.Number }).ToListAsync(ct);
                Assert.Equal(["103/1/3:Pending::4", "103/3/1:Pending::2"], reverted.Select(r => $"{r.LegacyId}:{r.Status}:{r.LegacyInvoiceKey}:{r.Number}"));
                var ours = await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().Instalments.AsNoTracking().SingleAsync(i => i.LegacyId == "103/1/2", ct);
                Assert.Equal((InstalmentStatus.Billed, (Guid?)ourPrebill), (ours.Status, ours.BilledPrebillId));
            }
        }
        finally
        {
            await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'L' WHERE nome = 'LD_BACKOFFICE'", ct);
            await LegacyAsync("UPDATE ssjr.fat_condvencimentos SET sequencia = 1 WHERE cod_cliente = 103 AND pasta = 1 AND sequencia = 91", ct);
            await LegacyAsync("UPDATE ssjr.fat_condvencimentos SET situacao = 'F', fatura = 4001, orgncodig = 1 WHERE cod_cliente = 103 AND pasta = 1 AND sequencia = 3", ct);
            await LegacyAsync("UPDATE ssjr.fat_condvencimentos SET situacao = 'W', woncodigo = 77 WHERE cod_cliente = 103 AND pasta = 3 AND sequencia = 1", ct);
        }
    }

    [Fact]
    public async Task Where_LegalDesk_12_was_the_back_office_SISJURIs_instalments_and_preferences_are_archived_only()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var report = await PreloadRunner.RunAsync(services, "si_l", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal(13L, report.For("fixed-fee-instalment").Totals["sisjuriInstalmentsNotApplied"]);
        await using var tenant = services.CreateTenantScope("si_l");
        var billing = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.False(await billing.Instalments.AnyAsync(i => i.LegacySource == BillingArrangementsPreload.SisjuriInstalmentSource, ct));
        Assert.False(await billing.ClientLeadDays.AnyAsync(ct));
        Assert.Equal(0L, (await tenant.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct)).Integer(FixedFeeSettings.InstalmentLeadDays));
    }

    /// <summary>One statement on the synthetic legacy database (restored by the caller).</summary>
    private async Task LegacyAsync(string sql, CancellationToken ct)
    {
        await using var connection = new Oracle.ManagedDataAccess.Client.OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
