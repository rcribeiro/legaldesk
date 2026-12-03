using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The SISJURI side of the arrangements Pre-load (docs/specs/billing-arrangements.md §8): groups of Casos, their Payors, invoice
/// copies, groupings of services and expenses and Matter discounts, on the synthetic RCR tables (02-rcr-arrangements-synthetic.sql).
/// Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
[Collection(nameof(LegacyMutations))] // changes the shared synthetic legacy database (or a static setting): runs alone
public sealed class SisjuriArrangementsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Sisjuri_groups_become_arrangements_with_the_mothers_settings_and_every_difference_is_a_Data_Issue()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // Readiness Scan: groups and findings from the legacy alone.
        var scan = await PreloadRunner.RunAsync(services, "sg_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        var scanned = scan.For("billing-group");
        Assert.Equal((7L, 1L, 1L, 1L, 1L, 1L), (scanned.Read, scanned.Totals.GetValueOrDefault("groupsToCreate"), scanned.Totals.GetValueOrDefault("casosAlone"),
            scanned.Totals.GetValueOrDefault("casosWithoutMatter"), scanned.Totals.GetValueOrDefault("casosWithAmbiguousMatter"), scanned.Totals.GetValueOrDefault("casosInLegacyRules")));
        Assert.Contains(scanned.Issues, i => i.Code == "arrangement-member-differs" && i.LegacyId == "103/2");

        // One Client per batch, so batches are crossed; then a re-run that finds everything by legacy key and moves nothing.
        BillingArrangementsPreload.CasosPerBatch = 1;
        try
        {
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        }
        finally
        {
            BillingArrangementsPreload.CasosPerBatch = 500;
        }

        async Task<Dictionary<Guid, int>> VersionsAsync()
        {
            await using var scope = services.CreateTenantScope("sg_preload");
            return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                .Where(a => a.LegacySource == "ssjr.pasta" || a.LegacySource == "ldesk.cad_caso").ToDictionaryAsync(a => a.Id, a => a.Version, ct);
        }

        var afterFirst = await VersionsAsync();
        var second = await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        // Two consecutive re-runs write nothing to the Matters' own and the groups' arrangements: the SISJURI Payors are Billing's once set,
        // so Legal's step no longer puts back the Matter's single legacy Payor (m-7's own arrangement has two SISJURI Payors, its LegalDesk 12 Matter one).
        var afterSecond = await VersionsAsync();
        Assert.Equal(afterFirst, afterSecond);
        await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal(afterSecond, await VersionsAsync());

        // m-7's SISJURI Payors can no longer be brought over (their addresses gone): the mark is cleared, and from the next run Legal's
        // step gives its own arrangement the Matter's single legacy Payor again (p-globex at 100%).
        await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET cod_endereco = cod_endereco + 80 WHERE cod_cliente = 102 AND pasta = 1", ct);
        try
        {
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using var scope = services.CreateTenantScope("sg_preload");
            var m7 = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                .SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
            var globex = await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Persons.AsNoTracking().Where(p => p.LegacyId == "p-globex").Select(p => p.Id).SingleAsync(ct);
            Assert.Equal((false, (globex, 100m)), (m7.PayorsSetByBillingPreload, (Assert.Single(m7.Payors).PersonId, m7.Payors[0].Share)));
        }
        finally
        {
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET cod_endereco = cod_endereco - 80 WHERE cod_cliente = 102 AND pasta = 1", ct);
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct); // back to the SISJURI Payors
        }
        var again = second.For("billing-group");
        Assert.Equal(0L, second.For("billing-cap").Created); // the balance is already there: no new Carry row
        Assert.Contains(second.For("billing-cap").Warnings, w => w.Code == "cap-consumed-rate-missing" && w.LegacyId == "1/5011");
        Assert.Contains(second.For("billing-cap").Warnings, w => w.Code == "invoice-cap-balance-orphaned" && w.LegacyId == "103/1");
        Assert.Equal((0L, 0L, 0L, 0L), (again.Created, again.Updated, again.Totals.GetValueOrDefault("coverageMoved"), again.Totals.GetValueOrDefault("coverageRemoved")));

        await using var tenant = services.CreateTenantScope("sg_preload");
        var legal = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var billing = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        var matters = await legal.Matters.AsNoTracking().Where(m => m.LegacyId != null).ToDictionaryAsync(m => m.LegacyId!, m => m.Id, ct);
        var persons = await legal.Persons.AsNoTracking().Where(p => p.LegacyId != null).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, ct);
        var feeTypes = await billing.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code, ct);

        // The group of Casos 1, 2 and 3 of client 103: one arrangement with the mother's settings, presented as one Matter under m-12.
        // Caso 3 (m-21) had Payors of its own in SISJURI: as a child it still rides the mother's arrangement (flagged below).
        var group = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacySource == "ssjr.pasta", ct);
        Assert.Equal("103/1", group.LegacyId);
        Assert.Equal(("MISTO", "BRL", InvoicePresentation.AsOneMatter, (Guid?)matters["m-12"], true),
            (feeTypes[group.FeeTypeId!.Value], group.Currency, group.Presentation, group.PresentedAsMatterId, group.Active));
        // Misto excess terms from the mother (billing-methods-m3.md §6): quarterly, the corrected base value as the allowance ('V').
        Assert.Equal(new ExcessTerms { FrequencyMonths = 3, AllowanceKind = AllowanceKind.Value, AllowanceValue = 31500.50m }, group.Excess);
        string Kinds(IEnumerable<BillingCoverage> coverage, string matter) =>
            string.Join(",", coverage.Where(c => c.MatterId == matters[matter]).Select(c => c.ItemKind.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal("Expenses,Fees,Services,SuccessFees", Kinds(group.Coverage, "m-12"));
        Assert.Equal("Fees,Services,SuccessFees", Kinds(group.Coverage, "m-20")); // DESPESAS = 3: its expenses are not covered
        Assert.False(await billing.Coverage.AnyAsync(c => c.MatterId == matters["m-20"] && c.ItemKind == ItemKind.Expenses, ct));
        // m-21: flat-fee services not billed (COBRARTABELADO = 2); its expenses point at a Caso that doesn't exist, so they go with its fees.
        Assert.Equal("Expenses,Fees,SuccessFees", Kinds(group.Coverage, "m-21"));
        Assert.Null(group.Coverage.Single(c => c.MatterId == matters["m-21"] && c.ItemKind == ItemKind.Fees).MatterDiscountPercent); // 150% refused

        // Each Caso's DESCPADRAO is its Matter discount, on its fees row.
        Assert.Equal(10m, group.Coverage.Single(c => c.MatterId == matters["m-12"] && c.ItemKind == ItemKind.Fees).MatterDiscountPercent);
        Assert.Equal(5m, group.Coverage.Single(c => c.MatterId == matters["m-20"] && c.ItemKind == ItemKind.Fees).MatterDiscountPercent);

        // Payors from the mother's multipayer rows; the copy to address 1 (p-holding's) is a non-primary Invoice Contact of the first Payor.
        Assert.Equal([(persons["p-acme"], 60m), (persons["p-holding"], 40m)], group.Payors.OrderByDescending(p => p.Share).Select(p => (p.PersonId, p.Share)));
        var first = group.Payors.Single(p => p.PersonId == persons["p-acme"]);
        Assert.Equal([(persons["p-acme"], true), (persons["p-holding"], false)], first.Contacts.OrderBy(c => c.SortOrder).Select(c => (c.PersonId, c.IsPrimary)));

        // The grouped Matters' own arrangements bill nothing any more and are deactivated; their Payors stay as Legal's step left them.
        var own = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).Where(a => a.LegacySource == "ldesk.cad_caso").ToDictionaryAsync(a => a.LegacyId!, ct);
        Assert.Equal((false, 0), (own["m-12"].Active, own["m-12"].Coverage.Count));
        Assert.Equal((false, 0), (own["m-20"].Active, own["m-20"].Coverage.Count));
        Assert.Equal((false, 0), (own["m-21"].Active, own["m-21"].Coverage.Count));

        // Billing Stopped from the mother (BA §4.4): ENC_DESP stops expenses and flat-fee services, fees still billed.
        Assert.Equal((null, "Cobrança encerrada no sistema anterior", "Cobrança encerrada no sistema anterior", true),
            (group.StoppedFeesReason, group.StoppedServicesReason, group.StoppedExpensesReason, group.StoppedFromPreload));

        // A Caso alone keeps its own arrangement, which takes its settings: m-7 hourly with a cap, in dollars.
        Assert.Equal(("HORA-LG", "USD"), (feeTypes[own["m-7"].FeeTypeId!.Value], own["m-7"].Currency));
        Assert.Equal(new CapTerms { Currency = "USD", OverallAmount = 50000m, OpeningConsumed = 45000m, InvoiceAmount = 10000m }, own["m-7"].Caps);
        // SISJURI's invoiced consumption (05-rcr-caps-synthetic.sql, billing-methods-m3.md §6.1), net of gross-up: 2.900,00 in dollars,
        // 1.000,00 BRL at its invoice's own rate 0,2, 100,00 EUR at the general table's reverse pair (1 / 0,5) the day before; the cancelled,
        // rate-less and not-counted invoices left out. Remaining 50.000 − 45.000 − 3.300 = 1.700,00.
        Assert.Equal((true, (decimal?)3300m, (decimal?)1700m), (own["m-7"].CapsFromPreload, own["m-7"].CapLegacyConsumed, own["m-7"].CapRemaining));
        // The per-invoice cap balance as SISJURI sums it: 500 + 10 (50 BRL at the previous day's 0,2, not the issue day's 0,5) + 30 (a standing write-off) − 100 used by a multi-payer
        // invoice; a cancellation without write-off, one whose write-off was cancelled and an invoice of a limit group add nothing.
        Assert.Equal(440m, own["m-7"].CarriedBalance);
        var carry = await billing.CapLedger.AsNoTracking().Where(e => e.ArrangementId == own["m-7"].Id && e.LegacySource == "ssjr.fat_saldolimite").ToListAsync(ct);
        Assert.Equal(("102/1", CapLedgerKind.Carry, 440m), (Assert.Single(carry).LegacyId, carry[0].Kind, carry[0].Amount));
        Assert.Equal([(persons["p-acme"], 50m), (persons["p-globex"], 50m)], own["m-7"].Payors.Select(p => (p.PersonId, p.Share)).OrderBy(p => p.PersonId == persons["p-acme"] ? 0 : 1));
        // m-4 is billed by a LegalDesk 12 rule, and Caso 1 of client 100 matches two Matters: SISJURI leaves them as they are.
        Assert.False(await billing.Coverage.AnyAsync(c => (c.MatterId == matters["m-4"] || c.MatterId == matters["m-1"]) && c.ArrangementId == group.Id, ct));

        // Data Issues on the Matters, with the legacy values: the group's on each member, a member's own on itself. The rules' sync
        // (which runs after) never resolves them.
        string[] sisjuri = ["arrangement-member-differs", "payor-repeated", "invoice-copy-not-migrated", "matter-discount-invalid", "payor-not-migrated", "payor-shares-not-100",
            "group-member-own-payors", "group-mother-not-migrated"];
        var issues = (await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "matter" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct))
            .Where(i => i.LegacyId is "m-12" or "m-20" or "m-21" or "m-7" && sisjuri.Contains(i.Code)).ToList();
        Assert.Equal(
            [
                "arrangement-member-differs:m-20:MOEDA=USD", "group-member-own-payors:m-21:103/2:33.333, 103/7:66.667", "invoice-copy-not-migrated:m-12:103/9",
                "invoice-copy-not-migrated:m-20:103/9", "invoice-copy-not-migrated:m-21:103/9", "matter-discount-invalid:m-21:150",
            ],
            issues.Select(i => $"{i.Code}:{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));

        // A Valor mínimo whose LIMHORADESC is out of range (150%) is never read as a plain minimum: no variant, and a Data Issue on each
        // member with the legacy value (billing-methods-m3.md §6). Restored afterwards.
        await LegacyAsync("UPDATE rcr.pasta SET excedentefixo = 'S', limhoradesc = 150 WHERE cod_cliente = 103 AND pasta = 1", ct);
        try
        {
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using var after = services.CreateTenantScope("sg_preload");
            var minimum = await after.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ssjr.pasta", ct);
            Assert.Equal(("MINIMO", (MinimumVariant?)null), (feeTypes[minimum.FeeTypeId!.Value], minimum.MinimumVariant));
            var invalid = await after.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .Where(i => i.Code == "method-terms-invalid" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct);
            Assert.Equal(["m-12:LIMHORADESC=150", "m-20:LIMHORADESC=150", "m-21:LIMHORADESC=150"],
                invalid.Select(i => $"{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));
        }
        finally
        {
            await LegacyAsync("UPDATE rcr.pasta SET excedentefixo = 'N', limhoradesc = 1 WHERE cod_cliente = 103 AND pasta = 1", ct);
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        }

        // The mother's fixed-fee terms with a correction (billing-methods-m3b.md §6.1): IGP-M monthly from 15/01/2025. The platform corrects
        // the amount itself, so the base and the Misto allowance are VALORBASE (30.000,00), not SISJURI's stored 31.500,50. SISJURI corrected
        // it to the latest reference end of 103/1's pending instalments (December 2026), whose months have no IGP-M value here: nothing to
        // compare, so no correction-stale-legacy (SisjuriFixedTermsTests checks the comparison). A monthly correction is under a year: Data
        // Issue on each member (DE answer 1a). A second run writes nothing. Then a correction by a table SISJURI doesn't name: none, with
        // correction-terms-incomplete, and the stored value billed again; a billing periodicity of 150 months and a 250-character
        // description: fixed-terms-invalid. Restored afterwards.
        await LegacyAsync("""
            UPDATE rcr.pasta SET percobfixo = 1, datarefini = DATE '2025-01-01', datareffim = DATE '2025-12-31', data_venc = DATE '2025-02-05',
              data_base = DATE '2025-01-15', dataatualizacao = DATE '2025-03-10', tipocorrecao = 'I', indiceconv = 'IGP-M', percorrecao = 1,
              descricaorelat = 'Honorário mensal fictício'
            WHERE cod_cliente = 103 AND pasta = 1
            """, ct);
        try
        {
            var corrected = await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.DoesNotContain(corrected.For("billing-group").Warnings, w => w.Code == "correction-stale-legacy");
            await using (var after = services.CreateTenantScope("sg_preload"))
            {
                var mixed = await after.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ssjr.pasta", ct);
                Assert.Equal(new FixedFeeTerms
                {
                    Currency = "BRL",
                    BaseValue = 30000m,
                    BaseDate = new DateOnly(2025, 1, 15),
                    PeriodicityMonths = 1,
                    ReferenceStart = new DateOnly(2025, 1, 1),
                    ReferenceEnd = new DateOnly(2025, 12, 31),
                    FirstDueDate = new DateOnly(2025, 2, 5),
                    Correction = FixedFeeCorrection.Index,
                    CorrectionIndex = "IGPM",
                    CorrectionPeriodicityMonths = 1,
                    Description = "Honorário mensal fictício",
                }, mixed.FixedFee);
                Assert.Equal(30000m, mixed.Excess.AllowanceValue);
                var under = await after.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .Where(i => i.Code == "correction-periodicity-under-a-year" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct);
                Assert.Equal(["m-12:PERCORRECAO=1", "m-20:PERCORRECAO=1", "m-21:PERCORRECAO=1"], under.Select(i => $"{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));
            }

            var beforeAgain = await VersionsAsync();
            var unchanged = (await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("billing-group");
            Assert.Equal((0L, 0L), (unchanged.Created, unchanged.Updated));
            Assert.Equal(beforeAgain, await VersionsAsync());

            await LegacyAsync("""
                UPDATE rcr.pasta SET tipocorrecao = 'T', tabelaconv = NULL, percobfixo = 150, descricaorelat = RPAD('Honorario ficticio ', 250, 'x')
                WHERE cod_cliente = 103 AND pasta = 1
                """, ct);
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using (var after = services.CreateTenantScope("sg_preload"))
            {
                var mixed = await after.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ssjr.pasta", ct);
                Assert.Equal((FixedFeeCorrection.None, 31500.50m, 31500.50m), (mixed.FixedCorrection, mixed.FixedBaseValue, mixed.Excess.AllowanceValue));
                var incomplete = await after.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .Where(i => i.Code == "correction-terms-incomplete" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct);
                Assert.Equal(["m-12:TIPOCORRECAO=T; TABELACONV=", "m-20:TIPOCORRECAO=T; TABELACONV=", "m-21:TIPOCORRECAO=T; TABELACONV="],
                    incomplete.Select(i => $"{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));
                var invalid = await after.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .Where(i => i.Code == "fixed-terms-invalid" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct);
                Assert.Equal(["m-12", "m-20", "m-21"], invalid.Select(i => i.LegacyId).Order(StringComparer.Ordinal));
                Assert.All(invalid, i => Assert.Equal("PERCOBFIXO=150; DESCRICAORELAT: 250 caracteres", i.LegacyValue));
                Assert.Equal((null, 200), (mixed.FixedFee!.PeriodicityMonths, mixed.FixedFee.Description!.Length));
            }
        }
        finally
        {
            await LegacyAsync("""
                UPDATE rcr.pasta SET percobfixo = NULL, datarefini = NULL, datareffim = NULL, data_venc = NULL, data_base = NULL, dataatualizacao = NULL,
                  tipocorrecao = 'N', indiceconv = NULL, tabelaconv = NULL, percorrecao = NULL, descricaorelat = NULL
                WHERE cod_cliente = 103 AND pasta = 1
                """, ct);
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        }

        // A Caso with only a per-invoice cap (VALORLIMITEFAT, no VALORLIMITEHORA) is "Hora – limite por fatura" (HORA-LF), its balance kept
        // (billing-methods-m3.md §8 step 5). Restored afterwards.
        await LegacyAsync("UPDATE rcr.pasta SET valorlimitehora = NULL WHERE cod_cliente = 102 AND pasta = 1", ct);
        try
        {
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using var after = services.CreateTenantScope("sg_preload");
            var m7 = await after.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                .SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
            Assert.Equal(("HORA-LF", new CapTerms { Currency = "USD", InvoiceAmount = 10000m }, false, 440m),
                (feeTypes[m7.FeeTypeId!.Value], m7.Caps, m7.CapsFromPreload, m7.CarriedBalance));
        }
        finally
        {
            await LegacyAsync("UPDATE rcr.pasta SET valorlimitehora = 50000 WHERE cod_cliente = 102 AND pasta = 1", ct);
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        }
    }

    [Fact]
    public async Task In_a_SISJURI_install_the_LegalDesk_12_rules_are_archived_only_and_each_of_their_Matters_gets_a_Data_Issue()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // First as if LegalDesk 12 were the back-office (L): its rules take coverage on this Tenant.
        await PreloadRunner.RunAsync(services, "sg_s", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'S' WHERE nome = 'LD_BACKOFFICE'", ct);
        try
        {
            // Readiness Scan: the rules counted per back-office value, none applied; the SISJURI groups take every Matter.
            var scan = await PreloadRunner.RunAsync(services, "sg_s_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
            Assert.Equal((4L, 4L), (scan.For("billing-arrangement").Totals["rules:LD_BACKOFFICE=S"], scan.For("billing-arrangement").Totals["rulesNotApplied"]));
            Assert.False(scan.For("billing-group").Totals.ContainsKey("casosInLegacyRules"));

            // Then the same Tenant with SISJURI as the back-office: every rule arrangement is deactivated and holds no coverage (its
            // pending instalments stay, never billed by an inactive arrangement); every Matter is billed by active arrangements, no overlap.
            await PreloadRunner.RunAsync(services, "sg_s", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using var tenant = services.CreateTenantScope("sg_s");
            var billing = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
            var rules = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).Where(a => a.LegacySource == "ldesk.cad_regra_faturamento").ToListAsync(ct);
            Assert.Equal(4, rules.Count);
            Assert.All(rules, r => Assert.Equal((false, 0), (r.Active, r.Coverage.Count)));
            var coverage = await billing.Coverage.AsNoTracking().Join(billing.Arrangements, c => c.ArrangementId, a => a.Id, (c, a) => new { c.MatterId, c.ItemKind, c.ToMonth, a.Active })
                .ToListAsync(ct);
            Assert.All(coverage, c => Assert.True(c.Active));
            Assert.All(coverage.Where(c => c.ToMonth == null).GroupBy(c => (c.MatterId, c.ItemKind)), g => Assert.Single(g));

            // Each Matter of an active rule (newest rule first); m-2's rule is inactive. No rule issue of the LegalDesk 12 path is raised.
            var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .Where(i => i.Entity == "matter" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct);
            Assert.Equal(["m-1:r-consult", "m-4:r-recente; r-consult", "m-6:r-maria", "m-9:r-maria"],
                issues.Where(i => i.Code == "legacy-rule-not-applied").Select(i => $"{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));
            Assert.DoesNotContain(issues, i => i.Code is "coverage-conflict" or "arrangement-created");

            // m-4 (Caso 4 of client 100) is billed by its own arrangement with the SISJURI Caso's settings, all four kinds.
            var m4 = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking().SingleAsync(m => m.LegacyId == "m-4", ct);
            var own = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-4", ct);
            Assert.Equal(("Expenses,Fees,Services,SuccessFees", true), (string.Join(",", own.Coverage.Where(c => c.MatterId == m4.Id).Select(c => c.ItemKind.ToString()).Order(StringComparer.Ordinal)), own.Active));
        }
        finally
        {
            await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'L' WHERE nome = 'LD_BACKOFFICE'", ct);
        }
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
