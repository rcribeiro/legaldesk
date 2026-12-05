using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of Activity Types and Time Entries from the synthetic LegalDesk 12 database (docs/specs/time-entries.md,
/// "Pre-load"). Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class TimeEntriesPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    private const int Bulk = 1005;

    [Fact]
    public async Task Pre_load_streams_Time_Entries_in_batches_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // The dry run (Readiness Scan) finds no problem although no Matter or Professional was written yet: the Matter Legal
        // will refuse (temporary code) is Legal's own problem there.
        var dryRun = await PreloadRunner.RunAsync(services, "te_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        Assert.Empty(dryRun.For("time-entry").Problems);
        Assert.Equal(9 + Bulk, dryRun.For("time-entry").Created);

        var first = await PreloadRunner.RunAsync(services, "te_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(first, created: true);
        Dictionary<string, (Guid Id, int Version)> before;
        await using (var scope = services.CreateTenantScope("te_preload"))
        {
            before = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking()
                .Where(e => e.LegacyId != null) // the migrated rows; the vacations' Pre-load creates new entries of its own
                .ToDictionaryAsync(e => e.LegacyId!, e => (e.Id, e.Version), ct);
        }

        var second = await PreloadRunner.RunAsync(services, "te_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(second, created: false);

        await using var tenant = services.CreateTenantScope("te_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var entries = await db.TimeEntries.AsNoTracking().Where(e => e.LegacyId != null).ToDictionaryAsync(e => e.LegacyId!, ct);
        Assert.Equal(8 + Bulk, entries.Count);
        // A rerun matches by legacy key and leaves unchanged rows untouched (same id, same version).
        Assert.All(entries, e => Assert.Equal(before[e.Key], (e.Value.Id, e.Value.Version)));

        var types = await db.ActivityTypes.AsNoTracking().ToDictionaryAsync(t => t.LegacyId!, ct);
        Assert.Equal(("Pesquisa de jurisprudência fictícia", null), (types["act-1"].DefaultNarrative, types["act-2"].DefaultNarrative)); // DESCRICAO_PADRAO
        Assert.Equal(("Pesquisa", true), (types["act-1"].Name, types["act-1"].Active));
        Assert.False(types["act-2"].Active);
        // PARTICIPACAO_CLI (NOT NULL, default 'S' in LegalDesk 12): 'S' keeps the type's lines out of Edit Total (prebill-review.md §3.5, §6).
        Assert.True(types["act-1"].ProtectedFromTotalEdit && types["act-2"].ProtectedFromTotalEdit);
        var professionals = await db.Professionals.AsNoTracking().ToDictionaryAsync(p => p.LegacyId!, p => p.Id, ct);
        var matters = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking()
            .Where(m => m.LegacyId != null).ToDictionaryAsync(m => m.LegacyId!, m => m.Id, ct);

        var ts1 = entries["ts-1"];
        Assert.Equal(
            (professionals["prof-1"], professionals["prof-1"], matters["m-1"], types["act-1"].Id, new DateOnly(2024, 3, 4), 90, "Análise de contrato fictício", true, BillingStatus.Unbilled, false),
            (ts1.ProfessionalId, ts1.BilledAsProfessionalId, ts1.MatterId, ts1.ActivityTypeId, ts1.WorkedOn, ts1.WorkedMinutes, ts1.Narrative, ts1.Billable, ts1.BillingStatus, ts1.Locked));

        // Worked by Bruno, billed as Ana; a fraction of a minute rounds up; billed, so locked.
        var ts2 = entries["ts-2"];
        Assert.Equal((professionals["prof-2"], professionals["prof-1"], 38, BillingStatus.Billed, true), (ts2.ProfessionalId, ts2.BilledAsProfessionalId, ts2.WorkedMinutes, ts2.BillingStatus, ts2.Locked));
        // Who recorded it in LegalDesk 12 (USUARIO_INCLUSAO, normalised): a secretary keeps seeing what she recorded (ADR-0036 §11).
        Assert.Equal(("sara.secretaria", "migration"), (ts2.CreatedBy, ts1.CreatedBy));
        Assert.Equal(BillingStatus.WrittenOff, entries["ts-3"].BillingStatus);
        Assert.Equal((0, true, true), (entries["ts-4"].WorkedMinutes, entries["ts-4"].FixedFeeReviewed, entries["ts-4"].Locked));
        // ts-5 is on legacy pre-bill 7001, still in review: not migrated (ADR-0055 §6), so the entry is Unbilled, free for the first
        // batch, with a Data Issue naming the pre-bill (docs/specs/prebill-emission.md §6.3).
        Assert.Equal((1440, false, false), (entries["ts-5"].WorkedMinutes, entries["ts-5"].OnPreBill, entries["ts-5"].Locked));
        // Billing Review (time-review-by-matter.md §6): LegalDesk 12's Approved (ts-2) and fixed-fee reviewed (ts-4) entries are
        // Reviewed by "migration"; the others Pending.
        Assert.Equal((BillingReviewStatus.Reviewed, "migration"), (ts2.BillingReviewStatus, ts2.BillingReviewedBy));
        Assert.Equal(BillingReviewStatus.Reviewed, entries["ts-4"].BillingReviewStatus);
        Assert.Equal(BillingReviewStatus.Pending, entries["ts-5"].BillingReviewStatus);
        Assert.False(entries.ContainsKey("ts-6")); // its Matter is a blocking problem in Legal's step
        var ts7 = entries["ts-7"];
        Assert.Equal((false, "Nota interna fictícia", BillingStatus.Billed, types["act-2"].Id), (ts7.Billable, ts7.Note, ts7.BillingStatus, ts7.ActivityTypeId));
        // Stored at midnight -02:00 (daylight saving time): the day as stored, not shifted.
        Assert.Equal((new DateOnly(2018, 11, 5), null), (entries["ts-8"].WorkedOn, entries["ts-8"].Narrative));
        Assert.Equal(Bulk, entries.Values.Count(e => e.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal) && e.WorkedMinutes == 30));

        // Billable Time (docs/specs/time-review-by-matter.md §6): null follows the worked time when HORA_REVISADA equals it;
        // otherwise whole minutes, a fraction rounded up, kept within 24 hours; never re-rounded to the Billing Increment.
        Assert.Equal(((int?)null, 90), (ts1.BillableMinutesSet, ts1.BillableMinutes));
        Assert.Equal(((int?)40, 40), (ts2.BillableMinutesSet, ts2.BillableMinutes));
        Assert.Equal(46, entries["ts-3"].BillableMinutesSet);
        Assert.Equal(((int?)null, 1440), (entries["ts-5"].BillableMinutesSet, entries["ts-5"].BillableMinutes));
        Assert.Equal(1440, ts7.BillableMinutesSet);
        Assert.Equal(Bulk, entries.Values.Count(e => e.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal) && e.BillableMinutesSet is null));

        // Productive Time (docs/specs/time-entries.md, amendment 2026-12-02): the same follow rule as HORA_REVISADA; one above the
        // worked time is kept as it was, with a Data Issue.
        Assert.Equal(((int?)60, 60), (ts1.ProductiveMinutesSet, ts1.ProductiveMinutes));
        Assert.Equal(31, ts2.ProductiveMinutesSet);
        Assert.Equal(((int?)150, 120), (ts7.ProductiveMinutesSet, ts7.WorkedMinutes));
        Assert.Equal(((int?)null, 1440), (entries["ts-5"].ProductiveMinutesSet, entries["ts-5"].ProductiveMinutes));
        Assert.Equal(Bulk, entries.Values.Count(e => e.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal) && e.ProductiveMinutesSet is null));
        Assert.All(entries.Values, e => Assert.Null(e.DeferredUntil));

        // Data Issues for the Tenant, raised once however often the Pre-load runs.
        var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "time-entry").ToListAsync(ct);
        Assert.Equal(Expected, issues.Select(i => $"{i.Code}:{i.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal("37.5", issues.Single(i => i.Code == "fractional-minutes").LegacyValue);
        Assert.Equal(2, entries["ts-5"].OpenDataIssues);
        Assert.Equal("7001/R", issues.Single(i => i.Code == "on-open-legacy-prebill").LegacyValue);
        // ts-9 is Unbilled but on pre-bill 6990, already invoiced (FT): it stays locked, never billed twice.
        Assert.Equal((BillingStatus.Unbilled, true, true), (entries["ts-9"].BillingStatus, entries["ts-9"].OnPreBill, entries["ts-9"].Locked));
        Assert.Equal("6990/FT", issues.Single(i => i.Code == "on-closed-legacy-prebill").LegacyValue);

        // Time Approval (docs/specs/timesheet-policies.md, "Pre-load"): states, reviewer, note, resubmission and current reasons.
        // ts-1 was rejected, then justified, and LegalDesk 12 still waits for the reviewer's decision: Pending with the response,
        // resubmitted at the rejection's instant (no resubmission date), the rejection kept so the reviewer sees why it came back.
        Assert.Equal((ApprovalStatus.Pending, "Detalhe a pesquisa", new DateTimeOffset(2024, 3, 5, 10, 0, 0, TimeSpan.FromHours(-3))),
            (ts1.ApprovalStatus, ts1.RejectionNote, ts1.RejectedAt!.Value));
        Assert.NotNull(ts1.RejectedBy);
        Assert.Equal(("A pesquisa está na descrição", true, new DateTimeOffset(2024, 3, 5, 10, 0, 0, TimeSpan.FromHours(-3))),
            (ts1.ApprovalResponse, ts1.HasApprovalResponse, ts1.ResubmittedAt!.Value));
        Assert.Equal(ApprovalStatus.Approved, ts2.ApprovalStatus);
        // ts-4's justification was refused in LegalDesk 12: Rejected, with no response.
        Assert.Equal((ApprovalStatus.Rejected, null, false), (entries["ts-4"].ApprovalStatus, entries["ts-4"].ApprovalResponse, entries["ts-4"].HasApprovalResponse));
        Assert.Equal(ApprovalStatus.Pending, ts7.ApprovalStatus); // unknown: pending, with a Data Issue
        Assert.Equal((ApprovalStatus.Pending, "Descrição corrigida"), (entries["ts-8"].ApprovalStatus, entries["ts-8"].ApprovalResponse));
        Assert.Equal(new DateTimeOffset(2018, 11, 6, 23, 59, 59, TimeSpan.FromHours(-2)), entries["ts-8"].ResubmittedAt);
        var reasons = await db.RejectionReasons.AsNoTracking().ToDictionaryAsync(r => r.LegacyId!, ct);
        Assert.Equal((("Descrição insuficiente", true), ("Caso errado", false)), ((reasons["mr-1"].Name, reasons["mr-1"].Active), (reasons["mr-2"].Name, reasons["mr-2"].Active)));
        var links = await db.TimeEntryRejectionReasons.AsNoTracking().ToListAsync(ct);
        Assert.Equal(new HashSet<Guid> { reasons["mr-1"].Id, reasons["mr-2"].Id }, links.Where(l => l.TimeEntryId == ts1.Id).Select(l => l.RejectionReasonId).ToHashSet());
        Assert.Equal([reasons["mr-1"].Id], links.Where(l => l.TimeEntryId == entries["ts-4"].Id).Select(l => l.RejectionReasonId));
        Assert.Equal(3 + Bulk, links.Count); // a rerun writes them again, never twice; ts-bulk-0997's duplicate pair is one
        Assert.Single(links, l => l.TimeEntryId == entries["ts-bulk-0997"].Id);
        Assert.Equal(ApprovalStatus.Rejected, entries["ts-bulk-0001"].ApprovalStatus);
    }

    private static readonly string[] Expected =
    [
        "billable-minutes-out-of-range:ts-7", "duration-over-24h:ts-5", "fractional-billable-minutes:ts-3", "fractional-minutes:ts-2",
        "fractional-productive-minutes:ts-2", "narrative-missing:ts-8", "on-closed-legacy-prebill:ts-9", "on-open-legacy-prebill:ts-5",
        "productive-above-worked:ts-7", "unknown-approval-status:ts-7", "unknown-billing-status:ts-7", "zero-duration:ts-4",
    ];

    private static void AssertReport(PreloadReport report, bool created)
    {
        var types = report.For("activity-type");
        Assert.Equal((2L, created ? (2L, 0L) : (0L, 2L)), (types.Read, (types.Created, types.Updated)));

        var r = report.For("time-entry");
        const long migrated = 8 + Bulk;
        Assert.Equal((9L + Bulk, created ? (migrated, 0L) : (0L, migrated)), (r.Read, (r.Created, r.Updated)));
        Assert.Equal(["matter-not-migrated:ts-6"], r.Problems.Select(f => $"{f.Code}:{f.LegacyId}"));
        Assert.Equal(Expected, r.Issues.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal(
            ["approval-not-cutoff:FAT_TIMESHEET.FLUXO_APROVACAO", "approval-route-unknown:FAT_TIMESHEET.FLUXO_APROVACAO", "billable-time-explicit:FAT_TIMESHEET.HORA_REVISADA", "justified-rejection-pending:ts-1", "self-approval:ts-4"],
            r.Warnings.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal((2L, created ? 2L : 0L), (report.For("rejection-reason").Read, report.For("rejection-reason").Created));
        Assert.Equal((3L + Bulk, 3L + Bulk), (report.For("time-entry-rejection-reason").Read, report.For("time-entry-rejection-reason").Created));
        Assert.Equal(1L, r.Totals["status:WrittenOff"]);
        Assert.Equal(3L, r.Totals["status:Billed"]); // ts-2, ts-bulk-0003 (billed in SISJURI's rates synthetic data), and ts-7 whose status is unknown
        Assert.Equal(90 + 38 + 60 + 0 + 1440 + 120 + 50 + 45 + 30L * Bulk, r.Totals["minutes"]);
        Assert.Equal(90 + 38 + 60 + 0 + 1500 + 30 + 120 + 50 + 45 + 30L * Bulk, r.Totals["legacyMinutes"]);
        // Billable Time: what follows reads the worked time; the revised ones as repaired (ts-3 46, ts-7 1,440). The legacy total
        // (ts-6 included, 45.5 rounded up once) differs exactly by the repairs.
        Assert.Equal(90 + 40 + 46 + 0 + 1440 + 1440 + 50 + 45 + 30L * Bulk, r.Totals["billableMinutes"]);
        Assert.Equal(40 + 1440 + 30L, r.Totals["billableMinutes:Billed"]); // ts-2, ts-7 and ts-bulk-0003
        Assert.Equal(90 + 40 + 46 + 0 + 1500 + 30 + 1600 + 50 + 45 + 30L * Bulk, r.Totals["legacyBillableMinutes"]);
        Assert.Equal(0L, r.Totals["billableZeroWithWork"]);
        // Productive Time read (ts-1 60, ts-2 30.5, ts-7 150; the others follow the worked time; ts-6 included), rounded up once.
        Assert.Equal(60 + 31 + 60 + 0 + 1500 + 30 + 150 + 50 + 45 + 30L * Bulk, r.Totals["legacyProductiveMinutes"]);
        Assert.Equal(1L, r.Totals["productiveAboveWorked"]);
    }
}
