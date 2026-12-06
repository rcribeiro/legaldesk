using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// <i>Reemitir</i>, <i>Cancelar e corrigir</i> and <i>Cancelar e liberar lançamentos</i>, plan step 7 (docs/specs/invoices.md §3.7, §3.7.5):
/// the new number from the same series and nothing reused or skipped (also when a reissue fails after its take, or meets an issue of the
/// same office), the Payor's current data, the item-status round trip (<c>billed</c> → <c>on-prebill</c> → <c>billed</c>; <c>released</c>),
/// the Cap Ledger's <c>Unconsume</c>, <c>carried-balance-used</c>, <c>items-still-marking</c>, Permissions and the query budgets.
/// Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class InvoiceCancelTests(DatabaseFixture database)
{
    private const string ReissueBudget = "POST /api/invoices/{id}/reissue";
    private const string CorrectBudget = "POST /api/prebills/{id}/invoices/cancel-and-correct";
    private const string ReleaseBudget = "POST /api/prebills/{id}/invoices/cancel-and-release";
    private const string PreviewBudget = "GET /api/invoices/{id}/reissue-preview";

    [Fact]
    [QueryBudget(ReissueBudget)]
    public async Task Reemitir_cancels_the_invoice_and_issues_the_next_number_of_its_series_with_the_same_issuance_and_amounts()
    {
        await using var s = await SetupAsync(database, "ic_reissue");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Reemissão Fictícia"));
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, prebill)).Single().Id);
        Assert.Equal(1001L, (long)old["invoice"]!["number"]!);

        // Refused while the entries are still being marked billed (§3.7.5 (ix)); then reissued.
        Assert.Equal(DraftInvoiceIssuer.ItemsStillMarking, await ConflictAsync(diego, Reissue(old), new { version = Version(old), reason = "Endereço novo" }));
        await MarkedAsync(s);
        var reissued = await PostAsync(diego, Reissue(old), new { version = Version(old), reason = "Endereço novo" }, HttpStatusCode.OK, ReissueBudget);

        Assert.Equal(1002L, (long)reissued["invoice"]!["number"]!);
        Assert.Equal((string)old["invoice"]!["id"]!, (string)reissued["replaces"]!["id"]!);
        Assert.Equal((string)old["invoice"]!["net"]!.ToJsonString(), (string)reissued["invoice"]!["net"]!.ToJsonString());
        Assert.Equal("2027-01-05", (string)reissued["invoice"]!["issueDate"]!);
        var canceled = await InvoiceAsync(diego, (string)old["invoice"]!["id"]!);
        Assert.Equal(("Canceled", "Reissued", "Endereço novo"), ((string)canceled["invoice"]!["state"]!, (string)canceled["cancelWay"]!, (string)canceled["cancelReason"]!));
        Assert.Equal((string)reissued["invoice"]!["id"]!, (string)canceled["replacedBy"]!["id"]!);

        // The same Issuance and Payor position; the Pre-bill stays Faturada and no item-status generation starts.
        var rows = await InvoicesAsync(s, prebill);
        Assert.Equal(2, rows.Count);
        Assert.Single(rows.Select(r => r.IssuanceId).Distinct());
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        Assert.Equal((1, 1), await GenerationAsync(s, prebill));
        var history = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{reissued["invoice"]!["id"]}/history", s.Ct))!["items"]!.AsArray();
        Assert.Contains(history, e => (string)e!["kind"]! == "Reissued");

        // Only an issued Invoice is reissued.
        Assert.Equal("invalid-state", await ConflictAsync(diego, Reissue(canceled), new { version = Version(canceled), reason = "De novo" }));
    }

    [Fact]
    public async Task Reemitir_recomputes_or_takes_the_typed_due_date_and_refuses_a_payor_that_changed()
    {
        await using var s = await SetupAsync(database, "ic_due");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Vencimento Fictício"));
        await MarkedAsync(s);
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, prebill)).Single().Id);

        Assert.Equal("due-date-before-issue", await ProblemAsync(diego, Reissue(old), new { version = Version(old), reason = "Prazo", dueDate = "2027-01-04" }));
        var typed = await PostAsync(diego, Reissue(old), new { version = Version(old), reason = "Prazo", dueDate = "2027-02-26" }, HttpStatusCode.OK);
        Assert.Equal("2027-02-26", (string)typed["invoice"]!["dueDate"]!);

        // Recomputed from the Payment Terms on the new issue date when none is typed.
        var recomputed = await PostAsync(diego, Reissue(typed), new { version = Version(typed), reason = "Prazo de novo" }, HttpStatusCode.OK);
        Assert.Equal((string)old["invoice"]!["dueDate"]!, (string)recomputed["invoice"]!["dueDate"]!);

        // The Payor is now another Person, or no longer on the arrangement (set behind the API): Cancelar e corrigir instead.
        var id = Guid.Parse((string)recomputed["invoice"]!["id"]!);
        await SetInvoiceAsync(s, id, personId: Guid.NewGuid());
        Assert.Equal(InvoiceCancelService.PayorPersonChanged, await ProblemAsync(diego, Reissue(recomputed), new { version = Version(recomputed), reason = "Outra pessoa" }));
        await SetInvoiceAsync(s, id, payorId: Guid.NewGuid());
        Assert.Equal(InvoiceCancelService.PayorRemoved, await ProblemAsync(diego, Reissue(recomputed), new { version = Version(recomputed), reason = "Sem pagador" }));
        Assert.Equal(1004L, await NextNumberAsync(s));
    }

    [Fact]
    public async Task A_reissue_that_fails_after_its_take_keeps_no_number_and_two_reissues_of_one_invoice_leave_one_winner()
    {
        await using var s = await SetupAsync(database, "ic_take");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Numeração Fictícia"));
        await MarkedAsync(s);
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, prebill)).Single().Id);

        s.Checkpoints.At = (point, _) => point == IssueCheckpoint.ReissueAfterSave ? throw new InvalidOperationException("Synthetic failure after the save.") : Task.CompletedTask;
        using (var request = new HttpRequestMessage(HttpMethod.Post, Reissue(old)) { Content = JsonContent.Create(new { version = Version(old), reason = "Falha" }) })
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await diego.SendAsync(request, s.Ct)).StatusCode);
        }

        Assert.Equal(1002L, await NextNumberAsync(s));
        Assert.Single(await InvoicesAsync(s, prebill));

        // Two at once: the first holds the series after its take; the second waits for the Invoice, then finds it changed.
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        s.Checkpoints.At = async (point, _) =>
        {
            if (point == IssueCheckpoint.ReissueAfterTake && held.TrySetResult())
            {
                await release.Task;
            }
        };
        var first = PostAsync(diego, Reissue(old), new { version = Version(old), reason = "Primeira" }, HttpStatusCode.OK);
        await held.Task.WaitAsync(TimeSpan.FromSeconds(30), s.Ct);
        var second = diego.PostAsJsonAsync(Reissue(old), new { version = Version(old), reason = "Segunda" }, s.Ct);
        await Task.Delay(500, s.Ct);
        release.SetResult();
        var won = await first;
        var lost = await second;
        Assert.Equal(HttpStatusCode.Conflict, lost.StatusCode);
        Assert.Equal(1002L, (long)won["invoice"]!["number"]!);
        Assert.Equal(1003L, await NextNumberAsync(s));
        s.Checkpoints.At = null;
    }

    [Fact]
    public async Task A_reissue_meeting_an_issue_of_the_same_office_waits_and_both_take_contiguous_numbers()
    {
        await using var s = await SetupAsync(database, "ic_concurrent");
        var diego = s.As("diego.billing");
        var first = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Primeira Fictícia"));
        await MarkedAsync(s);
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, first)).Single().Id);
        var second = (await GenerateAsync(s, [await TimeArrangementAsync(s, "Segunda Fictícia")]))[0];
        await ConcludeAllAsync(s, second);
        await PostAsync(diego, $"/api/prebills/{second}/forward", new { version = await VersionAsync(s, second), document = "invoice" }, HttpStatusCode.OK);

        // The issue commit holds the office's series after its take; the reissue waits on that row, then takes the next number.
        var held = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        s.Checkpoints.At = async (point, id) =>
        {
            if (point == IssueCheckpoint.AfterTake && id == second && held.TrySetResult())
            {
                await release.Task;
            }
        };
        await IssueAsync(diego, second, "invoice");
        var job = RunJobsAsync(s);
        await held.Task.WaitAsync(TimeSpan.FromSeconds(30), s.Ct);
        var reissue = PostAsync(diego, Reissue(old), new { version = Version(old), reason = "Concorrente" }, HttpStatusCode.OK);
        await Task.Delay(500, s.Ct);
        Assert.False(reissue.IsCompleted);
        release.SetResult();
        await job;
        var reissued = await reissue;
        s.Checkpoints.At = null;

        var numbers = (await InvoicesAsync(s, first)).Concat(await InvoicesAsync(s, second)).Select(i => i.Number).Order().ToList();
        Assert.Equal([1001L, 1002L, 1003L], numbers);
        Assert.Equal(1003L, (long)reissued["invoice"]!["number"]!);
    }

    [Fact]
    [QueryBudget(CorrectBudget)]
    public async Task Cancelar_e_corrigir_takes_the_entries_back_to_the_prebill_and_the_next_issue_replaces_each_payor_s_invoice()
    {
        await using var s = await SetupAsync(database, "ic_correct");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TwoPayorArrangementAsync(s, "Correção Fictícia"));
        var before = await InvoicesAsync(s, prebill);
        Assert.Equal(2, before.Count);
        Assert.Equal(DraftInvoiceIssuer.ItemsStillMarking, await ConflictAsync(diego, Correct(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro", instruction = "Rever horas" }));
        await MarkedAsync(s);
        Assert.All(await EntryStatesAsync(s, prebill), e => Assert.Equal(BillingStatus.Billed, e.BillingStatus));

        Assert.Equal("required", await ProblemAsync(diego, Correct(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro" }));
        var reservedBefore = await RunningSumsAsync(s);
        var view = await PostAsync(diego, Correct(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro", instruction = "Rever horas" }, HttpStatusCode.OK, CorrectBudget);
        Assert.Equal(("Adjusting", "Rever horas"), ((string)view["state"]!, (string)view["adjustInstruction"]!));
        Assert.All(await InvoicesAsync(s, prebill), i => Assert.Equal((InvoiceState.Canceled, (InvoiceCancelWay?)InvoiceCancelWay.Corrected), (i.State, i.CancelWay)));
        Assert.Equal(2, view["invoices"]!.AsArray().Count);
        Assert.Equal(reservedBefore, await RunningSumsAsync(s)); // Unconsume moves no running sum (§3.7.5)

        // Back to review waits for the entries (on-prebill, Unbilled), then the valuations thaw.
        Assert.Equal((2, 1), await GenerationAsync(s, prebill));
        Assert.Equal(DraftInvoiceIssuer.ItemsStillMarking, await ConflictAsync(diego, $"/api/prebills/{prebill}/return-to-review", new { version = await VersionAsync(s, prebill) }));
        Assert.Equal(DraftInvoiceIssuer.ItemsStillMarking, await ConflictAsync(s.Admin, $"/api/prebills/{prebill}/cancel", new { version = await VersionAsync(s, prebill), reason = "Não" }));
        await MarkedAsync(s);
        Assert.Equal((2, 2), await GenerationAsync(s, prebill));
        Assert.All(await EntryStatesAsync(s, prebill), e => Assert.Equal((BillingStatus.Unbilled, true), (e.BillingStatus, e.OnPreBill)));

        // Consume and Unconsume add up to nothing per arrangement and currency.
        Assert.All(await LedgerAsync(s, prebill), l => Assert.Equal(0m, l.Where(e => e.Kind is CapLedgerKind.Consume or CapLedgerKind.Unconsume).Sum(e => e.Amount)));

        // Reviewed, forwarded and issued again: each Payor's new Invoice replaces its cancelled one; the entries are billed again.
        // Back to review: its sections are still concluded (Revisada), as after Cancelar minuta e ajustar.
        var back = await PostAsync(diego, $"/api/prebills/{prebill}/return-to-review", new { version = await VersionAsync(s, prebill) }, HttpStatusCode.OK);
        Assert.Equal("Reviewed", (string)back["state"]!);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        await MarkedAsync(s);
        var after = await InvoicesAsync(s, prebill);
        var live = after.Where(i => i.State == InvoiceState.Issued).ToList();
        Assert.Equal(2, live.Count);
        Assert.All(live, i => Assert.Equal(before.Single(b => b.PayorPosition == i.PayorPosition).Id, i.ReplacesId));
        Assert.Equal([1001L, 1002L, 1003L, 1004L], after.Select(i => i.Number).Order().ToList());
        Assert.All(await EntryStatesAsync(s, prebill), e => Assert.Equal(BillingStatus.Billed, e.BillingStatus));
    }

    [Fact]
    [QueryBudget(ReleaseBudget)]
    public async Task Cancelar_e_liberar_cancels_the_prebill_and_releases_its_entries()
    {
        await using var s = await SetupAsync(database, "ic_release");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TwoPayorArrangementAsync(s, "Liberação Fictícia"));
        await MarkedAsync(s);
        var view = await PostAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Cliente desistiu" }, HttpStatusCode.OK, ReleaseBudget);
        Assert.Equal("Canceled", (string)view["state"]!);
        Assert.All(await InvoicesAsync(s, prebill), i => Assert.Equal((InvoiceState.Canceled, (InvoiceCancelWay?)InvoiceCancelWay.Released), (i.State, i.CancelWay)));
        // A released Pre-bill leaves nothing in the ledger: reservation, carry and consumption each net to zero.
        Assert.All(await LedgerAsync(s, prebill), l =>
        {
            Assert.Equal(0m, l.Where(e => e.Kind is CapLedgerKind.Reserve or CapLedgerKind.Release).Sum(e => e.Amount));
            Assert.Equal(0m, l.Where(e => e.Kind is CapLedgerKind.Carry or CapLedgerKind.Draw).Sum(e => e.Amount));
            Assert.Equal(0m, l.Where(e => e.Kind is CapLedgerKind.Consume or CapLedgerKind.Unconsume).Sum(e => e.Amount));
        });
        await MarkedAsync(s);
        Assert.All(await EntryStatesAsync(s, prebill), e => Assert.Equal((BillingStatus.Unbilled, false), (e.BillingStatus, e.OnPreBill)));

        // Nothing left to cancel; the Cap Ledger's running sums still match its rows (the nightly check finds nothing).
        Assert.Equal("invalid-state", await ConflictAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = new[] { Guid.NewGuid() }, reason = "De novo" }));
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        foreach (var arrangement in await db.Arrangements.AsNoTracking().ToListAsync(s.Ct))
        {
            var rows = await db.CapLedger.AsNoTracking().Where(e => e.ArrangementId == arrangement.Id).ToListAsync(s.Ct);
            Assert.Equal(arrangement.CapReserved, rows.Where(e => e.Kind is CapLedgerKind.Reserve or CapLedgerKind.Release).Sum(e => e.Amount));
            Assert.Equal(arrangement.CarriedBalance, rows.Where(e => e.Kind is CapLedgerKind.Carry or CapLedgerKind.Draw).Sum(e => e.Amount));
        }
    }

    [Fact]
    public async Task A_cancel_is_refused_while_issued_prebills_draw_on_the_balance_this_one_carried_forward_whatever_their_number()
    {
        await using var s = await SetupAsync(database, "ic_carried");
        var diego = s.As("diego.billing");
        var arrangement = await TimeArrangementAsync(s, "Saldo Fictício");
        // The drawer is issued first (a lower number): it is still named (the balance went negative once a drawer in review was issued).
        var later = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Anterior Fictícia"));
        await MarkedAsync(s);
        var prebill = await IssuedAsync(s, diego, arrangement);
        await MarkedAsync(s);
        var reviewing = (await GenerateAsync(s, [await TimeArrangementAsync(s, "Em Revisão Fictícia")]))[0];

        // The carry and the draws written behind the API (a per-invoice cap's balance, billing-methods-m3.md §3.5), the running sum with them:
        // 500 carried, 200 drawn by an issued later Pre-bill, 400 by one still in review: -100.
        Guid laterDraw;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var id = Guid.Parse(arrangement);
            var draw = CapLedgerEntry.Create(id, later, CapLedgerKind.Draw, -200m, "BRL", "system", Now.AddMinutes(1));
            laterDraw = draw.Id;
            db.CapLedger.AddRange(CapLedgerEntry.Create(id, prebill, CapLedgerKind.Carry, 500m, "BRL", "system", Now), draw,
                CapLedgerEntry.Create(id, reviewing, CapLedgerKind.Draw, -400m, "BRL", "system", Now.AddMinutes(2)));
            await db.SaveChangesAsync(s.Ct);
            await db.Arrangements.Where(a => a.Id == id).ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, -100m), s.Ct);
        }

        // Counting issued Pre-bills only (owner, B4 (c)): 500 - 200 = 300 left, below the 500 given back; only the issued one is named.
        var body = await PostAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro" }, HttpStatusCode.Conflict);
        Assert.Equal(InvoiceCancelService.CarriedBalanceUsed, (string)body["code"]!);
        var number = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{later}", s.Ct))!["number"]!.ToString();
        Assert.Equal((number, "0"), ((string)body["params"]!["prebills"]!, (string)body["params"]!["more"]!));
        Assert.Equal(InvoiceCancelService.CarriedBalanceUsed,
            await ConflictAsync(diego, Correct(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro", instruction = "Corrigir" }));
        Assert.All(await InvoicesAsync(s, prebill), i => Assert.Equal(InvoiceState.Issued, i.State));

        // Without the issued draw, the balance counting issued Pre-bills is 500. The one in review: Cancelar e corrigir keeps the carry
        // and goes through; Cancelar e liberar would leave its draw unbacked and is refused naming it until 7d flags and clamps it (§3.7.5 (vii)).
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.CapLedger.Where(e => e.Id == laterDraw).ExecuteDeleteAsync(s.Ct);
            await db.Arrangements.Where(a => a.Id == Guid.Parse(arrangement)).ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 100m), s.Ct);
        }

        var interim = await PostAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro" }, HttpStatusCode.Conflict);
        var reviewingNumber = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{reviewing}", s.Ct))!["number"]!.ToString();
        Assert.Equal((InvoiceCancelService.CarriedBalanceUsed, reviewingNumber), ((string)interim["code"]!, (string)interim["params"]!["prebills"]!));
        await PostAsync(diego, Correct(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro", instruction = "Corrigir" }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_carried_balance_counts_issued_prebills_and_the_preload_and_never_a_drawer_still_being_reviewed()
    {
        await using var s = await SetupAsync(database, "ic_issued_only");
        var diego = s.As("diego.billing");
        var arrangement = await TimeArrangementAsync(s, "Só Faturadas Fictícia");
        var prebill = await IssuedAsync(s, diego, arrangement);
        await MarkedAsync(s);
        var later = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Faturada B Fictícia"));
        await MarkedAsync(s);
        var another = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Faturada D Fictícia"));
        await MarkedAsync(s);
        var adjusting = (await GenerateAsync(s, [await TimeArrangementAsync(s, "Em Ajuste Fictícia")]))[0];

        // This Pre-bill carried 500; the Pre-load carried 300 (no Pre-bill: issued in the legacy); B and D, issued, drew 600 and 100; C, Em
        // ajuste, drew 1.000. Running balance -900; counting issued only, 100: giving back 500 is refused, B and D named.
        var id = Guid.Parse(arrangement);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            db.CapLedger.AddRange(
                CapLedgerEntry.Create(id, null, CapLedgerKind.Carry, 300m, "BRL", "preload", Now, ("SISJURI", "SALDO-1")),
                CapLedgerEntry.Create(id, prebill, CapLedgerKind.Carry, 500m, "BRL", "system", Now),
                CapLedgerEntry.Create(id, later, CapLedgerKind.Draw, -600m, "BRL", "system", Now),
                CapLedgerEntry.Create(id, another, CapLedgerKind.Draw, -100m, "BRL", "system", Now),
                CapLedgerEntry.Create(id, adjusting, CapLedgerKind.Draw, -1000m, "BRL", "system", Now));
            await db.SaveChangesAsync(s.Ct);
            await db.Prebills.Where(p => p.Id == adjusting).ExecuteUpdateAsync(u => u.SetProperty(p => p.State, PrebillState.Adjusting), s.Ct);
            await db.Arrangements.Where(a => a.Id == id).ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, -900m), s.Ct);

            // Named in number order, at most the limit, the rest counted ("e mais N").
            var row = await db.Prebills.AsNoTracking().FirstAsync(p => p.Id == prebill, s.Ct);
            var moved = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == prebill).ToListAsync(s.Ct);
            var numbers = await db.Prebills.AsNoTracking().Where(p => p.Id == later || p.Id == another).OrderBy(p => p.Number).Select(p => p.Number).ToListAsync(s.Ct);
            var one = await CarriedBalanceRule.RefusedByAsync(db, row, moved, InvoiceCancelWay.Released, s.Ct, namedMax: 1);
            Assert.Equal((true, 1), (one.Refused, one.More));
            Assert.Equal([numbers[0]], one.Named);
            var all = await CarriedBalanceRule.RefusedByAsync(db, row, moved, InvoiceCancelWay.Released, s.Ct);
            Assert.Equal(numbers, all.Named);
            Assert.Equal(0, all.More);
        }

        Assert.Equal(InvoiceCancelService.CarriedBalanceUsed,
            await ConflictAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro" }));

        // Another 400 carried by the Pre-load covers it (issued balance 500): C's draw in Em ajuste does not count. Cancelar e corrigir goes
        // through; Cancelar e liberar is refused naming C until 7d flags and clamps it (interim (a)).
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            db.CapLedger.Add(CapLedgerEntry.Create(id, null, CapLedgerKind.Carry, 400m, "BRL", "preload", Now, ("SISJURI", "SALDO-2")));
            await db.SaveChangesAsync(s.Ct);
            await db.Arrangements.Where(a => a.Id == id).ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, -500m), s.Ct);
        }

        var interim = await PostAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro" }, HttpStatusCode.Conflict);
        var adjustingNumber = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{adjusting}", s.Ct))!["number"]!.ToString();
        Assert.Equal(adjustingNumber, (string)interim["params"]!["prebills"]!);
        await PostAsync(diego, Correct(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = await IdsAsync(s, prebill), reason = "Erro", instruction = "Corrigir" }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Each_act_needs_its_permission()
    {
        await using var s = await SetupAsync(database, "ic_permissions");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Permissão Fictícia"));
        await MarkedAsync(s);
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, prebill)).Single().Id);
        var lawyer = s.As("bruno.lawyer");
        var version = await VersionAsync(s, prebill);
        var invoiceIds = await IdsAsync(s, prebill);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync(Reissue(old), new { version = Version(old), reason = "x" }, s.Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync(Correct(prebill), new { version, invoiceIds, reason = "x", instruction = "y" }, s.Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync(Release(prebill), new { version, invoiceIds, reason = "x" }, s.Ct)).StatusCode);

        // The Administrador de faturamento holds both (InvoiceCancelPermissions); the Faturista reissued above in the other tests.
        var elisa = s.As("elisa.billingadmin");
        await PostAsync(elisa, Release(prebill), new { version, invoiceIds, reason = "Liberar" }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Reemitir_dates_forward_within_the_month_and_is_refused_into_a_new_month_keeping_no_number()
    {
        await using var s = await SetupAsync(database, "ic_dates");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Datas Fictícias"));
        await MarkedAsync(s);
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, prebill)).Single().Id);

        // Midnight passes while the reissue holds the series (the clocks move at its take): dated tomorrow, the same month.
        s.Checkpoints.At = (point, _) =>
        {
            if (point == IssueCheckpoint.ReissueAfterTake)
            {
                s.Clock.Now = s.Clock.Now.AddDays(1);
            }

            return Task.CompletedTask;
        };
        var forward = await PostAsync(diego, Reissue(old), new { version = Version(old), reason = "Virada do dia" }, HttpStatusCode.OK);
        Assert.Equal("2027-01-06", (string)forward["invoice"]!["issueDate"]!);

        // The last minute of January: the same move would date it in February, which an Invoice never is (§7 Q1 (b)); nothing kept.
        s.Clock.Now = new DateTimeOffset(2027, 2, 1, 2, 59, 0, TimeSpan.Zero); // 23:59 of 31 January in Brasília
        var next = await NextNumberAsync(s);
        Assert.Equal(DraftInvoiceIssuer.IssueDateChanged, await ConflictAsync(diego, Reissue(forward), new { version = Version(forward), reason = "Virada do mês" }));
        Assert.Equal(next, await NextNumberAsync(s));
        Assert.Equal(InvoiceState.Issued, (await InvoicesAsync(s, prebill)).Single(i => i.Id == Guid.Parse((string)forward["invoice"]!["id"]!)).State);
        s.Checkpoints.At = null;

        // A series already dated the 1st (another worker's clock ahead, within the 5 minutes of clock-ahead) while today is still the 31st:
        // the reissue is never dated into the new month from the series (B3); the preview says so and the act keeps no number.
        s.Clock.Now = new DateTimeOffset(2027, 2, 1, 2, 57, 0, TimeSpan.Zero); // 23:57 of 31 January in Brasília
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.Where(x => x.Document == SeriesDocument.Invoice)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.LastIssueDate, new DateOnly(2027, 2, 1)), s.Ct);
        }

        var forwardId = (string)forward["invoice"]!["id"]!;
        var ahead = await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{forwardId}/reissue-preview", s.Ct);
        Assert.Equal(DraftInvoiceIssuer.IssueDateChanged, (string?)ahead!["refusal"]);
        next = await NextNumberAsync(s);
        Assert.Equal(DraftInvoiceIssuer.IssueDateChanged, await ConflictAsync(diego, Reissue(forward), new { version = Version(forward), reason = "Série adiantada" }));
        Assert.Equal(next, await NextNumberAsync(s));
        s.Clock.Now = Now;
    }

    [Fact]
    [QueryBudget(PreviewBudget)]
    public async Task Reemitir_numbers_in_the_series_the_office_chooses_today()
    {
        await using var s = await SetupAsync(database, "ic_band");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Faixa Fictícia"));
        await MarkedAsync(s);
        var old = await InvoiceAsync(diego, (await InvoicesAsync(s, prebill)).Single().Id);
        Assert.Equal("Standard", (string)old["invoice"]!["seriesKind"]!);

        // The dialog's preview (owner decisions B1, B2): today's date, the due date from the current terms, the Payor unchanged.
        var preview = await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{(string)old["invoice"]!["id"]!}/reissue-preview", s.Ct);
        Assert.Equal(("2027-01-05", (string?)null), ((string)preview!["issueDate"]!, (string?)preview["refusal"]));
        Assert.Equal((string?)preview["taxIdBefore"], (string?)preview["taxIdAfter"]);
        Assert.Equal("Standard", (string)preview["seriesKind"]!);
        // As GET /api/invoices/{id}: a User who can't see the Invoice gets 404 before any Permission says 403; one who sees it without
        // invoices.reissue gets 403 (it carries a tax ID). It writes nothing: the Invoice's version and the series' next number stay.
        var oldId = (string)old["invoice"]!["id"]!;
        var bruno = s.As("bruno.lawyer");
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync($"/api/invoices/{oldId}", s.Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync($"/api/invoices/{oldId}/reissue-preview", s.Ct)).StatusCode);
        await WorkGroupTeam.GiveAsync(s.Admin, BuiltInProfiles.FinanceAdmin, ["fabio.finance"], s.Ct); // invoices.view, not invoices.reissue
        var fabio = s.As("fabio.finance");
        Assert.Equal(HttpStatusCode.OK, (await fabio.GetAsync($"/api/invoices/{oldId}", s.Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await fabio.GetAsync($"/api/invoices/{oldId}/reissue-preview", s.Ct)).StatusCode);
        var nextBefore = await NextNumberAsync(s);
        await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{oldId}/reissue-preview", s.Ct);
        Assert.Equal((Version(old), nextBefore), (Version(await InvoiceAsync(diego, Guid.Parse(oldId))), await NextNumberAsync(s)));

        // The office's fees band activated since the issue (§3.7.5 (v)): the reissue takes it.
        var standard = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/invoice-series", s.Ct))!.Single(x => (string)x!["document"]! == "Invoice")!;
        await s.Admin.PutAsJsonAsync($"/api/invoice-series/{(string)standard["id"]!}",
            new { version = (int)standard["version"]!, nextNumber = (long)standard["nextNumber"]!, lastNumber = 5000, active = true }, s.Ct).OkAsync(s.Ct);
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "FeesOnly", firstNumber = 5001 }, s.Ct)
            .OkAsync(s.Ct, HttpStatusCode.Created);
        // The preview says what the act then writes; it takes no number and dates no series.
        var seriesBefore = await SeriesStateAsync(s);
        var shown = await GetAsync(diego, $"/api/invoices/{oldId}/reissue-preview", PreviewBudget);
        Assert.Equal(seriesBefore, await SeriesStateAsync(s));
        var reissued = await PostAsync(diego, Reissue(old),
            new { version = Version(old), reason = "Faixa nova", seenTaxId = (string?)shown["taxIdAfter"], seenDueDate = (string?)shown["dueDate"] }, HttpStatusCode.OK);
        Assert.Equal(("FeesOnly", 5001L), ((string)reissued["invoice"]!["seriesKind"]!, (long)reissued["invoice"]!["number"]!));
        Assert.Equal(((string)shown["seriesKind"]!, (string)shown["issueDate"]!, (string)shown["dueDate"]!),
            ((string)reissued["invoice"]!["seriesKind"]!, (string)reissued["invoice"]!["issueDate"]!, (string)reissued["invoice"]!["dueDate"]!));

        // Deactivated again before the next reissue: an inactive band hands its Invoices to Standard (§3.3).
        var fees = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/invoice-series", s.Ct))!.Single(x => (string)x!["document"]! == "Invoice" && (string)x["kind"]! == "FeesOnly")!;
        await s.Admin.PutAsJsonAsync($"/api/invoice-series/{(string)fees["id"]!}",
            new { version = (int)fees["version"]!, nextNumber = (long)fees["nextNumber"]!, lastNumber = (long?)fees["lastNumber"], active = false }, s.Ct).OkAsync(s.Ct);
        var back = await PostAsync(diego, Reissue(reissued), new { version = Version(reissued), reason = "Faixa desativada" }, HttpStatusCode.OK);
        Assert.Equal("Standard", (string)back["invoice"]!["seriesKind"]!);
    }

    [Fact]
    public async Task A_cancel_naming_other_invoices_or_a_reissue_echoing_other_data_than_its_dialog_showed_is_stale()
    {
        await using var s = await SetupAsync(database, "ic_stale");
        var diego = s.As("diego.billing");
        var prebill = await IssuedAsync(s, diego, await TimeArrangementAsync(s, "Desatualizada Fictícia"));
        await MarkedAsync(s);
        var seen = await IdsAsync(s, prebill);
        var old = await InvoiceAsync(diego, seen[0]);

        // Reemitir echoes what its dialog showed: a tax ID or due date other than the act's is refused stale and takes no number.
        var shown = (await diego.GetFromJsonAsync<JsonObject>($"/api/invoices/{old["invoice"]!["id"]}/reissue-preview", s.Ct))!;
        var seriesBefore = await SeriesStateAsync(s);
        var dueDate = DateOnly.Parse((string)shown["dueDate"]!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("stale", await ConflictAsync(diego, Reissue(old),
            new { version = Version(old), reason = "Eco", seenTaxId = "00.000.000/0000-00", seenDueDate = (string?)shown["dueDate"] }));
        Assert.Equal("stale", await ConflictAsync(diego, Reissue(old),
            new { version = Version(old), reason = "Eco", seenTaxId = (string?)shown["taxIdAfter"], seenDueDate = dueDate.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }));
        Assert.Equal(seriesBefore, await SeriesStateAsync(s));

        // Another User reissues after this one opened the page: the cancel names the old Invoice and is refused.
        await PostAsync(diego, Reissue(old), new { version = Version(old), reason = "Outro usuário" }, HttpStatusCode.OK);
        Assert.Equal("stale", await ConflictAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), invoiceIds = seen, reason = "Erro" }));
        Assert.Equal("required", await ProblemAsync(diego, Release(prebill), new { version = await VersionAsync(s, prebill), reason = "Erro" }));
        Assert.Contains(await InvoicesAsync(s, prebill), i => i.State == InvoiceState.Issued);
    }

    [Fact]
    public void The_issue_date_rule_is_one_function_for_the_commit_and_reemitir()
    {
        var today = new DateOnly(2027, 1, 5);
        Assert.Equal(((string?)null, today), IssueDating.Check(today, [today.AddDays(-3)], today, today, today));
        Assert.Equal(((string?)DraftInvoiceIssuer.IssueDateChanged, today.AddDays(1)), IssueDating.Check(today, [today.AddDays(1)], today, today, today.AddDays(1)));
        Assert.Equal(DraftInvoiceIssuer.ClockAhead, IssueDating.Check(today, [today.AddDays(1)], today, today, today).Refusal);
        Assert.Equal(((string?)DraftInvoiceIssuer.IssueDateChanged, today), IssueDating.Check(today.AddDays(-1), [null], today, today, today));
        Assert.True(IssueDateRule.MayRedate(SeriesDocument.Invoice, today, today.AddDays(1)));
        Assert.False(IssueDateRule.MayRedate(SeriesDocument.Invoice, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 1)));
    }

    [Fact]
    public void Unconsume_moves_neither_running_sum_and_is_never_reversed()
    {
        // Apply touches only the two running sums: an uninitialised arrangement is enough to see which kinds move them.
        var arrangement = (BillingArrangement)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(BillingArrangement));
        arrangement.Apply(CapLedgerEntry.Create(Guid.NewGuid(), Guid.NewGuid(), CapLedgerKind.Consume, 300m, "BRL", "system", Now));
        arrangement.Apply(CapLedgerEntry.Create(Guid.NewGuid(), Guid.NewGuid(), CapLedgerKind.Unconsume, -300m, "BRL", "system", Now));
        Assert.Equal((0m, 0m), (arrangement.CapReserved, arrangement.CarriedBalance));
        var moved = new[] { CapLedgerEntry.Create(Guid.NewGuid(), Guid.NewGuid(), CapLedgerKind.Unconsume, -300m, "BRL", "system", Now) };
        Assert.Empty(LegalDesk.Modules.Billing.Application.CapLedgerWrites.Reversal(Guid.NewGuid(), moved, "system", Now));
    }

    private static string Reissue(JsonObject invoice) => $"/api/invoices/{invoice["invoice"]!["id"]}/reissue";

    private static string Correct(Guid prebill) => $"/api/prebills/{prebill}/invoices/cancel-and-correct";

    private static string Release(Guid prebill) => $"/api/prebills/{prebill}/invoices/cancel-and-release";

    private static async Task<List<(Guid, long, DateOnly?)>> SeriesStateAsync(Setup s)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AsNoTracking().OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.NextNumber, x.LastIssueDate }).ToListAsync(s.Ct)).Select(x => (x.Id, x.NextNumber, x.LastIssueDate)).ToList();
    }

    private static async Task<List<Guid>> IdsAsync(Setup s, Guid prebill) =>
        [.. (await InvoicesAsync(s, prebill)).Where(i => i.State == InvoiceState.Issued).Select(i => i.Id)];

    private static async Task<List<(decimal, decimal)>> RunningSumsAsync(Setup s)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().OrderBy(a => a.Id)
            .Select(a => new { a.CapReserved, a.CarriedBalance }).ToListAsync(s.Ct)).Select(a => (a.CapReserved, a.CarriedBalance)).ToList();
    }

    private static int Version(JsonObject invoice) => (int)invoice["invoice"]!["version"]!;

    private static async Task<JsonObject> InvoiceAsync(HttpClient who, object id) =>
        (await who.GetFromJsonAsync<JsonObject>($"/api/invoices/{id}", TestContext.Current.CancellationToken))!;

    private static async Task<string> ProblemAsync(HttpClient client, string path, object body) =>
        (string)(await PostAsync(client, path, body, HttpStatusCode.UnprocessableEntity))["problems"]![0]!["code"]!;

    /// <summary>A Matter of the office on its own arrangement (the Client its Payor) with three hours of time.</summary>
    private static async Task<string> TimeArrangementAsync(Setup s, string title)
    {
        var matter = await Id(s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.Client, title, openedOn = "2026-01-05", officeId = s.Office }, s.Ct), s.Ct);
        await EntriesAsync(s, matter, 3, 60);
        return (string)(await s.Admin.OwnArrangementAsync(matter, s.Ct))["id"]!;
    }

    /// <summary>The arrangement's Pre-bill, its Invoices issued from the office's invoice series (created at 1001 on first use).</summary>
    private static async Task<Guid> IssuedAsync(Setup s, HttpClient diego, string arrangement)
    {
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            if (!await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AnyAsync(x => x.Document == SeriesDocument.Invoice, s.Ct))
            {
                await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, s.Ct)
                    .OkAsync(s.Ct, HttpStatusCode.Created);
            }
        }

        var prebill = (await GenerateAsync(s, [arrangement]))[0];
        await DrainAsync(s, "valuation");
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        await IssueAsync(diego, prebill, "invoice");
        await RunJobsAsync(s);
        Assert.Equal("Invoiced", (string)(await IssueViewAsync(diego, prebill))["state"]!);
        return prebill;
    }

    /// <summary>The last act's item-status generation applied by Time &amp; Expense and recorded done by Billing (§3.4.1).</summary>
    private static async Task MarkedAsync(Setup s)
    {
        await DrainAsync(s, PrebillItemStatus.Kind);
        await DrainAsync(s, PrebillItemStatusDone.Kind);
    }

    private static async Task DrainAsync(Setup s, string kind)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<IOutboxDrain>().DrainAsync(kind, s.Ct);
    }

    private static async Task<(int Generation, int Done)> GenerationAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var p = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Prebills.AsNoTracking().SingleAsync(x => x.Id == prebill, s.Ct);
        return (p.ItemStatusGeneration, p.ItemStatusDone);
    }

    private static async Task<List<Invoice>> InvoicesAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Invoices.AsNoTracking()
            .Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).ToListAsync(s.Ct);
    }

    private static async Task<long> NextNumberAsync(Setup s)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AsNoTracking()
            .Where(x => x.Document == SeriesDocument.Invoice).Select(x => x.NextNumber).SingleAsync(s.Ct);
    }

    private static async Task SetInvoiceAsync(Setup s, Guid invoice, Guid? personId = null, Guid? payorId = null)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        if (personId is { } person)
        {
            await db.Invoices.Where(i => i.Id == invoice).ExecuteUpdateAsync(u => u.SetProperty(i => i.PersonId, person), s.Ct);
        }

        if (payorId is { } payor)
        {
            await db.Invoices.Where(i => i.Id == invoice).ExecuteUpdateAsync(u => u.SetProperty(i => i.PayorId, payor), s.Ct);
        }
    }

    private static async Task<List<IGrouping<(Guid, string), CapLedgerEntry>>> LedgerAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().CapLedger.AsNoTracking().Where(e => e.PrebillId == prebill).ToListAsync(s.Ct))
            .GroupBy(e => (e.ArrangementId, e.Currency)).ToList();
    }

    private static async Task<List<TimeEntry>> EntryStatesAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var ids = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebill && l.Kind == PrebillLineKind.Time).Select(l => l.SourceId).ToListAsync(s.Ct);
        return await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(s.Ct);
    }
}
