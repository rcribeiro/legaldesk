using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Review edits written to the Time Entry (docs/specs/prebill-review.md §3.1, §3.4, plan step 8; Examples 6 first part, 8, 11, 12): Billable
/// Time, Narrative, billable flag, day, Activity Type (and one that zeroes Billable Time), billed-as with a valuation that can't be made,
/// mark reviewed and its undo, back to original; who may (Section Reviewer, prebills.review-edit, the per-action Permission); stale
/// sections; idempotency; the layers equal a full recompute after every act. Synthetic data: the Setup of <see cref="PrebillSectionReviewApiTests"/>
/// (rate 400/h; two 60-minute entries on each of M1, M2, M3), plus Nina (a Category the rate table has no rate for) and the Activity Type Cortesia.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillReviewEditsApiTests(DatabaseFixture database)
{
    private const string Budget = "POST /api/prebills/{id}/review";

    [Fact(Timeout = 240_000)]
    [QueryBudget(Budget)]
    public async Task Edits_go_to_the_entry_and_the_line_is_recomputed_from_it()
    {
        var s = await SetupAsync("pr_edits");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var diego = s.As("diego.billing");
        var m1 = Guid.Parse(s.M1);
        var (first, second) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        Assert.Equal(2400m, await GrossAsync(s, prebill));

        // Carla, M1's Section Reviewer, cuts the first line to 30 minutes: the entry keeps it, the line is valued again, the section and the
        // Pre-bill totals change by difference; the line keeps the entry's originals; the section starts its review.
        var v1 = await VersionAsync(s.Admin, prebill, s.M1);
        var cut = await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1), minutes = 30 }, HttpStatusCode.OK, "k-cut", Budget);
        Assert.True((bool)cut["results"]![0]!["ok"]!);
        Assert.Equal((30, 200m, true, 400m), ((int)cut["lines"]![0]!["minutes"]!, (decimal)cut["lines"]![0]!["value"]!, (bool)cut["lines"]![0]!["edited"]!, (decimal)cut["lines"]![0]!["originalValue"]!));
        Assert.Equal((600m, "InReview", v1 + 1), ((decimal)cut["sections"]![0]!["feesGross"]!, (string)cut["sections"]![0]!["state"]!, (int)cut["sections"]![0]!["contentVersion"]!));
        Assert.Equal(2200m, (decimal)cut["totals"]!["feesGross"]!);
        Assert.Equal(2200m, await GrossAsync(s, prebill));
        Assert.Equal(2200m, await SummaryAgreesAsync(s, prebill)); // the summary's totals are live, not as generated (2400)
        await using (var scope = s.Scope())
        {
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var entryId = (await LineAsync(s, first)).SourceId;
            Assert.Equal(30, (await te.TimeEntries.AsNoTracking().FirstAsync(e => e.Id == entryId, ct)).BillableMinutesSet);
            var rows = await te.TimeEntryApprovalChanges.AsNoTracking().Where(c => c.TimeEntryId == entryId && c.Kind == ReviewKind.Prebill).ToListAsync(ct);
            Assert.Equal(("set-billable-time", PrebillReviewEdits.UserKey("carla.partner", "k-cut")), (Assert.Single(rows).Action, rows[0].RequestKey));
            Assert.Contains("\"prebill\"", rows[0].Changes);
        }

        // A retry with the same key answers the same and acts once; the old version is stale now.
        var again = await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1), minutes = 30 }, HttpStatusCode.OK, "k-cut");
        Assert.Equal(cut["results"]!.ToJsonString(), again["results"]!.ToJsonString());
        using (var keyless = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review")
        {
            Content = JsonContent.Create(new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 1), minutes = 45 }),
        })
        {
            var refused = await carla.SendAsync(keyless, ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
            Assert.Contains("idempotency-key-required", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        var stale = await ReviewAsync(carla, prebill, new { action = "edit-narrative", lineIds = new[] { second }, sectionVersions = Versions(s.M1, v1), narrative = "x" }, HttpStatusCode.Conflict);
        Assert.Equal(("stale", s.M1, v1 + 1), ((string)stale["code"]!, (string)stale["matterId"]!, (int)stale["contentVersion"]!));

        // The Narrative: no amount moves, the section's version does.
        var narrative = await ReviewAsync(carla, prebill, new { action = "edit-narrative", lineIds = new[] { second }, sectionVersions = Versions(s.M1, v1 + 1), narrative = "Pesquisa revisada" },
            HttpStatusCode.OK, null, Budget);
        Assert.Equal(("Pesquisa revisada", 600m, v1 + 2), ((string)narrative["lines"]![0]!["narrative"]!, (decimal)narrative["sections"]![0]!["feesGross"]!, (int)narrative["sections"]![0]!["contentVersion"]!));

        // Who: Marina (not M1's reviewer) has no Permission for it; Bruno may edit Narratives but isn't M1's reviewer; Diego reviews any prebill.
        Assert.Equal("review-edit-not-permitted", (string)(await ReviewAsync(s.As("marina.manager"), prebill,
            new { action = "set-billable", lineIds = new[] { second }, sectionVersions = Versions(s.M1, v1 + 2), billable = false }, HttpStatusCode.Forbidden))["code"]!);
        var day = await ReviewAsync(diego, prebill, new { action = "set-day", lineIds = new[] { first, second }, sectionVersions = Versions(s.M1, v1 + 2), day = "2026-11-03" }, HttpStatusCode.OK);
        Assert.All(day["results"]!.AsArray(), r => Assert.Equal("not-in-period", (string)r!["code"]!));
        day = await ReviewAsync(diego, prebill, new { action = "set-day", lineIds = new[] { second }, sectionVersions = Versions(s.M1, v1 + 2), day = "2026-10-20" }, HttpStatusCode.OK, null, Budget);
        Assert.Equal("2026-10-20", (string)day["lines"]![0]!["day"]!);

        // Billable flag (Diego, Faturista): the line stays, out of the totals.
        var off = await ReviewAsync(diego, prebill, new { action = "set-billable", lineIds = new[] { second }, sectionVersions = Versions(s.M1, v1 + 3), billable = false }, HttpStatusCode.OK, null, Budget);
        Assert.Equal(("NonBillable", 200m), ((string)off["lines"]![0]!["state"]!, (decimal)off["sections"]![0]!["feesGross"]!));
        Assert.Equal(1800m, await GrossAsync(s, prebill));
        Assert.Equal(1800m, await SummaryAgreesAsync(s, prebill));
        var csv = await s.Admin.ExportStringAsync("prebill-lines", $"prebillId={prebill}", ct);
        Assert.Contains(ExportClient.Headers("line_state", "edited"), csv.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains(ExportClient.V(PrebillLineState.NonBillable), csv, StringComparison.Ordinal);
        Assert.False((await DriftAsync(s, prebill)).Any);

        // An Activity Type that zeroes Billable Time, then time edits on that line are refused.
        var courtesy = await ReviewAsync(carla, prebill, new { action = "set-activity-type", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 4), activityTypeId = s.Courtesy }, HttpStatusCode.OK);
        Assert.Equal((0, 0m, true), ((int)courtesy["lines"]![0]!["minutes"]!, (decimal)courtesy["lines"]![0]!["value"]!, (bool)courtesy["lines"]![0]!["activityZeroesTime"]!));
        Assert.Equal(1600m, await SummaryAgreesAsync(s, prebill));
        var zeroed = await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 5), minutes = 60 }, HttpStatusCode.OK);
        Assert.Equal("activity-zeroes-time", (string)zeroed["results"]![0]!["code"]!);

        // Billed-as a Professional whose Category has no rate: refused with the Billing Issue code, nothing saved.
        var novice = await ReviewAsync(diego, prebill, new { action = "set-billed-as", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 5), professionalId = s.Novice }, HttpStatusCode.OK);
        Assert.Equal("missing-rate", (string)novice["results"]![0]!["code"]!);
        Assert.Equal(Guid.Parse(s.Worker), (await LineAsync(s, first)).BilledAsId);

        // Back to original by a User who may change Billable Time only: the time goes back, the Activity Type stays and the answer says so.
        var timeOnly = await Id(s.Admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Revisor de tempo",
            permissions = new[] { Permissions.PrebillsView, Permissions.PrebillsReviewEdit, Permissions.TimeEntriesEditBillableTime },
        }, ct), ct);
        var gabi = s.As("gabi.paralegal");
        Assert.Equal(HttpStatusCode.OK, (await gabi.GetAsync("/api/me/access", ct)).StatusCode);
        await s.Admin.PutAsJsonAsync("/api/access/users/gabi.paralegal/profiles",
            new { version = await WorkGroupTeam.VersionAsync(s.Admin, "gabi.paralegal", ct), profileIds = new[] { timeOnly } }, ct).OkAsync(ct);
        var partly = await ReviewAsync(gabi, prebill, new { action = "restore-original", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 5) }, HttpStatusCode.OK);
        Assert.Equal(["activityTypeId"], partly["results"]![0]!["kept"]!.AsArray().Select(k => (string)k!));
        Assert.True((bool)partly["lines"]![0]!["activityZeroesTime"]!);
        Assert.True((bool)partly["lines"]![0]!["edited"]!); // a field kept: still edited

        // Back to original: every field the review changed, the Narrative from the entry's history.
        var restored = await ReviewAsync(diego, prebill, new { action = "restore-original", lineIds = new[] { first, second }, sectionVersions = Versions(s.M1, v1 + 6) }, HttpStatusCode.OK, null, Budget);
        Assert.All(restored["results"]!.AsArray(), r => Assert.True((bool)r!["ok"]!, r.ToJsonString()));
        Assert.Equal([(60, 400m, "Billable"), (60, 400m, "Billable")],
            restored["lines"]!.AsArray().Select(l => ((int)l!["minutes"]!, (decimal)l["value"]!, (string)l["state"]!)));
        Assert.Equal(["Pesquisa fictícia", "Pesquisa fictícia"], restored["lines"]!.AsArray().Select(l => (string)l!["narrative"]!));
        Assert.Equal(2400m, await GrossAsync(s, prebill));

        // Every field back to its original: the lines are no longer edited, on the answer and when read again (the owner's 70/1 case).
        Assert.All(restored["lines"]!.AsArray(), l => Assert.False((bool)l!["edited"]!, l.ToJsonString()));
        Assert.All(restored["lines"]!.AsArray(), l => Assert.Null(l!["originalValue"]));
        Assert.False((await LineAsync(s, first)).Edited);
        Assert.Null((await LineAsync(s, second)).OriginalMinutes);

        // Mark reviewed: the line is read-only on the Pre-bill until the review is undone.
        await ReviewAsync(carla, prebill, new { action = "mark-reviewed", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 7) }, HttpStatusCode.OK);
        Assert.Equal("entry-billing-reviewed", (string)(await ReviewAsync(carla, prebill,
            new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 8), minutes = 45 }, HttpStatusCode.OK))["results"]![0]!["code"]!);
        await ReviewAsync(carla, prebill, new { action = "undo-review", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1 + 8) }, HttpStatusCode.OK);

        // On every other screen the entry stays locked (ADR-0057 §2).
        var entry = (await LineAsync(s, first)).SourceId;
        var locked = await s.Admin.PostAsJsonAsync("/api/time-entries/billing-review", new { action = "set-billable-time", items = new[] { new { id = entry, version = 99, billableMinutes = 30 } } }, ct);
        Assert.DoesNotContain("\"ok\":true", await locked.Content.ReadAsStringAsync(ct));

        // The history has an Edited event per act; the layers equal a full recompute.
        var history = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/history?pageSize=100", ct))!["items"]!.AsArray();
        Assert.True(history.Count(e => (string)e!["kind"]! == "Edited") >= 8);
        Assert.False((await DriftAsync(s, prebill)).Any);

        // Productive Time goes back too, by its own Permission (owner, 2026-12-03): Gabi, who may change Billable Time only, puts the time
        // back and keeps the Productive Time, so the line stays edited; Diego (Faturista) then puts it back and the line is original.
        await ReviewAsync(carla, prebill, new { action = "set-productive-time", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), minutes = 30 }, HttpStatusCode.OK);
        await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), minutes = 30 }, HttpStatusCode.OK);
        var productiveKept = await ReviewAsync(gabi, prebill, new { action = "restore-original", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)) }, HttpStatusCode.OK);
        Assert.True((bool)productiveKept["results"]![0]!["ok"]!, productiveKept.ToJsonString());
        Assert.Equal(["productiveMinutes"], productiveKept["results"]![0]!["kept"]!.AsArray().Select(k => (string)k!));
        Assert.Equal((60, true), ((int)productiveKept["lines"]![0]!["minutes"]!, (bool)productiveKept["lines"]![0]!["edited"]!));
        var productiveBack = await ReviewAsync(diego, prebill, new { action = "restore-original", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)) }, HttpStatusCode.OK);
        Assert.True((bool)productiveBack["results"]![0]!["ok"]!, productiveBack.ToJsonString());
        Assert.False((bool)productiveBack["lines"]![0]!["edited"]!);
        await using (var scope = s.Scope())
        {
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var entryId = (await LineAsync(s, second)).SourceId;
            Assert.Null((await te.TimeEntries.AsNoTracking().FirstAsync(e => e.Id == entryId, ct)).ProductiveMinutesSet);
        }

        // Edited back by hand (the Narrative changed, then typed back as it was): nothing to put back, yet the line drops its mark,
        // with no history row.
        var firstEntry = (await LineAsync(s, first)).SourceId;
        async Task<int> RestoreRowsAsync()
        {
            await using var scope = s.Scope();
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            return await te.TimeEntryApprovalChanges.AsNoTracking().CountAsync(c => c.TimeEntryId == firstEntry && c.Action == "restore-original", ct);
        }

        await ReviewAsync(carla, prebill, new { action = "edit-narrative", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), narrative = "Pesquisa revisada" }, HttpStatusCode.OK);
        var byHand = await ReviewAsync(carla, prebill, new { action = "edit-narrative", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), narrative = "Pesquisa fictícia" }, HttpStatusCode.OK);
        Assert.Equal((false, 0), ((bool)byHand["lines"]![0]!["edited"]!, ((int?)byHand["lines"]![0]!["changedFields"] ?? 0))); // a comparison (ux-v2 §8)
        var restoreRows = await RestoreRowsAsync();
        var noop = await ReviewAsync(diego, prebill, new { action = "restore-original", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)) }, HttpStatusCode.OK);
        Assert.Equal("already-original", (string)noop["results"]![0]!["code"]!);
        Assert.Equal(restoreRows, await RestoreRowsAsync());
        Assert.Equal(m1, Guid.Parse((string)cut["sections"]![0]!["matterId"]!));
    }

    /// <summary>
    /// Edited means "differs from the original now" (docs/specs/prebill-review-ux-v2.md §8): each changed field is named, typing a field back
    /// clears it, marking reviewed doesn't mark, a per-field ↺ puts one field back, and the section's edited lines follow in the same act
    /// (the navigator's count). Then the migration's backfill, on lines made to look as they were before it: compared again.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_line_is_edited_while_it_differs_from_its_originals()
    {
        var s = await SetupAsync("pr_changed");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var diego = s.As("diego.billing");
        var (first, second) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        async Task<JsonObject> Act(HttpClient who, object body) => await ReviewAsync(who, prebill, body, HttpStatusCode.OK);
        async Task<int> V() => await VersionAsync(s.Admin, prebill, s.M1);
        async Task<int> NavEditedAsync() => (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/sections/nav", ct))!["items"]!.AsArray()
            .First(x => (string)x!["matterId"]! == s.M1)!["editedLines"]!;

        // Marking reviewed changes no field: not edited.
        var reviewed = await Act(carla, new { action = "mark-reviewed", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()) });
        Assert.Equal((false, 0, 0), ((bool)reviewed["lines"]![0]!["edited"]!, ((int?)reviewed["lines"]![0]!["changedFields"] ?? 0), (int)reviewed["sections"]![0]!["editedLines"]!));
        await Act(carla, new { action = "undo-review", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()) });

        // Billable Time and day changed: both named (1 + 16), with the originals; the value too (128); one edited line in the section.
        await Act(carla, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await V()), minutes = 30 });
        var moved = await Act(diego, new { action = "set-day", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await V()), day = "2026-10-20" });
        var line = moved["lines"]![0]!;
        Assert.Equal((true, 1 | 16 | 128), ((bool)line["edited"]!, ((int?)line["changedFields"] ?? 0)));
        Assert.Equal(("2026-10-05", 400m, true), ((string)line["originalDay"]!, (decimal)line["originalValue"]!, (bool)line["originalBillable"]!));
        Assert.Equal("CF · Carlos Fictício", (string)line["originalBilledAs"]!);
        Assert.Equal(1, (int)moved["sections"]![0]!["editedLines"]!);
        Assert.Equal(1, await NavEditedAsync());

        // Typed back by hand: the time is the Worked Time it followed (60), so only the day is left.
        var typed = await Act(carla, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await V()), minutes = 60 });
        Assert.Equal(16, ((int?)typed["lines"]![0]!["changedFields"] ?? 0));

        // The Narrative and the Productive Time on the other line: two edited lines.
        await Act(carla, new { action = "edit-narrative", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()), narrative = "Pesquisa revisada" });
        var productive = await Act(carla, new { action = "set-productive-time", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()), minutes = 30 });
        Assert.Equal((64 | 2, 2), (((int?)productive["lines"]![0]!["changedFields"] ?? 0), (int)productive["sections"]![0]!["editedLines"]!));

        // One field back (the per-field ↺): the day of the first line; it is original again, the section has one edited line.
        var day = await Act(diego, new { action = "restore-original", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await V()), fields = new[] { "workedOn" } });
        Assert.True((bool)day["results"]![0]!["ok"]!, day.ToJsonString());
        Assert.Equal(("2026-10-05", false, 0, 1), ((string)day["lines"]![0]!["day"]!, (bool)day["lines"]![0]!["edited"]!, ((int?)day["lines"]![0]!["changedFields"] ?? 0),
            (int)day["sections"]![0]!["editedLines"]!));

        // Only the Narrative back: the Productive Time stays changed, and isn't "kept" (it wasn't asked for).
        var narrative = await Act(diego, new { action = "restore-original", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()), fields = new[] { "narrative" } });
        Assert.Null(narrative["results"]![0]!["kept"]);
        Assert.Equal(("Pesquisa fictícia", 2), ((string)narrative["lines"]![0]!["narrative"]!, ((int?)narrative["lines"]![0]!["changedFields"] ?? 0)));
        Assert.Contains("invalid-fields", (await ReviewAsync(diego, prebill,
            new { action = "set-billable-time", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()), minutes = 30, fields = new[] { "narrative" } },
            HttpStatusCode.UnprocessableEntity)).ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(1, await NavEditedAsync());
        Assert.False((await DriftAsync(s, prebill)).Any);

        // The migration's backfill: the first line marked edited as before it (touched, no comparison kept), the second as edited with no
        // bits and the section's count reset. Compared again: the first is original (its fields equal), the second has its Productive Time
        // from the entry's history, and the section counts one.
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var ids = new[] { Guid.Parse(first), Guid.Parse(second) };
            await db.PrebillLines.Where(l => ids.Contains(l.Id)).ExecuteUpdateAsync(u => u
                .SetProperty(l => l.Edited, true).SetProperty(l => l.ChangedFields, PrebillLineChanges.None).SetProperty(l => l.OriginalNarrativeHash, (string?)null), ct);
            await db.PrebillMatters.Where(m => m.PrebillId == prebill).ExecuteUpdateAsync(u => u.SetProperty(m => m.EditedLines, 0), ct);
            foreach (var sql in LegalDesk.Modules.Billing.Infrastructure.Migrations.PrebillLineChangedFieldsSql.Statements(db.IsOracle()))
            {
                await db.Database.ExecuteSqlRawAsync(sql, ct);
            }
        }

        var (a, b) = (await LineAsync(s, first), await LineAsync(s, second));
        Assert.Equal((false, PrebillLineChanges.None), (a.Edited, a.ChangedFields));
        Assert.True(b.Edited);
        Assert.True(b.ChangedFields.HasFlag(PrebillLineChanges.ProductiveMinutes), b.ChangedFields.ToString());
        Assert.Equal(1, await NavEditedAsync());

        // Such a line, with no Narrative hash kept, compares again once every field is back.
        var back = await Act(diego, new { action = "restore-original", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await V()) });
        Assert.Equal((false, 0), ((bool)back["lines"]![0]!["edited"]!, (int)back["sections"]![0]!["editedLines"]!));
        Assert.NotNull((await LineAsync(s, second)).OriginalNarrativeHash);

        // The value compares as shown, in cents: an original a fraction of a cent away (a rate with more decimals) isn't a change.
        await Act(diego, new { action = "set-day", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await V()), day = "2026-10-20" });
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var id = Guid.Parse(first);
            await db.PrebillLines.Where(l => l.Id == id).ExecuteUpdateAsync(u => u.SetProperty(l => l.OriginalValue, l => l.Value + 0.004m), ct);
        }

        var shown = (await diego.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines?matterId={s.M1}&kind=Time", ct))!["items"]!.AsArray()
            .Single(l => (string)l!["id"]! == first)!;
        Assert.Equal((true, 16), ((bool)shown["edited"]!, (int)shown["changedFields"]!));

        // The layer check sets a drifted count again from the lines (and says it found drift).
        await using (var scope = s.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.PrebillMatters.Where(m => m.PrebillId == prebill).ExecuteUpdateAsync(u => u.SetProperty(m => m.EditedLines, 5), ct);
            var check = scope.ServiceProvider.GetServices<IPeriodicJob>().OfType<PrebillLayerCheck>().Single();
            Assert.Contains(prebill, await check.RunNowAsync(ct));
        }

        Assert.Equal(1, await NavEditedAsync());
    }

    [Fact(Timeout = 180_000)]
    public async Task The_last_billable_line_stays_and_a_concluded_section_is_read_only()
    {
        var s = await SetupAsync("pr_edits_guards");
        await using var _ = s;
        Assert.False(TestContext.Current.CancellationToken.IsCancellationRequested);
        var prebill = await GenerateAsync(s);
        var diego = s.As("diego.billing");
        var lines = new List<string>();
        var versions = new Dictionary<string, int>();
        foreach (var matter in new[] { s.M1, s.M2, s.M3 })
        {
            var (a, b) = await TwoLinesAsync(s.Admin, prebill, matter);
            lines.AddRange([a, b]);
            versions[matter] = await VersionAsync(s.Admin, prebill, matter);
        }

        var all = await ReviewAsync(diego, prebill, new { action = "set-billable", lineIds = lines, sectionVersions = versions, billable = false }, HttpStatusCode.OK);
        Assert.All(all["results"]!.AsArray(), r => Assert.Equal("last-billable-line", (string)r!["code"]!));

        await diego.PostAsJsonAsync($"/api/prebills/{prebill}/sections/{s.M2}/conclude", new { }, s.Ct).OkAsync(s.Ct);
        var concluded = await ReviewAsync(diego, prebill, new { action = "edit-narrative", lineIds = lines.Skip(2).Take(1), sectionVersions = Versions(s.M2, await VersionAsync(s.Admin, prebill, s.M2)), narrative = "x" }, HttpStatusCode.OK);
        Assert.Equal("section-concluded", (string)concluded["results"]![0]!["code"]!);

        // Carla is in M3's flow but Marina reviews it now.
        var carla = await ReviewAsync(s.As("carla.partner"), prebill, new { action = "edit-narrative", lineIds = lines.Skip(4).Take(1), sectionVersions = versions, narrative = "x" }, HttpStatusCode.OK);
        Assert.Equal("not-section-reviewer", (string)carla["results"]![0]!["code"]!);
        Assert.False((await DriftAsync(s, prebill)).Any);
    }

    /// <summary>
    /// A line keeps the Exchange Rate frozen for its currency as its factor (billing-methods-m3b.md §3.4): an edit whose new valuation is
    /// in another currency is refused (rate-currency-changed), whether the line states its currency or has none (the Pre-bill's).
    /// </summary>
    [Fact(Timeout = 180_000)]
    public async Task An_edit_that_would_bill_a_line_in_another_currency_is_refused()
    {
        var s = await SetupAsync("pr_edits_currency");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);

        // From October, M1 is valued on a USD table: its lines on the Pre-bill were valued in BRL before.
        var sr = (string)(await s.Admin.GetFromJsonAsync<JsonArray>("/api/professional-categories", ct))!.Single(c => (string)c!["code"]! == "SR")!["id"]!;
        var usd = await Id(s.Admin.PostAsJsonAsync("/api/rate-tables", new { code = "USD", name = "Dólar", currency = "USD", effectiveFrom = "2026-01-01" }, ct), ct);
        var table = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{usd}", ct))!;
        await s.Admin.PutAsJsonAsync($"/api/rate-tables/{usd}/versions/2026-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = sr, rate = 100m } } }, ct).OkAsync(ct);
        var term = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/matters/{s.M1}/rate-terms", ct))!["terms"]!.AsArray().Single()!;
        var tables = await s.Admin.GetFromJsonAsync<JsonNode>("/api/rate-tables", ct);
        var pad = (string)(tables is JsonArray list ? list : tables!["items"]!.AsArray()).Single(t => (string)t!["code"]! == "PAD")!["id"]!;
        await s.Admin.PutAsJsonAsync($"/api/matters/{s.M1}/rate-terms", new
        {
            terms = new object[]
            {
                new { id = (string)term["id"]!, version = (int)term["version"]!, effectiveFrom = (string)term["effectiveFrom"]!, rateTableId = pad, inheritParentRules = true },
                new { effectiveFrom = "2026-10-01", rateTableId = usd },
            },
        }, ct).OkAsync(ct);

        var (first, second) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        var diego = s.As("diego.billing");
        var stated = await ReviewAsync(diego, prebill, new { action = "set-day", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), day = "2026-10-07" }, HttpStatusCode.OK);
        Assert.Equal("rate-currency-changed", (string)stated["results"]![0]!["code"]!);

        // A line with no currency of its own (the Pre-bill's) is refused the same way.
        await using (var scope = s.Scope())
        {
            var id = Guid.Parse(second);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.Where(l => l.Id == id).ExecuteUpdateAsync(u => u.SetProperty(l => l.RateCurrency, (string?)null), ct);
        }

        var none = await ReviewAsync(diego, prebill, new { action = "set-day", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), day = "2026-10-08" }, HttpStatusCode.OK);
        Assert.Equal("rate-currency-changed", (string)none["results"]![0]!["code"]!);
        Assert.Equal(1m, (await LineAsync(s, second)).Factor);
    }

    [Fact(Timeout = 300_000)]
    [QueryBudget(ManyBudget)]
    public async Task An_act_on_many_lines_of_one_section_costs_what_one_line_costs()
    {
        var s = await SetupAsync("pr_edits_many");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s, moreOnM1: 198);
        var ids = new List<string>();
        string? after = null;
        do
        {
            var page = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines?matterId={s.M1}&kind=Time&pageSize=200{(after is null ? "" : $"&after={after}")}", ct))!;
            ids.AddRange(page["items"]!.AsArray().Select(l => (string)l!["id"]!));
            after = (string?)page["next"];
        }
        while (after is not null);
        Assert.Equal(200, ids.Count);
        var diego = s.As("diego.billing");

        // 200 lines in one act: Billable Time (valued, every layer), then the Narrative (no amount), then back to original.
        var v = await VersionAsync(s.Admin, prebill, s.M1);
        var cut = await ReviewAsync(diego, prebill, new { action = "set-billable-time", lineIds = ids, sectionVersions = Versions(s.M1, v), minutes = 15 }, HttpStatusCode.OK, null, ManyBudget);
        Assert.Equal(200, (int)cut["done"]!);
        var text = await ReviewAsync(diego, prebill, new { action = "edit-narrative", lineIds = ids, sectionVersions = Versions(s.M1, v + 1), narrative = "Pesquisa revisada" }, HttpStatusCode.OK, null, ManyBudget);
        Assert.Equal(200, (int)text["done"]!);
        var back = await ReviewAsync(diego, prebill, new { action = "restore-original", lineIds = ids, sectionVersions = Versions(s.M1, v + 2) }, HttpStatusCode.OK, null, ManyBudget);
        Assert.Equal(200, (int)back["done"]!);
        Assert.False((await DriftAsync(s, prebill)).Any);
    }

    private const string HistoryBudget = "GET /api/prebills/{id}/lines/{lineId}/history";

    /// <summary>
    /// The review panel's line history (docs/specs/prebill-review-ux-v2.md §2.4, §11 "Detail panel"): the entry's history rows, newest first,
    /// keyset pages, each change with what it was and became, the ids named (billed-as, Activity Type), and the Pre-bill it was made on. A line
    /// of another Pre-bill is 404, a page link the server didn't write 400. A section's Payors carry their billing office.
    /// </summary>
    [Fact(Timeout = 240_000)]
    [QueryBudget(HistoryBudget)]
    public async Task A_line_s_history_is_paged_newest_first_with_names()
    {
        var s = await SetupAsync("pr_line_history");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var diego = s.As("diego.billing");
        var (first, _) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        var number = (long)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["number"]!;

        // Before the Pre-bill, the entry was transferred from M2 to M1 in time review (a row as TimeEntryService writes it), so a page
        // names a Matter too: the read the budget's worst case needs.
        await using (var scope = s.Scope())
        {
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var entryId = (await LineAsync(s, first)).SourceId;
            te.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entryId, "transfer", ApprovalStatus.Approved,
                [new FieldChange("matterId", Guid.Parse(s.M2), Guid.Parse(s.M1))], null, "lucas.coordinator", DateTimeOffset.UtcNow, ReviewKind.Quality));
            await te.SaveChangesAsync(ct);
        }

        await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), minutes = 30 }, HttpStatusCode.OK);
        await SummaryAgreesAsync(s, prebill);
        await ReviewAsync(diego, prebill, new { action = "set-billed-as", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), professionalId = s.Carla }, HttpStatusCode.OK);
        await SummaryAgreesAsync(s, prebill);
        await ReviewAsync(diego, prebill, new { action = "set-activity-type", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), activityTypeId = s.Courtesy }, HttpStatusCode.OK);
        await ReviewAsync(carla, prebill, new { action = "edit-narrative", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), narrative = "Pesquisa revisada" }, HttpStatusCode.OK);

        async Task<JsonObject> PageAsync(HttpClient client, string query)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/prebills/{prebill}/lines/{first}/history{query}");
            return await client.MeasuredAsync(HistoryBudget, request, ct).OkAsync(ct);
        }

        // Carla (M1's Section Reviewer, no prebills.view needed to see her Pre-bill) reads the first page of two: the newest acts.
        var page = await PageAsync(carla, "?pageSize=2");
        var items = page["items"]!.AsArray();
        Assert.Equal(["edit-narrative", "set-activity-type"], items.Select(i => (string)i!["action"]!));
        Assert.Equal([("Prebill", number, "carla.partner"), ("Prebill", number, "diego.billing")],
            items.Select(i => ((string)i!["kind"]!, (long)i["prebillNumber"]!, (string)i["changedBy"]!)));
        var narrative = Assert.Single(items[0]!["changes"]!.AsArray());
        Assert.Equal(("narrative", "Pesquisa fictícia", "Pesquisa revisada"), ((string)narrative!["field"]!, (string)narrative["before"]!, (string)narrative["after"]!));
        var type = items[1]!["changes"]!.AsArray().First(c => (string)c!["field"]! == "activityTypeId")!;
        Assert.Equal(("Pesquisa", "Cortesia"), ((string)type["beforeLabel"]!, (string)type["afterLabel"]!));
        Assert.Contains(items[1]!["changes"]!.AsArray(), c => (string)c!["field"]! == "billableMinutes"); // Cortesia zeroes the Billable Time
        Assert.DoesNotContain(items.SelectMany(i => i!["changes"]!.AsArray()), c => (string)c!["field"]! is "prebill" or "source");

        // Who made each change shows by name when they are a Professional (Carla and Diego are).
        Assert.Equal(["Carla Fictícia", "Diego Fictício"], items.Select(i => (string)i!["changedByName"]!));

        // The worst page for the budget: Bruno (an Advogado granted review-own in this setup, not the built-in Profile), a Section
        // Reviewer without prebills.view (visibility through M2's reviewers: his Professional, then the Pre-bill's reviewers), reading the
        // four acts and the transfer at once, naming billed-as Professionals, Activity Types, Users and Matters.
        var bruno = s.As("bruno.lawyer");
        await bruno.GetAsync($"/api/prebills/{prebill}", ct).OkAsync(ct); // his first request records him as a User; not this endpoint's work
        var all = (await PageAsync(bruno, "?pageSize=5"))["items"]!.AsArray();
        Assert.Equal(["edit-narrative", "set-activity-type", "set-billed-as", "set-billable-time", "transfer"], all.Select(i => (string)i!["action"]!));
        var moved = Assert.Single(all[4]!["changes"]!.AsArray())!;
        Assert.Equal("matterId", (string)moved["field"]!);
        Assert.NotNull((string?)moved["beforeLabel"]); // M2's code
        Assert.NotNull((string?)moved["afterLabel"]); // M1's code

        // The next page, by its link: the billed-as change with both names, then the cut.
        var more = await PageAsync(s.Admin, $"?pageSize=2&after={page["next"]}");
        var older = more["items"]!.AsArray();
        Assert.Equal(["set-billed-as", "set-billable-time"], older.Select(i => (string)i!["action"]!));
        var billedAs = Assert.Single(older[0]!["changes"]!.AsArray())!;
        Assert.Equal(("CF · Carlos Fictício", "CA · Carla Fictícia"), ((string)billedAs["beforeLabel"]!, (string)billedAs["afterLabel"]!));
        var cut = Assert.Single(older[1]!["changes"]!.AsArray())!;
        Assert.Equal(("billableMinutes", null, 30), ((string)cut["field"]!, (int?)cut["before"], (int)cut["after"]!)); // null: it followed the Worked Time
        // Older rows (the entry's life before this Pre-bill: approval, its review) follow, never this Pre-bill's again; the pages end.
        var after = (string?)more["next"];
        for (var n = 0; after is not null && n < 10; n++)
        {
            var older2 = await PageAsync(s.Admin, $"?pageSize=2&after={after}");
            Assert.DoesNotContain(older2["items"]!.AsArray(), i => (long?)i!["prebillNumber"] == number);
            after = (string?)older2["next"];
        }

        Assert.Null(after);

        // Who may read it is who may see the Pre-bill (prebill-review §3.2): Bruno, M2's reviewer (an Advogado granted review-own in
        // this setup), reads M1's line too (read-only); Gabi (Advogado, reviewing nothing on it) may not.
        Assert.Equal(HttpStatusCode.OK, (await s.As("bruno.lawyer").GetAsync($"/api/prebills/{prebill}/lines/{first}/history", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.As("gabi.paralegal").GetAsync($"/api/prebills/{prebill}/lines/{first}/history", ct)).StatusCode);

        // Not this Pre-bill's line (a real line of another Pre-bill, or no line), or a page link the server didn't write.
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/prebills/{prebill}/lines/{Guid.NewGuid()}/history", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync($"/api/prebills/{prebill}/lines/{first}/history?after=nonsense", ct)).StatusCode);

        // The section's Payors name the office their documents are numbered in (frozen at generation, #310), as the Pre-bill's for a Payor without its own.
        var office = (string?)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["billingOfficeId"];
        var section = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M1}", ct))!;
        Assert.All(section["payors"]!["items"]!.AsArray(), p => Assert.Equal(office, (string?)p!["billingOfficeId"]));

        // Canceled and generated again: the new Pre-bill doesn't answer for a real line of the old one.
        var version = (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["version"]!;
        await s.Admin.PostAsJsonAsync($"/api/prebills/{prebill}/cancel", new { version, reason = "Gerar de novo" }, ct).OkAsync(ct);
        var again = await BatchAsync(s, (string)(await s.Admin.OwnArrangementAsync(s.M1, ct))["id"]!);
        Assert.NotEqual(prebill, again);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/prebills/{again}/lines/{first}/history", ct)).StatusCode);
    }

    private const string ManyBudget = "POST /api/prebills/{id}/review (200 lines, one section)";

    private static Dictionary<string, int> Versions(string matter, int version) => new() { [matter] = version };

    /// <summary>
    /// Owner decision 2026-12-04 (§3.2, example 13): flows read every Profile a User holds, acting and seeing only the Active one. Carla holds
    /// Somente consulta (active) and Sócio revisor: she is put in M1's flow but has no *Minhas revisões* until she switches. When Sócio revisor
    /// then loses "Revisar pré-faturas dos meus casos" (keeping Ver pré-faturas), her line edits are refused with <c>review-not-permitted</c>
    /// and her section instructions with 403.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_reviewer_acts_only_with_a_reviewing_active_Profile()
    {
        var s = await SetupAsync("pr_edits_profiles");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var carla = s.As("carla.partner");
        await WorkGroupTeam.GiveAsync(s.Admin, [BuiltInProfiles.ReadOnly, BuiltInProfiles.Partner], ["carla.partner"], ct);
        var readOnly = await WorkGroupTeam.ProfileIdAsync(s.Admin, BuiltInProfiles.ReadOnly, ct);
        var partner = await WorkGroupTeam.ProfileIdAsync(s.Admin, BuiltInProfiles.Partner, ct);
        (await carla.PutAsJsonAsync("/api/me/active-profile", new { profileId = readOnly }, ct)).EnsureSuccessStatusCode();

        var prebill = await GenerateAsync(s);
        var sections = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", ct))!["items"]!.AsArray();
        Assert.Equal(s.Carla, (string?)sections.First(x => (string)x!["matterId"]! == s.M1)!["review"]!["reviewerId"]);
        async Task<int> MineAsync() => (await carla.GetFromJsonAsync<JsonObject>("/api/prebills?tab=mine-to-review", ct))!["items"]!.AsArray().Count;
        Assert.Equal(0, await MineAsync());

        (await carla.PutAsJsonAsync("/api/me/active-profile", new { profileId = partner }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(1, await MineAsync());
        var (first, second) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        var v1 = await VersionAsync(s.Admin, prebill, s.M1);
        await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1), minutes = 30 }, HttpStatusCode.OK);

        await WorkGroupTeam.ChangeAsync(s.Admin, BuiltInProfiles.Partner, [Permissions.PrebillsView], [Permissions.PrebillsReviewOwn], ct);
        var refused = await ReviewAsync(carla, prebill,
            new { action = "set-billable-time", lineIds = new[] { second }, sectionVersions = Versions(s.M1, v1 + 1), minutes = 30 }, HttpStatusCode.OK);
        Assert.Equal(PrebillSectionReview.ReviewNotPermitted, (string)refused["results"]![0]!["code"]!);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await carla.PostAsJsonAsync($"/api/prebills/{prebill}/instructions", new { level = "Matter", matterId = s.M1, text = "Ver honorários" }, ct)).StatusCode);
        Assert.Equal(0, await MineAsync());
    }

    /// <summary>
    /// The filtered totals and lines follow the real acts (prebill-review-ux-v2 §11; #327 review): a review edit and an instruction
    /// each bump their section's version, so the cached totals of a filter change at once; "Editado no campo" over several fields is
    /// one condition (any of them with <c>in</c>, none of them with <c>notIn</c>) whatever the filter's E or OU.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Filtered_totals_follow_review_edits_and_instructions()
    {
        var s = await SetupAsync("pr_filtered");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var (first, _) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        async Task<int> Rows(string filter) =>
            (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines/summary?{filter}", ct))!["rows"]!;

        // Six lines of 60 minutes: none under 45 minutes, none with an instruction, none edited.
        Assert.Equal((0, 0, 0, 6), (await Rows("f=billableMinutes:lt:45"), await Rows("f=instruction:eq:true"),
            await Rows("f=changedFields:in:billableMinutes,day"), await Rows("f=changedFields:notIn:billableMinutes,day")));

        // A review edit: the cached totals of the same filter change at once.
        var v1 = await VersionAsync(s.Admin, prebill, s.M1);
        await ReviewAsync(carla, prebill, new { action = "set-billable-time", lineIds = new[] { first }, sectionVersions = Versions(s.M1, v1), minutes = 30 }, HttpStatusCode.OK);
        Assert.Equal(1, await Rows("f=billableMinutes:lt:45"));

        // One condition over the bit mask, whatever the join: in = edited in any of them; notIn = in none of them.
        Assert.Equal(1, await Rows("f=changedFields:in:billableMinutes,day"));
        Assert.Equal(1, await Rows("f=changedFields:in:day,billableMinutes&f=day:eq:1999-01-01&join=or"));
        Assert.Equal(0, await Rows("f=changedFields:in:billableMinutes,day&f=day:eq:1999-01-01"));
        Assert.Equal(5, await Rows("f=changedFields:notIn:billableMinutes,day"));
        Assert.Equal(5, await Rows("f=changedFields:notIn:billableMinutes,day&f=day:eq:1999-01-01&join=or"));
        Assert.Equal(6, await Rows("f=changedFields:notIn:narrative,day"));

        // An instruction on the line: its section's version moves, so "with an instruction" counts it.
        var url = $"/api/prebills/{prebill}/instructions";
        using (var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new { level = "Line", lineIds = new[] { first }, text = "Conferir horas" }) })
        {
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var created = await s.Admin.SendAsync(request, ct);
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(ct));
        }

        Assert.Equal(1, await Rows("f=instruction:eq:true"));
    }

    /// <summary>
    /// The line's mirror of its Time Entry's facts (ux-v2 §11 "The Time Entry's facts", step 8b2a) equals the entry after generation,
    /// after every review act that changes one of them and after the section's Billing Review by Conclude; Time Approval can't change a
    /// pre-billed entry, so it can't diverge. The new fields filter by the mirror, and a Pre-bill generated before it refuses them.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task The_lines_mirror_their_entries_facts_through_every_act()
    {
        var s = await SetupAsync("pr_mirror");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var (first, second) = await TwoLinesAsync(s.Admin, prebill, s.M1);
        async Task<int> Rows(string filter) =>
            (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines/summary?{filter}", ct))!["rows"]!;
        async Task Act(object body) => await ReviewAsync(carla, prebill, body, HttpStatusCode.OK);

        // Generation: every line carries its entry's facts, and the Pre-bill says so.
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        Assert.True((bool)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["lineFacts"]!);
        Assert.Equal((6, 6, 0, 6), (await Rows($"f=workedBy:in:{s.Worker}"), await Rows($"f=activityType:in:{s.Activity}"),
            await Rows("f=productiveMinutes:lt:45"), await Rows("f=billingReviewed:eq:false")));

        // Each act that changes a mirrored fact, then the mirror is compared with the entries again.
        await Act(new { action = "set-activity-type", lineIds = new[] { first }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), activityTypeId = s.Courtesy });
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        await Act(new { action = "set-productive-time", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)), minutes = 30 });
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        await Act(new { action = "mark-reviewed", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)) });
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        Assert.Equal((1, 1, 1, 5), (await Rows($"f=activityType:in:{s.Courtesy}"), await Rows("f=productiveMinutes:lt:45"),
            await Rows("f=billingReviewed:eq:true"), await Rows("f=billingReviewed:eq:false")));
        await Act(new { action = "undo-review", lineIds = new[] { second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)) });
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        await Act(new { action = "restore-original", lineIds = new[] { first, second }, sectionVersions = Versions(s.M1, await VersionAsync(s.Admin, prebill, s.M1)) });
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        Assert.Equal(0, await Rows("f=productiveMinutes:lt:45"));

        // Time Approval refuses a pre-billed entry: the copy taken at generation stays true.
        await using (var scope = s.Scope())
        {
            var source = (await LineAsync(s, first)).SourceId;
            var entry = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().FirstAsync(e => e.Id == source, ct);
            using var refused = await s.Admin.PostAsJsonAsync($"/api/time-entries/{entry.Id}/approval", new { action = entry.ApprovalStatus == ApprovalStatus.Approved ? "Undo" : "Approve", version = entry.Version }, ct);
            var text = await refused.Content.ReadAsStringAsync(ct);
            Assert.False(refused.IsSuccessStatusCode, text);
            Assert.Contains("entry-locked", text, StringComparison.Ordinal);
        }

        // Conclude marks the section's entries Reviewed in Time & Expense; the lines' review state follows in the same transaction.
        await PostOkAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { contentVersion = await VersionAsync(s.Admin, prebill, s.M1) });
        Assert.Empty(await MirrorDriftAsync(s, prebill));
        Assert.Equal(2, await Rows($"f=billingReviewed:eq:true"));
        var approved = await Rows("f=approval:in:Approved");
        Assert.Equal(6, approved + await Rows("f=approval:notIn:Approved"));
        Assert.Equal(approved, await Rows("f=approval:in:Rejected,Approved"));

        // A Pre-bill generated before the lines kept the facts refuses those fields with a reason (422); the others still filter.
        await using (var scope = s.Scope())
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Prebills.Where(p => p.Id == prebill).ExecuteUpdateAsync(u => u.SetProperty(p => p.LineFacts, false), ct);
        }

        foreach (var url in new[] { $"/api/prebills/{prebill}/lines/summary?f=billingReviewed:eq:false", $"/api/prebills/{prebill}/lines?matterId={s.M1}&f=approval:in:Approved",
            $"/api/prebills/{prebill}/lines?matterId={s.M1}&sort=productiveMinutes" })
        {
            using var old = await s.Admin.GetAsync(url, ct);
            var text = await old.Content.ReadAsStringAsync(ct);
            Assert.True(old.StatusCode == HttpStatusCode.UnprocessableEntity && text.Contains(PrebillService.LineFactsMissing, StringComparison.Ordinal), $"{url}: {(int)old.StatusCode} {text}");
        }

        Assert.Equal(6, await Rows("f=billableMinutes:gt:0"));
        Assert.Equal("invalid-filter", (string)(await (await s.Admin.GetAsync($"/api/prebills/{prebill}/lines/summary?f=approval:in:Maybe", ct)).Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]![0]!["code"]!);
    }

    /// <summary>The time lines whose mirrored facts differ from their Time Entry's (ux-v2 §11, step 8b2a): their entry ids.</summary>
    private static async Task<List<Guid>> MirrorDriftAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Scope();
        var lines = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebill && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee))
            .Select(l => new { l.SourceId, l.WorkedById, l.ActivityTypeId, l.ProductiveMinutes, l.ReviewState }).ToListAsync(s.Ct);
        Assert.NotEmpty(lines);
        var ids = lines.Select(l => l.SourceId).ToList();
        var entries = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, s.Ct);
        return [.. lines.Where(l => entries[l.SourceId] is var e && (l.WorkedById != e.ProfessionalId || l.ActivityTypeId != e.ActivityTypeId
            || l.ProductiveMinutes != (e.ProductiveMinutesSet ?? e.WorkedMinutes) || l.ReviewState != $"{e.ApprovalStatus}/{e.BillingReviewStatus}")).Select(l => l.SourceId)];
    }

    private static async Task PostOkAsync(HttpClient client, string url, object body)
    {
        using var response = await client.PostAsJsonAsync(url, body, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    private static async Task<JsonObject> ReviewAsync(HttpClient client, Guid prebill, object body, HttpStatusCode expected, string? key = null, string? budget = null)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        var response = budget is null ? await client.SendAsync(request, ct) : await client.MeasuredAsync(budget, request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? [] : JsonNode.Parse(text)!.AsObject();
    }

    private static async Task<int> VersionAsync(HttpClient client, Guid prebill, string matter) =>
        (int)(await client.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", TestContext.Current.CancellationToken))!["items"]!.AsArray()
            .First(x => (string)x!["matterId"]! == matter)!["review"]!["contentVersion"]!;

    private static async Task<(string, string)> TwoLinesAsync(HttpClient client, Guid prebill, string matter)
    {
        var items = (await client.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines?matterId={matter}&kind=Time", TestContext.Current.CancellationToken))!["items"]!.AsArray();
        Assert.Equal(2, items.Count);
        return ((string)items[0]!["id"]!, (string)items[1]!["id"]!);
    }

    private static async Task<PrebillLine> LineAsync(Setup s, string id)
    {
        await using var scope = s.Scope();
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking().FirstAsync(l => l.Id == Guid.Parse(id), s.Ct);
    }

    private static async Task<decimal> GrossAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Scope();
        return (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct)).FeesGross;
    }

    private static Task<decimal> SummaryAgreesAsync(Setup s, Guid prebill) => PrebillSummaryChecks.AgreesAsync(s.Admin, s.Scope, prebill, s.Ct);

    private static async Task<LayerDrift> DriftAsync(Setup s, Guid prebillId)
    {
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.MathTerms, p.ArrangementId }).FirstAsync(s.Ct);
        return await scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>()
            .WriteAsync(prebillId, header.ArrangementId, PrebillMathTerms.FromJson(header.MathTerms!), write: false, "test", DateTimeOffset.UtcNow, s.Ct);
    }

    /// <summary>One arrangement covering M1-M3, two entries on each, and its Pre-bill.</summary>
    private static async Task<Guid> GenerateAsync(Setup s, int moreOnM1 = 0)
    {
        var ct = s.Ct;
        var arrangement = await s.Admin.OwnArrangementAsync(s.M1, ct);
        var id = (string)arrangement["id"]!;
        foreach (var other in new[] { s.M2, s.M3 })
        {
            await s.Admin.PostAsJsonAsync($"/api/matters/{other}/billing-coverage/move", new { itemKind = "Fees", arrangementId = id, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
                .OkAsync(ct);
        }

        foreach (var matter in new[] { s.M1, s.M2, s.M3 })
        {
            foreach (var day in new[] { "2026-10-05", "2026-10-06" })
            {
                await s.Admin.PostAsJsonAsync("/api/time-entries",
                    new { professionalId = s.Worker, matterId = matter, activityTypeId = s.Activity, workedOn = day, minutes = 60, narrative = "Pesquisa fictícia", billable = true }, ct)
                    .OkAsync(ct, HttpStatusCode.Created);
            }
        }

        // More 30-minute entries on M1, spread over October (at most 4 h a day): one section of many lines.
        for (var n = 0; n < moreOnM1; n++)
        {
            await s.Admin.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = s.Worker,
                matterId = s.M1,
                activityTypeId = s.Activity,
                workedOn = $"2026-10-{n % 28 + 1:00}",
                minutes = 30,
                narrative = "Pesquisa fictícia",
                billable = true,
            }, ct).OkAsync(ct, HttpStatusCode.Created);
        }

        return await BatchAsync(s, id);
    }

    /// <summary>Runs a batch for the arrangement up to October and returns the Pre-bill it generated.</summary>
    private static async Task<Guid> BatchAsync(Setup s, string id)
    {
        var ct = s.Ct;
        var batch = (string)(await s.Admin.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { id }, feesTo = "2026-10-31" }, ct).OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
        var runner = s.Factory.Services.GetRequiredService<JobRunner>();
        for (var pass = 0; pass < 50; pass++)
        {
            await runner.StartDueAsync([s.Tenant], ct);
            await runner.DrainAsync();
            if ((string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["state"]! == "Finished")
            {
                var items = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray();
                return Guid.Parse((string)items.First(p => (string?)p!["state"] != "Canceled")!["id"]!); // the live one, after a cancel
            }

            await Task.Delay(100, ct);
        }

        Assert.Fail($"Batch {batch} did not finish.");
        return default;
    }

    private static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private async Task<Setup> SetupAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        var office = await StaffReferences.OfficeAsync(api);
        var group = await StaffReferences.PracticeGroupAsync(api);
        var n = 0;
        async Task<string> ProfessionalAsync(string name, string initials, string? login, string? category = null)
        {
            n++;
            var person = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = Cpf(n) }, ct), ct);
            return await Id(api.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials,
                startedOn = "2024-01-02",
                login,
                period = new { officeId = office, practiceGroupId = group, categoryId = category ?? sr, partner = true, dailyHours = 8m },
            }, ct), ct);
        }

        var worker = await ProfessionalAsync("Carlos Fictício", "CF", null);
        var carla = await ProfessionalAsync("Carla Fictícia", "CA", "carla.partner");
        var bruno = await ProfessionalAsync("Bruno Fictício", "BR", "bruno.lawyer");
        var marina = await ProfessionalAsync("Marina Fictícia", "MA", "marina.manager");
        var xavier = await ProfessionalAsync("Xavier Fictício", "XV", null);
        var diego = await ProfessionalAsync("Diego Fictício", "DG", "diego.billing");
        var junior = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "JR", name = "Júnior" }, ct), ct);
        var novice = await ProfessionalAsync("Nina Fictícia", "NI", null, junior); // a Category without a rate in the table
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Partner, ["carla.partner"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Lawyer, ["bruno.lawyer", "marina.manager", "gabi.paralegal"], ct);
        // This firm's lawyers review their Matters on Pre-bills (the built-in Advogado doesn't, owner decision 2026-12-04).
        await WorkGroupTeam.ChangeAsync(api, BuiltInProfiles.Lawyer, [Permissions.PrebillsReviewOwn], null, ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.BillingClerk, ["diego.billing"], ct);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05", responsiblePartnerId = carla }, ct), ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05", responsiblePartnerId = bruno }, ct), ct);
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new
        {
            officeId = await StaffReferences.OfficeAsync(api),
            clientId = client,
            title = "Tributário Fictício",
            openedOn = "2026-01-05",
            // Flow (Matter Reviewer, Responsible Partner, Other Reviewers; owner decision 2026-12-05): Marina → Bruno → (Xavier) → Carla.
            responsiblePartnerId = bruno,
            reviewerProfessionalId = marina,
            otherReviewerIds = new[] { xavier, carla },
        }, ct), ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        var courtesy = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Cortesia", zeroesBillableTime = true }, ct), ct);
        return new Setup(baseFactory, factory, api, ct, tenant, m1, m2, m3, worker, carla, bruno, marina, xavier, diego, activity, novice, courtesy);
    }

    private static string Cpf(int n)
    {
        var digits = $"{n + 300:D3}{n + 410:D3}{n + 520:D3}".Select(c => c - '0').ToList();
        for (var round = 0; round < 2; round++)
        {
            var sum = digits.Select((d, i) => d * (digits.Count + 1 - i)).Sum();
            var check = sum * 10 % 11;
            digits.Add(check == 10 ? 0 : check);
        }

        return string.Concat(digits);
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Admin, CancellationToken Ct, string Tenant, string M1, string M2, string M3,
        string Worker, string Carla, string Bruno, string Marina, string Xavier, string Diego, string Activity, string Novice, string Courtesy) : IAsyncDisposable
    {
        public AsyncServiceScope Scope() => Factory.Services.CreateTenantScope(Tenant);

        public HttpClient As(string login) => Factory.CreateClient().As(login, Tenant, "user");

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
