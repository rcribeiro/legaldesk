using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of Billing Arrangements from LegalDesk 12's billing rules and of the legacy pre-bills (docs/specs/billing-arrangements.md
/// §8, docs/specs/prebill-emission.md §6), on the synthetic legacy database. Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// <para>
/// It changes rows of the shared synthetic legacy database (and puts them back), so it runs alone, never while another Pre-load test
/// reads that database (<see cref="LegacyMutations"/>).
/// </para>
/// </summary>
[Collection(nameof(LegacyMutations))]
public sealed class BillingArrangementsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Rules_become_arrangements_with_their_Matters_and_Payors_conflicts_are_Data_Issues_and_open_draft_invoices_block()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // Readiness Scan: rules, conflicts and open pre-bills counted; the Draft Invoice sent and not invoiced blocks the Cutover.
        var scan = await PreloadRunner.RunAsync(services, "ba_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        AssertScan(scan);
        Assert.Equal(6L, scan.For("fixed-fee-instalment").Created); // the Readiness Scan counts the instalments it would bring

        var first = await PreloadRunner.RunAsync(services, "ba_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal((4L, 4L, 0L), (first.For("billing-arrangement").Read, first.For("billing-arrangement").Created, first.For("billing-arrangement").Updated));
        AssertScan(first);
        var second = await PreloadRunner.RunAsync(services, "ba_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal((0L, 4L), (second.For("billing-arrangement").Created, second.For("billing-arrangement").Updated)); // matched by legacy key

        await using var tenant = services.CreateTenantScope("ba_preload");
        var billing = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        var matters = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking()
            .Where(m => m.LegacyId != null).ToDictionaryAsync(m => m.LegacyId!, m => m.Id, ct);
        var rules = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).Where(a => a.LegacySource == "ldesk.cad_regra_faturamento")
            .ToDictionaryAsync(a => a.LegacyId!, ct);
        Assert.Equal(["r-consult", "r-inativa", "r-maria", "r-recente"], rules.Keys.Order(StringComparer.Ordinal));
        // An inactive rule is migrated inactive and takes no coverage: m-2 keeps its own arrangement.
        Assert.Equal((false, 0), (rules["r-inativa"].Active, rules["r-inativa"].Coverage.Count));

        // Per Item Kind: r-consult bills m-1's fees, success fees and services (COBRAR_TABELADO), not its expenses; m-4's fees and
        // success fees went to the newer r-recente, its services stay with r-consult (the only rule that bills them).
        string Kinds(string rule, string matter) => string.Join(",", rules[rule].Coverage.Where(c => c.MatterId == matters[matter]).Select(c => c.ItemKind.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal("Fees,Services,SuccessFees", Kinds("r-consult", "m-1"));
        Assert.Equal("Services", Kinds("r-consult", "m-4"));
        Assert.Equal("Fees,SuccessFees", Kinds("r-recente", "m-4"));
        Assert.Equal("Expenses,Fees,SuccessFees", Kinds("r-maria", "m-6"));
        Assert.Equal("Expenses,Fees,SuccessFees", Kinds("r-maria", "m-9"));

        // Payors from _PAGADOR in cents: thirds adding up to 100 keep doing so, the cent to the largest (the first on ties). The
        // Client at 100% when no legacy Payor could be migrated. The Fee Type from the legacy code (003 → fixed).
        Assert.Equal([33.34m, 33.33m, 33.33m], rules["r-maria"].Payors.Select(p => p.Share).OrderByDescending(s => s));
        Assert.Equal(100m, rules["r-maria"].Payors.Sum(p => p.Share));
        Assert.Equal([50m, 40m], rules["r-recente"].Payors.Select(p => p.Share).OrderByDescending(s => s)); // kept: not ready until fixed
        Assert.Equal(100m, Assert.Single(rules["r-consult"].Payors).Share);
        // r-consult's fee billing was stopped in the BackOffice (ENCERRAMENTO_COBRANCA_HON, BA §4.4); the others bill.
        Assert.Equal(("Cobrança encerrada no sistema anterior", true), (rules["r-consult"].StoppedFeesReason, rules["r-consult"].StoppedFromPreload));
        Assert.Null(rules["r-recente"].StoppedFeesReason);

        // The Payors' suggested values (DESCONTO_PADRAO, ID_MOEDA, ID_IDIOMA*) were never applied by LegalDesk 12: no Payor migrates
        // with an override (billing stays as it was); the ones that would have mattered are informational Data Issues below.
        var holdingPerson = (await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.AsNoTracking().SingleAsync(c => c.LegacyId == "c-holding", ct)).PersonId;
        var withOwn = rules["r-maria"].Payors.Single(p => p.PersonId == holdingPerson);
        Assert.False(withOwn.HasOverrides);
        Assert.All(rules["r-maria"].Payors, p => Assert.False(p.HasOverrides));
        var fixedType = await billing.FeeTypes.AsNoTracking().SingleAsync(t => t.Code == "FIXO", ct);
        Assert.Equal(fixedType.Id, rules["r-recente"].FeeTypeId);

        // A Matter's own arrangement keeps its own legacy Payor: the rule's Payors are the rule arrangement's only.
        var m9Own = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-9", ct);
        Assert.True(m9Own.Payors.Count == 1, $"m-9 own {m9Own.Id} ({m9Own.Code}) has {m9Own.Payors.Count} payors; r-maria is {rules["r-maria"].Id} ({rules["r-maria"].Code})");

        // r-recente's instalments: numbered per arrangement in legacy order, on the first Matter whose fees it won (m-4), billed when they
        // have a pre-bill (LegalDesk 12's rule) read by the shared open/closed definition; a re-run kept their numbers.
        var instalments = await billing.Instalments.AsNoTracking().Where(i => i.ArrangementId == rules["r-recente"].Id).OrderBy(i => i.Number).ToListAsync(ct);
        Assert.Equal(
            [
                (1, "rpar-1", InstalmentStatus.Billed, (string?)"pf-2", 5000m, new DateOnly(2026, 10, 5)),
                (2, "rpar-2", InstalmentStatus.Pending, null, 5000m, new DateOnly(2026, 11, 5)),
                (3, "rpar-3", InstalmentStatus.Billed, "pf-2", 5000m, new DateOnly(2026, 12, 5)), // P on an invoiced pre-bill: billed
                (4, "rpar-4", InstalmentStatus.Pending, null, 5000m, new DateOnly(2027, 1, 5)), // C on an open pre-bill: pending, no invoice
                (5, "rpar-5", InstalmentStatus.Pending, null, 1234.57m, new DateOnly(2027, 1, 31)), // due date from the reference end, cents
                (6, "rpar-6", InstalmentStatus.Pending, null, 0m, new DateOnly(2027, 2, 5)), // on a canceled pre-bill: pending, no issue for it
            ],
            instalments.Select(i => (i.Number, i.LegacyId!, i.Status, i.LegacyInvoiceKey, i.BaseValue, i.DueDate)));
        Assert.All(instalments, i => Assert.Equal(matters["m-4"], i.MatterId));
        Assert.Equal((6L, 0L, 6L), (second.For("fixed-fee-instalment").Read, second.For("fixed-fee-instalment").Created, second.For("fixed-fee-instalment").Updated));
        var instalmentIssues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "fixed-fee-instalment").ToListAsync(ct);
        Assert.Equal(
            ["instalment-corrected-not-positive:rpar-6", "instalment-due-date-repaired:rpar-5", "instalment-on-closed-legacy-prebill:rpar-3",
             "instalment-on-open-legacy-prebill:rpar-4", "instalment-value-not-positive:rpar-6", "instalment-value-rounded:rpar-5"],
            instalmentIssues.Select(i => $"{i.Code}:{i.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal("7001/R", instalmentIssues.Single(i => i.Code == "instalment-on-open-legacy-prebill").LegacyValue);
        Assert.Equal("1234.5678", instalmentIssues.Single(i => i.Code == "instalment-value-rounded").LegacyValue);

        // m-3 is a child of m-2 (ID_CASO_MAE): it rides m-2's arrangement (rule 16), its own is deactivated, and its own Payor (pg-acme)
        // differs from m-2's arrangement's, an informational Data Issue.
        var m2Own = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-2", ct);
        Assert.Equal(4, await billing.Coverage.CountAsync(c => c.MatterId == matters["m-3"] && c.ArrangementId == m2Own.Id, ct));
        var m3Own = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-3", ct);
        Assert.Equal((false, 0), (m3Own.Active, m3Own.Coverage.Count));
        var childIssue = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .SingleAsync(i => i.Entity == "matter" && i.Code == "group-member-own-payors" && i.LegacyId == "m-3", ct);
        Assert.Equal("pg-acme:100", childIssue.LegacyValue);
        // m-22, m-3's child, rides the top Matter's arrangement too (parents are followed before their children); same Payor, no issue.
        Assert.Equal(4, await billing.Coverage.CountAsync(c => c.MatterId == matters["m-22"] && c.ArrangementId == m2Own.Id, ct));
        Assert.False(await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .AnyAsync(i => i.Code == "group-member-own-payors" && i.LegacyId == "m-22", ct));

        // m-1's own arrangement keeps its expenses (no rule bills them) and stays active.
        var own = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-1", ct);
        Assert.True(own.Active);
        Assert.Equal([ItemKind.Expenses], own.Coverage.Select(c => c.ItemKind));

        // Data Issues on the Matters: the conflict names both rules (newer first); Matters in no rule keep their own arrangement.
        var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "matter" && (i.Code == "coverage-conflict" || i.Code == "arrangement-created" || i.Code.StartsWith("payor-"))).ToListAsync(ct);
        Assert.Equal("r-recente; r-consult", issues.Single(i => i.Code == "coverage-conflict").LegacyValue);
        Assert.Equal(matters["m-4"], issues.Single(i => i.Code == "coverage-conflict").RecordId);
        Assert.Contains(issues, i => i.Code == "arrangement-created" && i.LegacyId == "m-2");
        Assert.DoesNotContain(issues, i => i.Code == "arrangement-created" && i.LegacyId == "m-6");
        Assert.Equal("c-temp", issues.Single(i => i.Code == "payor-not-migrated" && i.LegacyId == "m-1").LegacyValue);
        Assert.Equal("90", issues.Single(i => i.Code == "payor-shares-not-100" && i.LegacyId == "m-4").LegacyValue);
        // Suggested values: the holding's 20% (Maria's 0 is "none"); its dollars and English invoice, and Exemplo's German cover letter
        // (Portuguese and the rule's BRL say nothing), joined per Matter, on every Matter of the rule.
        Assert.Equal("c-holding: 20%", issues.Single(i => i.Code == "payor-suggested-discount-not-applied" && i.LegacyId == "m-6").LegacyValue);
        Assert.Equal("c-holding: currency USD, invoiceLanguage en-US; c-acme-01: coverLetterLanguage de-DE",
            issues.Single(i => i.Code == "payor-suggested-terms-not-applied" && i.LegacyId == "m-9").LegacyValue);

        // The delta after r-maria became inactive in the legacy: its Matters' coverage goes back to their own arrangements, active
        // again, so no Matter is left with an inactive arrangement; reactivated, the rule takes them again.
        await SetActiveAsync("r-maria", false, ct);
        await LegacyAsync("UPDATE ldesk.cad_regra_faturamento_parcela SET id_regra_faturamento = 'r-consult' WHERE id_regra_faturamento_parc = 'rpar-2'", ct);
        await LegacyAsync("UPDATE ldesk.cad_regra_faturamento SET id_moeda = 'USD' WHERE id_regra_faturamento = 'r-consult'", ct);
        await LegacyAsync("DELETE FROM ldesk.cad_regra_faturamento_parcela WHERE id_regra_faturamento_parc = 'rpar-4'", ct);
        try
        {
            // One rule per write batch: rpar-2's new rule (r-consult) is written in a batch before its old one (r-recente).
            LegalDesk.Modules.Billing.Preload.BillingArrangementsPreload.RulesPerBatch = 1;
            PreloadReport delta;
            try
            {
                delta = await PreloadRunner.RunAsync(services, "ba_preload", "Delta", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            }
            finally
            {
                LegalDesk.Modules.Billing.Preload.BillingArrangementsPreload.RulesPerBatch = 500;
            }

            // Flagged once, after every batch: the deleted rpar-4 only, never the re-homed rpar-2.
            Assert.Equal(["instalment-removed-in-legacy:rpar-4"],
                delta.For("fixed-fee-instalment").Issues.Where(i => i.Code == "instalment-removed-in-legacy").Select(i => $"{i.Code}:{i.LegacyId}"));
            await using (var deltaScope = services.CreateTenantScope("ba_preload"))
            {
                var after = deltaScope.ServiceProvider.GetRequiredService<BillingDbContext>();
                var m6Own = await after.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-6", ct);
                Assert.True(m6Own.Active);
                Assert.Equal("Expenses,Fees,Services,SuccessFees", string.Join(",", m6Own.Coverage.Select(c => c.ItemKind.ToString()).Order(StringComparer.Ordinal)));
                var maria = await after.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacyId == "r-maria", ct);
                Assert.Equal((false, 0), (maria.Active, maria.Coverage.Count));

                // rpar-4 was deleted in the legacy: the pending instalment stays, flagged for the firm.
                var removed = await after.Instalments.AsNoTracking().SingleAsync(i => i.LegacyId == "rpar-4", ct);
                Assert.Equal(InstalmentStatus.Pending, removed.Status);
                Assert.Contains(await deltaScope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking().Where(i => i.RecordId == removed.Id).Select(i => i.Code).ToListAsync(ct),
                    c => c == "instalment-removed-in-legacy");

                // rpar-2 moved to r-consult in the legacy: the same row now belongs to r-consult's arrangement, number 1, on m-1.
                var moved = await after.Instalments.AsNoTracking().SingleAsync(i => i.LegacyId == "rpar-2", ct);
                var consult = await after.Arrangements.AsNoTracking().SingleAsync(a => a.LegacyId == "r-consult", ct);
                Assert.Equal((consult.Id, 1, matters["m-1"], "USD"), (moved.ArrangementId, moved.Number, moved.MatterId, moved.Currency)); // its new arrangement's currency
            }
        }
        finally
        {
            await SetActiveAsync("r-maria", true, ct);
            await LegacyAsync("UPDATE ldesk.cad_regra_faturamento_parcela SET id_regra_faturamento = 'r-recente' WHERE id_regra_faturamento_parc = 'rpar-2'", ct);
            await LegacyAsync("UPDATE ldesk.cad_regra_faturamento SET id_moeda = 'BRL' WHERE id_regra_faturamento = 'r-consult'", ct);
            await LegacyAsync(
                "INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, id_prefatura, numero_parcela, data_vencimento, valor_base, situacao) " +
                "VALUES ('rpar-4', 'r-recente', 'pf-1', 4, TIMESTAMP '2027-01-05 00:00:00 -03:00', 5000, 'C')", ct);
        }
    }

    /// <summary>Changes a synthetic legacy rule's ATIVO (restored by the caller): the legacy side of a delta.</summary>
    private Task SetActiveAsync(string rule, bool active, CancellationToken ct) =>
        LegacyAsync($"UPDATE ldesk.cad_regra_faturamento SET ativo = '{(active ? "S" : "N")}' WHERE id_regra_faturamento = '{rule}'", ct);

    /// <summary>One statement on the synthetic legacy database (restored by the caller).</summary>
    private async Task LegacyAsync(string sql, CancellationToken ct)
    {
        await using var connection = new Oracle.ManagedDataAccess.Client.OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void AssertScan(PreloadReport report)
    {
        var prebills = report.For("legacy-prebill");
        Assert.Equal(["open-legacy-draft-invoice:bko-2"], prebills.Problems.Select(p => $"{p.Code}:{p.LegacyId}"));
        Assert.Equal((1L, 1L, 1L), (prebills.Totals["open:R"], prebills.Totals["closed:FT"], prebills.Totals["closed:C"]));
        Assert.False(report.Ready);

        var arrangements = report.For("billing-arrangement");
        Assert.Equal((4L, 1L), (arrangements.Totals["rules"], arrangements.Totals["coverageConflicts"]));
        Assert.Contains(arrangements.Issues, i => i.Code == "coverage-conflict" && i.LegacyId == "m-4");
        Assert.Contains(arrangements.Issues, i => i.Code == "arrangement-created" && i.LegacyId == "m-2");
    }
}

/// <summary>
/// Tests that change the shared synthetic legacy database: run on their own, after the parallel ones, so a Pre-load running in another
/// test never reads a row halfway through a change (a rule's currency or active flag, an instalment moved or removed).
/// </summary>
[CollectionDefinition(nameof(LegacyMutations), DisableParallelization = true)]
public sealed class LegacyMutations;
