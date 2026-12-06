using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Documents;
using LegalDesk.Modules.Billing.Contracts.Documents;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static LegalDesk.Host.Api.Tests.DraftInvoiceHarness;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Draft Invoice and Invoice documents, plan step 5a (docs/specs/invoices.md §3.8.2-§3.8.4): the files' rows and jobs written in the
/// issue's commit, the issuer frozen there, the <c>invoice-document</c> job with the stub renderer (per-attempt keys, the attempt fence, a
/// losing attempt deleting its file, failure and its notification), the download link with the one-use token of stores that can't sign
/// links, <i>Gerar documento de novo</i>, and the Print Model's statement budget. Synthetic data only; both databases (CI).
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class InvoiceDocumentTests(DatabaseFixture database)
{
    [Fact(Timeout = 240_000)]
    [QueryBudget("GET /api/invoices/{id}/documents")]
    [QueryBudget("POST /api/invoices/{id}/documents/{documentId}/download")]
    public async Task Each_Invoice_gets_its_combined_letter_and_report_rendered_stored_and_downloaded_once_by_token()
    {
        await using var s = await SetupAsync(database, "doc_invoice");
        var ct = TestContext.Current.CancellationToken;
        await s.Admin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1001 }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var diego = s.As("diego.billing");
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await PostAsync(diego, $"/api/prebills/{prebill}/forward", new { version = await VersionAsync(s, prebill), document = "invoice" }, HttpStatusCode.OK);
        await IssueAsync(diego, prebill, "invoice");

        // Run the issue only: the commit wrote one queued combined file per Invoice, and froze each Invoice's issuer.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var request = await db.IssueRequests.AsNoTracking().Where(r => r.RequestedBy == "diego.billing").Select(r => r.Id).SingleAsync(ct);
            await UnitAsync(scope, request, 1);
        }

        List<Guid> invoiceIds;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var invoices = await db.Invoices.AsNoTracking().Where(i => i.PrebillId == prebill).OrderBy(i => i.Number).ToListAsync(ct);
            invoiceIds = invoices.Select(i => i.Id).ToList();
            Assert.Equal(2, invoices.Count);
            Assert.All(invoices, i => Assert.Contains(s.Office, i.Issuer!));
            var rows = await db.InvoiceDocuments.AsNoTracking().Where(d => invoiceIds.Contains(d.OwnerId)).ToListAsync(ct);
            Assert.Equal(2, rows.Count);
            Assert.All(rows, d =>
            {
                Assert.Equal((InvoiceDocumentPart.Combined, InvoiceDocumentState.Queued, 1, InvoiceDocumentOrigin.Platform, "pt-BR"), (d.Part, d.State, d.DocumentVersion, d.Origin, d.Language));
                Assert.Equal([InvoiceDocumentPart.Letter, InvoiceDocumentPart.Report], d.SectionList().Select(x => x.Part));
                Assert.Null(d.FileKey);
            });
        }

        await RunJobsAsync(s);
        var list = await GetAsync(diego, $"/api/invoices/{invoiceIds[0]}/documents", "GET /api/invoices/{id}/documents");
        var item = list["items"]!.AsArray().Single()!;
        Assert.Equal(("Combined", "Ready", "stub", true, true), ((string)item["part"]!, (string)item["state"]!, (string)item["renderer"]!, (bool)list["canDownload"]!, (bool)list["canRegenerate"]!));

        // The file is at its attempt's key, its hash is the row's, and it prints the Invoice's number and the Payor's share.
        InvoiceDocument ready;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            ready = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceDocuments.AsNoTracking().SingleAsync(d => d.OwnerId == invoiceIds[0], ct);
        }

        Assert.EndsWith("/v1/combined.pt-BR.a1.pdf", ready.FileKey);
        var bytes = InMemoryFileStore.Files[$"tenants/{s.Tenant}/{ready.FileKey}"];
        Assert.Equal(ready.Sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.Equal(bytes.Length, ready.SizeBytes);
        var text = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("invoice 1001", text);
        Assert.Contains("5400.00", text);

        // Download: a one-use link (this store can't sign links), redeemed once, without a Bearer header.
        var link = await PostAsync(diego, $"/api/invoices/{invoiceIds[0]}/documents/{ready.Id}/download", new { }, HttpStatusCode.OK, "POST /api/invoices/{id}/documents/{documentId}/download");
        var url = (string)link["url"]!;
        Assert.StartsWith($"/api/invoice-documents/{ready.Id}/file?token={s.Tenant}.", url);
        var anonymous = s.Factory.CreateClient();
        var file = await anonymous.GetAsync(url, ct);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal("Fatura-1001.pdf", file.Content.Headers.ContentDisposition!.FileNameStar ?? file.Content.Headers.ContentDisposition.FileName!.Trim('"'));
        Assert.Equal(bytes, await file.Content.ReadAsByteArrayAsync(ct));
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/invoice-documents/{ready.Id}/file?token=nope", ct)).StatusCode);

        // Someone who can't see the Invoice gets nothing; a document of another Invoice is not found through this one.
        var bruno = s.As("bruno.lawyer");
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.PostAsJsonAsync($"/api/invoices/{invoiceIds[0]}/documents/{ready.Id}/download", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await diego.PostAsJsonAsync($"/api/invoices/{invoiceIds[1]}/documents/{ready.Id}/download", new { }, ct)).StatusCode);

        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var download = await db.InvoiceDocumentDownloads.AsNoTracking().SingleAsync(d => d.DocumentId == ready.Id, ct);
            Assert.Equal(("diego.billing", DocumentDownloadVia.ApiStream), (download.By, download.Via));
            Assert.NotNull(download.RedeemedAt);
            Assert.Equal(2, await db.InvoiceEvents.CountAsync(e => invoiceIds.Contains(e.DocumentId) && e.Kind == InvoiceEventKind.DocumentGenerated, ct));
        }

        // Gerar documento de novo: version 2, refused while it renders, and only with the issue Permission.
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.PostAsJsonAsync($"/api/invoices/{invoiceIds[0]}/regenerate-document", new { }, ct)).StatusCode);
        var again = await PostAsync(diego, $"/api/invoices/{invoiceIds[0]}/regenerate-document", new { }, HttpStatusCode.Accepted);
        Assert.Equal(2, (int)again["version"]!);
        Assert.Equal("document-rendering", (string)(await PostAsync(diego, $"/api/invoices/{invoiceIds[0]}/regenerate-document", new { }, HttpStatusCode.Conflict))["code"]!);
        await RunJobsAsync(s);
        var versions = (await GetAsync(diego, $"/api/invoices/{invoiceIds[0]}/documents", "GET /api/invoices/{id}/documents"))["items"]!.AsArray();
        Assert.Equal([(2, "Ready"), (1, "Ready")], versions.Select(v => ((int)v!["version"]!, (string)v["state"]!)));
    }

    [Fact(Timeout = 240_000)]
    [QueryBudget("invoice-document.model")]
    public async Task A_Draft_Invoice_prints_the_draft_watermark_in_its_language_and_its_model_stays_within_budget()
    {
        await using var s = await SetupAsync(database, "doc_draft");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var prebill = (await GenerateAsync(s, [await TwoPayorArrangementAsync(s)]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);

        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var draft = await db.DraftInvoices.AsNoTracking().Where(d => d.PrebillId == prebill).OrderBy(d => d.Number).FirstAsync(ct);
        var document = await db.InvoiceDocuments.AsNoTracking().SingleAsync(d => d.OwnerId == draft.Id, ct);
        Assert.Equal((InvoiceDocumentState.Ready, SeriesDocument.Draft), (document.State, document.OwnerKind));
        Assert.Contains("MINUTA", Encoding.Latin1.GetString(InMemoryFileStore.Files[$"tenants/{s.Tenant}/{document.FileKey}"]));

        // The Print Model: the Draft's number, amounts of this Payor from the Issuance, the frozen issuer, in seven statements.
        var builder = scope.ServiceProvider.GetRequiredService<InvoicePrintModelBuilder>();
        IReadOnlyList<DocumentRenderSection>? sections = null;
        await QueryBudgets.MeasuredWorkAsync("invoice-document.model", async () => sections = await builder.BuildAsync(document, ct));
        Assert.Equal(["letter", "report"], sections!.Select(x => x.Model.Meta.Part));
        var model = sections![0].Model;
        Assert.Equal(("draft-invoice", draft.Number, "MINUTA", 1), (model.Document.Kind, model.Document.Number, model.Meta.Watermark, model.Meta.SchemaVersion));
        Assert.Equal(draft.Net, model.Totals.Net);
        Assert.Equal(draft.Net, model.Matters.Sum(m => m.Net));
        Assert.Equal("Empresa Fictícia Ltda", model.Addressee.Name);
        Assert.False(string.IsNullOrEmpty(model.Issuer.OfficeName));
        Assert.Empty(model.Withholdings);
    }

    [Fact(Timeout = 240_000)]
    public async Task An_attempt_that_lost_to_a_newer_one_deletes_its_file_and_a_failed_document_notifies_its_issuer()
    {
        await using var s = await SetupAsync(database, "doc_fence");
        var ct = TestContext.Current.CancellationToken;
        var diego = s.As("diego.billing");
        var prebill = (await GenerateAsync(s, [await OnePayorArrangementAsync(s, "Arranjo Fictício")]))[0];
        await ConcludeAllAsync(s, prebill);
        await ForwardAndIssueAsync(s, diego, prebill);

        Guid owner;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            owner = await db.DraftInvoices.AsNoTracking().Where(d => d.PrebillId == prebill).Select(d => d.Id).SingleAsync(ct);
        }

        // A new version, rendered by hand: attempt 1 renders while attempt 2 stamps the row, so attempt 1 loses and deletes its file.
        await PostAsync(diego, $"/api/draft-invoices/{owner}/regenerate-document", new { }, HttpStatusCode.Accepted);
        Guid version2;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            version2 = await db.InvoiceDocuments.AsNoTracking().Where(d => d.OwnerId == owner && d.DocumentVersion == 2).Select(d => d.Id).SingleAsync(ct);
            var racing = new RacingRenderer(async () =>
            {
                await using var other = s.Factory.Services.CreateTenantScope(s.Tenant);
                await other.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceDocuments.Where(d => d.Id == version2)
                    .ExecuteUpdateAsync(u => u.SetProperty(d => d.Attempt, 2), ct);
            });
            var job = Job(scope, racing);
            await job.RunAsync(new JobRun(Guid.NewGuid(), version2, 1, "diego.billing"), ct);
            var row = await db.InvoiceDocuments.AsNoTracking().SingleAsync(d => d.Id == version2, ct);
            Assert.Equal((InvoiceDocumentState.Queued, 2, (string?)null), (row.State, row.Attempt, row.FileKey));
            Assert.False(InMemoryFileStore.Files.ContainsKey($"tenants/{s.Tenant}/{row.KeyFor(1)}"));

            // Attempt 1 again is fenced out. Attempt 2 died after stamping (the queue never runs an attempt number twice), so attempt 3
            // takes the row over, deletes the earlier attempts' files and writes its own key.
            await Job(scope, new StubDocumentRenderer()).RunAsync(new JobRun(Guid.NewGuid(), version2, 1, "diego.billing"), ct);
            Assert.Equal(InvoiceDocumentState.Queued, (await db.InvoiceDocuments.AsNoTracking().SingleAsync(d => d.Id == version2, ct)).State);
            await Job(scope, new StubDocumentRenderer()).RunAsync(new JobRun(Guid.NewGuid(), version2, 3, "diego.billing"), ct);
            row = await db.InvoiceDocuments.AsNoTracking().SingleAsync(d => d.Id == version2, ct);
            Assert.Equal((InvoiceDocumentState.Ready, 3, row.KeyFor(3)), (row.State, row.Attempt, row.FileKey));
            Assert.True(InMemoryFileStore.Files.ContainsKey($"tenants/{s.Tenant}/{row.KeyFor(3)}"));
        }

        // A third version fails after its retries: failed with the code, an event, and a notification to who asked for it.
        await PostAsync(diego, $"/api/draft-invoices/{owner}/regenerate-document", new { }, HttpStatusCode.Accepted);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var version3 = await db.InvoiceDocuments.AsNoTracking().Where(d => d.OwnerId == owner && d.DocumentVersion == 3).Select(d => d.Id).SingleAsync(ct);
            await Job(scope, new StubDocumentRenderer()).EndedAsync(new JobEnd(Guid.NewGuid(), version3, JobOutcome.Failed, "render-failed"), ct);
            var row = await db.InvoiceDocuments.AsNoTracking().SingleAsync(d => d.Id == version3, ct);
            Assert.Equal((InvoiceDocumentState.Failed, "render-failed"), (row.State, row.ErrorCode));
            Assert.True(await db.InvoiceEvents.AnyAsync(e => e.DocumentId == owner && e.Kind == InvoiceEventKind.DocumentFailed, ct));
        }

        var bell = (await diego.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!;
        Assert.Contains(bell["items"]!.AsArray(), n => (string)n!["kind"]! == InvoiceDocumentJob.FailedKind && (string)n["link"]! == $"/draft-invoices/{owner}");
    }

    private static InvoiceDocumentJob Job(AsyncServiceScope scope, IDocumentRenderer renderer)
    {
        var sp = scope.ServiceProvider;
        return new InvoiceDocumentJob(sp.GetRequiredService<BillingDbContext>(), sp.GetRequiredService<InvoicePrintModelBuilder>(), renderer,
            sp.GetRequiredService<IFileStore>(), sp.GetRequiredService<DocumentRenderSlots>(), sp.GetRequiredService<INotifications>(),
            sp.GetRequiredService<BillingClock>(), NullLogger<InvoiceDocumentJob>.Instance);
    }

    /// <summary>A renderer that runs <paramref name="during"/> while it renders (a newer attempt starting meanwhile), then writes the stub's PDF.</summary>
    private sealed class RacingRenderer(Func<Task> during) : IDocumentRenderer
    {
        public string Name => "stub";

        public bool Production => false;

        public async Task RenderAsync(DocumentRenderRequest request, Stream output, CancellationToken cancellationToken)
        {
            await during();
            await new StubDocumentRenderer().RenderAsync(request, output, cancellationToken);
        }
    }
}
