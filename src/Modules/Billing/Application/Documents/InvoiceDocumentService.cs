using System.Security.Cryptography;
using System.Text;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using P = LegalDesk.Platform.Identity.Contracts.Permissions;

namespace LegalDesk.Modules.Billing.Application.Documents;

/// <summary>
/// A Draft Invoice's or Invoice's document files on its page (docs/specs/invoices.md §3.8.4): the list, the download by a short-lived link
/// (ADR-0048 §4 as amended: a POST that returns the link; a one-use token when the store can't sign links) and <i>Gerar documento de
/// novo</i>. Who may see a document is who may see its owner (§3.13), with <c>billing.view-amounts</c> for the file (it prints amounts).
/// </summary>
internal sealed class InvoiceDocumentService(
    BillingDbContext db, InvoiceService invoices, DraftInvoiceService drafts, IFileStore files, IJobQueue jobs, ITenantContext tenant, BillingClock clock)
{
    /// <summary>How long a download link or token works (ADR-0048 §4).</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(5);

    public const string NotReady = "document-not-ready";
    public const string Rendering = "document-rendering";

    /// <summary>The owner's files, latest version first, or null when the User can't see the owner.</summary>
    public async Task<DocumentList?> ListAsync(SeriesDocument kind, Guid owner, Actor actor, CancellationToken ct)
    {
        if (!await VisibleAsync(kind, owner, actor, ct))
        {
            return null;
        }

        var rows = await db.InvoiceDocuments.AsNoTracking().Where(d => d.OwnerId == owner)
            .OrderByDescending(d => d.DocumentVersion).ThenBy(d => d.Part).ThenBy(d => d.Volume)
            .Take(200)
            .Select(d => new { d.Id, d.Part, d.Language, d.Volume, d.DocumentVersion, d.Origin, d.State, d.ErrorCode, d.SizeBytes, d.Renderer, d.GeneratedAt, d.CreatedAt })
            .ToListAsync(ct);
        return new DocumentList(
            rows.ConvertAll(d => new DocumentRow(d.Id, d.Part.ToString(), d.Language, d.Volume, d.DocumentVersion, d.Origin.ToString(), d.State.ToString(), d.ErrorCode,
                d.SizeBytes, d.Renderer, d.GeneratedAt, d.CreatedAt)), actor.Can(PrebillService.ViewAmounts), MayRegenerate(kind, actor));
    }

    /// <summary>A link to one file: 200 with the link, 404, 403 without amounts, 409 while it isn't ready.</summary>
    public async Task<DownloadOutcome> DownloadAsync(SeriesDocument kind, Guid owner, Guid documentId, Actor actor, CancellationToken ct)
    {
        if (!await VisibleAsync(kind, owner, actor, ct))
        {
            return new(404, null, null);
        }

        if (!actor.Can(PrebillService.ViewAmounts))
        {
            return new(403, "amounts-not-permitted", null);
        }

        var document = await db.InvoiceDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerId == owner, ct);
        if (document is null)
        {
            return new(404, null, null);
        }

        if (document.State != InvoiceDocumentState.Ready || document.FileKey is not { } key)
        {
            return new(409, NotReady, null);
        }

        var now = clock.Now;
        var name = await FileNameAsync(document, ct);
        var link = await files.GetDownloadLinkAsync(key, name, LinkLifetime, ct);
        string url;
        if (link is not null)
        {
            db.InvoiceDocumentDownloads.Add(InvoiceDocumentDownload.Of(document.Id, actor.Login, DocumentDownloadVia.SignedLink, null, null, now));
            url = link.ToString();
        }
        else
        {
            var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            db.InvoiceDocumentDownloads.Add(InvoiceDocumentDownload.Of(document.Id, actor.Login, DocumentDownloadVia.ApiStream, Hash(secret), now + LinkLifetime, now));
            url = $"/api/invoice-documents/{document.Id}/file?token={tenant.Slug}.{secret}";
        }

        await db.SaveChangesAsync(ct);
        return new(200, null, url);
    }

    /// <summary>Takes a one-use token: the file's key and name when it is valid and unused; it can't be used again.</summary>
    public async Task<(string Key, string FileName)?> RedeemAsync(Guid documentId, string secret, CancellationToken ct)
    {
        var hash = Hash(secret);
        var now = clock.Now;
        var taken = await db.InvoiceDocumentDownloads
            .Where(d => d.DocumentId == documentId && d.TokenHash == hash && d.RedeemedAt == null && d.TokenExpiresAt > now)
            .ExecuteUpdateAsync(u => u.SetProperty(d => d.RedeemedAt, now), ct);
        if (taken == 0)
        {
            return null;
        }

        var document = await db.InvoiceDocuments.AsNoTracking().FirstAsync(d => d.Id == documentId, ct);
        return document.FileKey is { } key ? (key, await FileNameAsync(document, ct)) : null;
    }

    /// <summary>
    /// <i>Gerar documento de novo</i> (§3.8.4 "Regenerate"): a new version of the owner's files from the same Issuance, addressee and issuer,
    /// queued with its jobs in one transaction. 404, 403, 409 <c>document-rendering</c> while a version is still being rendered.
    /// </summary>
    public async Task<(int Status, string? Code, int? Version)> RegenerateAsync(SeriesDocument kind, Guid owner, Actor actor, CancellationToken ct)
    {
        if (!await VisibleAsync(kind, owner, actor, ct))
        {
            return (404, null, null);
        }

        if (!MayRegenerate(kind, actor))
        {
            return (403, "permission-required", null);
        }

        var target = kind == SeriesDocument.Invoice
            ? await db.Invoices.AsNoTracking().Where(i => i.Id == owner).Select(i => new { i.Addressee, i.IssueDate }).FirstAsync(ct)
            : await db.DraftInvoices.AsNoTracking().Where(d => d.Id == owner).Select(d => new { d.Addressee, d.IssueDate }).FirstAsync(ct);
        var now = clock.Now;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.InvoiceDocuments.AnyAsync(d => d.OwnerId == owner && d.State == InvoiceDocumentState.Queued, ct))
        {
            return (409, Rendering, null);
        }

        var version = (await db.InvoiceDocuments.Where(d => d.OwnerId == owner).MaxAsync(d => (int?)d.DocumentVersion, ct) ?? 0) + 1;
        var rows = InvoiceDocumentPlan.Files(owner, kind, target.Addressee, InvoiceDocumentPlan.BuiltIn, version, target.IssueDate, actor.Login, now);
        db.InvoiceDocuments.AddRange(rows);
        db.InvoiceEvents.Add(InvoiceEvent.Record(owner, kind, InvoiceEventKind.DocumentRequested, actor.Login, now, null,
            System.Text.Json.JsonSerializer.Serialize(new { version })));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two regenerates at once: the unique (owner, part, language, volume, version) let one through.
            return (409, Rendering, null);
        }

        await jobs.EnqueueManyAsync(InvoiceDocumentJob.JobKind, rows.Select(r => r.Id).ToList(), actor.Login, transaction.GetDbTransaction(), ct);
        await transaction.CommitAsync(ct);
        return (202, null, version);
    }

    /// <summary>The rows and jobs of a newly issued Draft Invoice's or Invoice's files, in the issue's commit (§3.8.4 "Rows first").</summary>
    internal static async Task QueueAtIssueAsync(
        BillingDbContext db, IJobQueue jobs, IDbContextTransaction transaction, IEnumerable<(Guid Owner, string Addressee, DateOnly IssueDate)> owners, SeriesDocument kind,
        string user, DateTimeOffset now, CancellationToken ct)
    {
        var rows = owners.SelectMany(o => InvoiceDocumentPlan.Files(o.Owner, kind, o.Addressee, InvoiceDocumentPlan.BuiltIn, 1, o.IssueDate, user, now)).ToList();
        db.InvoiceDocuments.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await jobs.EnqueueManyAsync(InvoiceDocumentJob.JobKind, rows.Select(r => r.Id).ToList(), user, transaction.GetDbTransaction(), ct);
    }

    private static bool MayRegenerate(SeriesDocument kind, Actor actor) => actor.Can(kind == SeriesDocument.Invoice ? P.InvoicesIssue : P.DraftInvoicesIssue);

    private async Task<bool> VisibleAsync(SeriesDocument kind, Guid owner, Actor actor, CancellationToken ct) => kind == SeriesDocument.Invoice
        ? await (await invoices.VisibleAsync(actor, ct)).AnyAsync(i => i.Id == owner, ct)
        : await (await drafts.VisibleAsync(actor, ct)).AnyAsync(d => d.Id == owner, ct);

    /// <summary><c>Fatura-{prefix}{number}[-{part}[-{volume}]].pdf</c> (<c>Minuta-…</c> for a Draft): letters, digits and dashes only.</summary>
    private async Task<string> FileNameAsync(InvoiceDocument d, CancellationToken ct)
    {
        var number = d.OwnerKind == SeriesDocument.Invoice
            ? await db.Invoices.AsNoTracking().Where(i => i.Id == d.OwnerId).Select(i => new { i.Prefix, i.Number }).FirstOrDefaultAsync(ct)
            : await db.DraftInvoices.AsNoTracking().Where(x => x.Id == d.OwnerId).Select(x => new { x.Prefix, x.Number }).FirstOrDefaultAsync(ct);
        var display = number is null ? d.OwnerId.ToString("N")[..8] : InvoicePrintModelBuilder.DisplayNumber(number.Prefix, number.Number);
        var part = d.Part is InvoiceDocumentPart.Combined ? "" : "-" + InvoiceDocument.PartCode(d.Part) + (d.Part == InvoiceDocumentPart.TimeDetail ? $"-{d.Volume}" : "");
        var name = $"{(d.OwnerKind == SeriesDocument.Invoice ? "Fatura" : "Minuta")}-{display}{part}{(d.DocumentVersion > 1 ? $"-v{d.DocumentVersion}" : "")}.pdf";
        return new string(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '-').ToArray());
    }

    private static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}

public sealed record DocumentList(IReadOnlyList<DocumentRow> Items, bool CanDownload, bool CanRegenerate);

public sealed record DocumentRow(
    Guid Id, string Part, string Language, int Volume, int Version, string Origin, string State, string? ErrorCode,
    long? SizeBytes, string? Renderer, DateTimeOffset? GeneratedAt, DateTimeOffset CreatedAt);

public sealed record DownloadOutcome(int Status, string? Code, string? Url);
