using System.Security.Cryptography;
using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts.Documents;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LegalDesk.Modules.Billing.Application.Documents;

/// <summary>The worker's render slots (docs/specs/invoices.md §3.8.4 "Limits"): how many documents one worker renders at once, whatever the Tenants.</summary>
public sealed class DocumentOptions
{
    public const string Section = "Documents";

    public int RenderSlotsPerWorker { get; set; } = 2;
}

/// <summary>The per-worker render slot limit (§3.8.4): one semaphore for the process, so the memory of §4 (slots × 512 MB) holds.</summary>
internal sealed class DocumentRenderSlots(IOptions<DocumentOptions> options)
{
    private readonly SemaphoreSlim slots = new(Math.Max(1, options.Value.RenderSlotsPerWorker));

    public async Task<IDisposable> TakeAsync(CancellationToken ct)
    {
        await slots.WaitAsync(ct);
        return new Slot(slots);
    }

    private sealed class Slot(SemaphoreSlim slots) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                slots.Release();
            }
        }
    }
}

/// <summary>
/// The <c>invoice-document</c> job (docs/specs/invoices.md §3.8.4): renders one document file of a Draft Invoice or Invoice into the
/// Tenant's file store. Idempotent and fenced by attempt: a run stamps its attempt on the row (only a newer attempt may), writes the file at
/// its own per-attempt key, and marks the row ready only while its attempt is still the row's; a run that lost deletes its own file, and every
/// run first deletes the files of earlier attempts. Amounts come from the Issuance (<see cref="InvoicePrintModelBuilder"/>).
/// </summary>
internal sealed class InvoiceDocumentJob(
    BillingDbContext db, InvoicePrintModelBuilder builder, IDocumentRenderer renderer, IFileStore files, DocumentRenderSlots slots, INotifications notifications,
    BillingClock clock, ILogger<InvoiceDocumentJob> log) : IJobHandler
{
    public const string JobKind = "invoice-document";

    /// <summary>The notification kind of a document that failed after its retries (§3.8.4 "Failure"): to whoever issued or regenerated it.</summary>
    public const string FailedKind = "invoices.document-failed";

    public string Kind => JobKind;

    /// <summary><c>PerTenant</c> counts across every worker (§3.8.4 "Limits"); each worker also holds at most its render slots.</summary>
    public JobLimits Limits { get; } = new(PerTenant: 4, Timeout: TimeSpan.FromMinutes(10), MaxAttempts: 3);

    public async Task RunAsync(JobRun run, CancellationToken cancellationToken)
    {
        var id = run.SubjectId;
        // The fence (§3.4.3 item i's pattern): only this attempt, or a newer one, may write the row from now on.
        var stamped = await db.InvoiceDocuments
            .Where(d => d.Id == id && d.State == InvoiceDocumentState.Queued && (d.Attempt == null || d.Attempt < run.Attempt))
            .ExecuteUpdateAsync(u => u.SetProperty(d => d.Attempt, run.Attempt), cancellationToken);
        if (stamped == 0)
        {
            return; // ready, failed, gone, or a newer attempt runs it
        }

        var document = await db.InvoiceDocuments.AsNoTracking().FirstAsync(d => d.Id == id, cancellationToken);
        for (var earlier = 1; earlier < run.Attempt; earlier++)
        {
            await files.DeleteAsync(document.KeyFor(earlier), cancellationToken);
        }

        var sections = await builder.BuildAsync(document, cancellationToken)
            ?? throw new JobFailedException("owner-missing");
        var key = document.KeyFor(run.Attempt);
        long size;
        string sha;
        using (await slots.TakeAsync(cancellationToken))
        {
            await using var upload = await files.OpenWriteAsync(key, "application/pdf", cancellationToken);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var hashing = new HashingStream(upload.Content, hash))
            {
                await renderer.RenderAsync(new DocumentRenderRequest(sections), hashing, cancellationToken);
            }

            await upload.CompleteAsync(cancellationToken);
            size = upload.Length;
            sha = Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        var now = clock.Now;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var won = await db.InvoiceDocuments
            .Where(d => d.Id == id && d.State == InvoiceDocumentState.Queued && d.Attempt == run.Attempt)
            .ExecuteUpdateAsync(u => u
                .SetProperty(d => d.State, InvoiceDocumentState.Ready)
                .SetProperty(d => d.FileKey, key)
                .SetProperty(d => d.SizeBytes, size)
                .SetProperty(d => d.Sha256, sha)
                .SetProperty(d => d.Renderer, renderer.Name)
                .SetProperty(d => d.GeneratedAt, now), cancellationToken);
        if (won == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            log.LogInformation("Document {Document}: attempt {Attempt} lost to a newer attempt; its file is deleted.", id, run.Attempt);
            await files.DeleteAsync(key, CancellationToken.None);
            return;
        }

        db.InvoiceEvents.Add(InvoiceEvent.Record(document.OwnerId, document.OwnerKind, InvoiceEventKind.DocumentGenerated, document.RequestedBy, now, null,
            Detail(document, null)));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task EndedAsync(JobEnd end, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var code = end.Outcome == JobOutcome.TimedOut ? "timeout" : end.ErrorCode;
        // The failed state and its history event commit together, so an Invoice's history never misses a failure.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var failed = await db.InvoiceDocuments
            .Where(d => d.Id == end.SubjectId && d.State == InvoiceDocumentState.Queued)
            .ExecuteUpdateAsync(u => u.SetProperty(d => d.State, InvoiceDocumentState.Failed).SetProperty(d => d.ErrorCode, Cut(code)), cancellationToken);
        if (failed == 0)
        {
            return;
        }

        var document = await db.InvoiceDocuments.AsNoTracking().FirstAsync(d => d.Id == end.SubjectId, cancellationToken);
        db.InvoiceEvents.Add(InvoiceEvent.Record(document.OwnerId, document.OwnerKind, InvoiceEventKind.DocumentFailed, document.RequestedBy, now, null,
            Detail(document, code)));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var number = document.OwnerKind == SeriesDocument.Invoice
            ? await db.Invoices.AsNoTracking().Where(i => i.Id == document.OwnerId).Select(i => new { i.Prefix, i.Number }).FirstOrDefaultAsync(cancellationToken)
            : await db.DraftInvoices.AsNoTracking().Where(d => d.Id == document.OwnerId).Select(d => new { d.Prefix, d.Number }).FirstOrDefaultAsync(cancellationToken);
        var kind = document.OwnerKind == SeriesDocument.Invoice ? "invoice" : "draft-invoice";
        await notifications.NotifyAsync(new Notice(document.RequestedBy, FailedKind,
            new Dictionary<string, string>
            {
                ["document"] = kind,
                ["number"] = number is null ? "" : InvoicePrintModelBuilder.DisplayNumber(number.Prefix, number.Number),
            },
            document.OwnerKind == SeriesDocument.Invoice ? $"/invoices/{document.OwnerId}" : $"/draft-invoices/{document.OwnerId}"), cancellationToken);
    }

    private static string Cut(string code) => code.Length > Issuance.CodeMaxLength ? code[..Issuance.CodeMaxLength] : code;

    internal static string Detail(InvoiceDocument d, string? error) => JsonSerializer.Serialize(new
    {
        documentId = d.Id,
        part = InvoiceDocument.PartCode(d.Part),
        language = d.Language,
        volume = d.Volume,
        version = d.DocumentVersion,
        error,
    });

    /// <summary>A write-only stream that hashes what passes through it to the upload.</summary>
    private sealed class HashingStream(Stream inner, IncrementalHash hash) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            hash.AppendData(buffer, offset, count);
            inner.Write(buffer, offset, count);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            hash.AppendData(buffer.Span);
            await inner.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        // The upload's stream belongs to the upload: disposing this wrapper leaves it open.
        protected override void Dispose(bool disposing)
        {
        }

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
