using System.Security.Cryptography;
using System.Text;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Exports as the API serves them (ADR-0048, docs/specs/exports.md §4): start one (inline up to the inline limit, in the worker
/// above it), follow it, cancel it, delete its file, download it. Only the requester sees and downloads their own; Users with
/// <c>exports.view-all</c> see (and may cancel) everyone's, never download them.
/// </summary>
internal sealed class ExportService(
    ExportsDbContext db, IEnumerable<IListExportSource> sources, ExportWriter writer, IJobQueue jobs, IFileStore files, INotifications notifications,
    ExportsOptions options, ITenantContext tenant, TimeProvider clock)
{
    public const string Csv = "csv";

    public IListExportSource? Source(string key) => sources.FirstOrDefault(s => s.Key == key);

    public static bool MaySee(IListExportSource source, AccessSnapshot access) =>
        source.Permissions.Count == 0 || source.Permissions.Any(access.Has);

    public async Task<StartOutcome> StartAsync(StartRequest request, AccessSnapshot access, bool signInAdministrator, CancellationToken ct)
    {
        if (Source(request.List ?? "") is not { } source)
        {
            return StartOutcome.Problem(400, "list", "unknown-list", $"There is no list '{request.List}' to export.");
        }

        if (!MaySee(source, access) || access.ActiveProfile is null)
        {
            return StartOutcome.Forbidden;
        }

        var query = (request.Query ?? "").TrimStart('?');
        if (query.Length > Export.QueryMaxLength)
        {
            return StartOutcome.Problem(400, "query", "query-too-long", $"The list's filters take more than {Export.QueryMaxLength} characters.");
        }

        if ((request.Format ?? Csv) != Csv)
        {
            return StartOutcome.Problem(400, "format", "unknown-format", "Only CSV exports are available.");
        }

        if (await ActiveAsync(access.Login, ct) >= options.PerUser)
        {
            return TooMany();
        }

        var plan = await source.PrepareAsync(query, new ExportActor(access.Login, access.Permissions), ct);
        if (plan.Export is not { } rows)
        {
            return new StartOutcome(400, null, plan.Problems);
        }

        if (rows.Rows == 0)
        {
            return StartOutcome.Problem(422, "export", "export-empty", "No rows match these filters.");
        }

        if (rows.Rows > options.SafetyLimit)
        {
            return StartOutcome.Problem(422, "export", ListCsv.TooLargeCode, $"At most {options.SafetyLimit} rows; this list has {rows.Rows}.");
        }

        var inline = rows.Rows <= options.InlineRowLimit;
        var export = Export.Request(source.Key, query, Csv, access.Login, access.ActiveProfile.Id, signInAdministrator, plan.FullTaxIds, rows.Rows,
            writer.FileName(source), inline, clock.GetUtcNow());
        db.Exports.Add(export);
        await db.SaveChangesAsync(ct);

        // The count before was a quick refusal; this is the check that holds when two requests race: among the User's active
        // Exports in request order, one past the limit gives way (both may, never both pass).
        var ahead = await db.Exports.CountAsync(e => e.RequestedBy == access.Login && (e.State == ExportState.Queued || e.State == ExportState.Running)
            && e.RequestedAt <= export.RequestedAt && e.Id != export.Id, ct);
        if (ahead >= options.PerUser)
        {
            db.Exports.Remove(export);
            await db.SaveChangesAsync(CancellationToken.None);
            return TooMany();
        }

        if (inline)
        {
            try
            {
                await writer.WriteAsync(export, rows, ct);
            }
            catch (Exception e)
            {
                // Whatever stopped it (an error, the User closing the page), it never stays Running and leaves no file behind.
                await FailAsync(export.Id, e is OperationCanceledException ? "interrupted" : "failed");
                throw;
            }

            return new StartOutcome(201, View(export, source), []);
        }

        export.Queued(await jobs.EnqueueAsync(ExportJob.Kind, export.Id, access.Login, ct));
        await db.SaveChangesAsync(ct);
        return new StartOutcome(202, View(export, source), []);
    }

    private StartOutcome TooMany() =>
        StartOutcome.Problem(429, "export", "too-many-exports", $"You already have {options.PerUser} exports in progress.");

    /// <summary>
    /// Marks an Export that hadn't ended as Failed and deletes whatever part of its file was written. Never canceled: it runs after
    /// the request or run that wrote it was stopped.
    /// </summary>
    public async Task FailAsync(Guid id, string code)
    {
        var now = clock.GetUtcNow();
        await db.Exports.Where(e => e.Id == id && (e.State == ExportState.Queued || e.State == ExportState.Running))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.State, ExportState.Failed).SetProperty(e => e.ErrorCode, code).SetProperty(e => e.FinishedAt, now));
        await ClearFilesAsync(id);
    }

    /// <summary>Deletes an Export's file key (idempotent) unless it is Ready, and records that nothing is left.</summary>
    public async Task ClearFilesAsync(Guid id)
    {
        var export = await db.Exports.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, CancellationToken.None);
        if (export is null || export.State is ExportState.Ready or ExportState.Queued or ExportState.Running)
        {
            return;
        }

        await files.DeleteAsync(export.FileKeyFor(), CancellationToken.None);
        await db.Exports.Where(e => e.Id == id).ExecuteUpdateAsync(s => s.SetProperty(e => e.FilesCleared, true), CancellationToken.None);
    }

    private Task<int> ActiveAsync(string login, CancellationToken ct) =>
        db.Exports.CountAsync(e => e.RequestedBy == login && (e.State == ExportState.Queued || e.State == ExportState.Running), ct);

    /// <summary>One Export, for its requester or a User who sees every Export.</summary>
    public async Task<ExportView?> GetAsync(Guid id, AccessSnapshot access, CancellationToken ct) =>
        await db.Exports.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct) is { } export && MaySee(export, access)
            ? View(export, Source(export.ListKey))
            : null;

    public static readonly ListFields<Export> Fields = new ListFields<Export>()
        .Text("requestedBy", e => e.RequestedBy)
        .Text("list", e => e.ListKey)
        .Enum("state", e => e.State)
        .Boolean("fullTaxIds", e => e.FullTaxIds)
        .Number("rows", e => e.RowsExpected)
        .Instant("requestedAt", e => e.RequestedAt)
        .ThenBy(e => e.Id)
        .SortByDefault("-requestedAt");

    /// <summary>My Exports (the User's own) or, with <paramref name="all"/>, every User's; status tabs Em andamento, Prontas, Todas.</summary>
    public async Task<ExportPage> ListAsync(ExportListQuery q, AccessSnapshot access, CancellationToken ct)
    {
        var page = Math.Max(q.Page, 1);
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var query = Filtered(q, access, all: q.All);
        var counts = await query.GroupBy(e => e.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        query = q.Tab switch
        {
            "running" => query.Where(e => e.State == ExportState.Queued || e.State == ExportState.Running),
            "ready" => query.Where(e => e.State == ExportState.Ready),
            _ => query,
        };
        var total = await query.CountAsync(ct);
        var items = await q.Criteria.Order(query, db.Database).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new ExportPage(
            items.Select(e => View(e, Source(e.ListKey))).ToList(), total, page, pageSize,
            new ExportTabCounts(
                counts.Where(c => c.Key is ExportState.Queued or ExportState.Running).Sum(c => c.Count),
                counts.Where(c => c.Key == ExportState.Ready).Sum(c => c.Count),
                counts.Sum(c => c.Count)));
    }

    /// <summary>The list's rows before the status tab (the tabs count across it); also the Exports list's own export.</summary>
    public IQueryable<Export> Filtered(ExportListQuery q, AccessSnapshot access, bool all)
    {
        var query = db.Exports.AsNoTracking();
        if (!all || !access.Has(Permissions.ExportsViewAll))
        {
            query = query.Where(e => e.RequestedBy == access.Login);
        }

        return q.Criteria.Filter(query);
    }

    public async Task<ActionOutcome> CancelAsync(Guid id, AccessSnapshot access, CancellationToken ct)
    {
        var export = await db.Exports.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (export is null || !MaySee(export, access))
        {
            return ActionOutcome.NotFound;
        }

        if (export.State is not (ExportState.Queued or ExportState.Running))
        {
            return ActionOutcome.Conflict("export-not-running");
        }

        if (export.JobId is not { } jobId)
        {
            return ActionOutcome.Conflict("export-not-running"); // an inline Export ends within its request
        }

        switch (await jobs.CancelAsync(jobId, ct))
        {
            case JobCancel.Canceled:
                export.Cancel(access.Login, clock.GetUtcNow());
                await db.SaveChangesAsync(ct);
                await NotifyCanceledAsync(export, ct);
                return ActionOutcome.Done;
            case JobCancel.Requested:
                // The worker stops after the current page and the job's end marks it Canceled; written without the version, so the
                // worker's own save doesn't conflict (a cancel after the last page leaves it Ready, without CanceledBy).
                var by = access.Login;
                await db.Exports.Where(e => e.Id == id && e.State == ExportState.Running)
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.CanceledBy, by), ct);
                return ActionOutcome.Done;
            default:
                return ActionOutcome.Conflict("export-not-running"); // it ended meanwhile
        }
    }

    public async Task NotifyCanceledAsync(Export export, CancellationToken ct)
    {
        if (export.CanceledBy is { } by && by != export.RequestedBy)
        {
            await notifications.NotifyAsync(ExportNotifications.Of(export.RequestedBy, export.Id, export.ListKey, Source(export.ListKey)?.Names ?? new Dictionary<string, string>(), "canceled", 0), ct);
        }
    }

    /// <summary>Deletes the requester's file early; the record stays (Expired).</summary>
    public async Task<ActionOutcome> DeleteFileAsync(Guid id, AccessSnapshot access, CancellationToken ct)
    {
        var export = await db.Exports.FirstOrDefaultAsync(e => e.Id == id && e.RequestedBy == access.Login, ct);
        if (export is null)
        {
            return ActionOutcome.NotFound;
        }

        if (export.State != ExportState.Ready || export.FileKey is not { } key)
        {
            return ActionOutcome.Conflict("export-not-ready");
        }

        await files.DeleteAsync(key, ct);
        export.Expire(clock.GetUtcNow(), "deleted");
        await db.SaveChangesAsync(ct);
        return ActionOutcome.Done;
    }

    /// <summary>
    /// A 5-minute link to the requester's file (ADR-0048 §4, Spec §4.5), after checking them again and recording the download:
    /// the store's presigned link, or the API's own one-use link where the store can't sign.
    /// </summary>
    public async Task<DownloadOutcome> DownloadAsync(Guid id, AccessSnapshot access, CancellationToken ct)
    {
        var export = await db.Exports.FirstOrDefaultAsync(e => e.Id == id && e.RequestedBy == access.Login, ct);
        if (export is null)
        {
            return new(404, null, null);
        }

        if (export.State == ExportState.Expired)
        {
            return new(409, "export-expired", null);
        }

        if (export.State != ExportState.Ready || export.FileKey is not { } key)
        {
            return new(409, "export-not-ready", null);
        }

        if (Source(export.ListKey) is not { } source || !MaySee(source, access) || (export.FullTaxIds && !access.Has(Permissions.ClientsExportTaxIds)))
        {
            return new(403, "permission-lost", null);
        }

        var now = clock.GetUtcNow();
        var link = await files.GetDownloadLinkAsync(key, export.FileName, options.LinkLifetime, ct);
        string url;
        if (link is not null)
        {
            // The store serves it: recorded when the short-lived link is issued (the store can't tell the API it was used).
            db.Downloads.Add(ExportDownload.Of(export.Id, access.Login, ExportDownloadVia.SignedLink, now));
            url = link.ToString();
        }
        else
        {
            // Recorded when the API serves the file (RedeemAsync).
            var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            export.IssueDownloadToken(Hash(secret), now + options.LinkLifetime, access.Login);
            url = $"/api/exports/{export.Id}/file?token={tenant.Slug}.{secret}";
        }

        await db.SaveChangesAsync(ct);
        return new(200, null, url);
    }

    /// <summary>Takes a one-use download token: the file's key and name when it is valid, and the token can't be used again.</summary>
    public async Task<(string Key, string FileName)?> RedeemAsync(Guid id, string secret, CancellationToken ct)
    {
        var hash = Hash(secret);
        var now = clock.GetUtcNow();
        var export = await db.Exports.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.DownloadTokenHash == hash, ct);
        if (export?.DownloadTokenFor is not { } issuedTo)
        {
            return null;
        }

        var taken = await db.Exports
            .Where(e => e.Id == id && e.DownloadTokenHash == hash && e.DownloadTokenExpiresAt > now && e.State == ExportState.Ready)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.DownloadTokenHash, (string?)null).SetProperty(e => e.DownloadTokenExpiresAt, (DateTimeOffset?)null)
                .SetProperty(e => e.DownloadTokenFor, (string?)null), ct);
        if (taken == 0 || export.FileKey is not { } key)
        {
            return null;
        }

        db.Downloads.Add(ExportDownload.Of(id, issuedTo, ExportDownloadVia.Api, now));
        await db.SaveChangesAsync(CancellationToken.None);
        return (key, export.FileName);
    }

    private static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static bool MaySee(Export export, AccessSnapshot access) =>
        export.RequestedBy == access.Login || access.Has(Permissions.ExportsViewAll);

    public ExportView View(Export e, IListExportSource? source)
    {
        var now = clock.GetUtcNow();
        int? percent = e.State switch
        {
            ExportState.Ready or ExportState.Expired => 100,
            ExportState.Running when e.RowsExpected > 0 => (int)Math.Min(99, 100L * e.RowsWritten / e.RowsExpected),
            ExportState.Running or ExportState.Queued => 0,
            _ => null,
        };
        int? secondsLeft = null;
        if (e is { State: ExportState.Running, StartedAt: { } started, RowsWritten: > 0 } && now - started >= TimeSpan.FromSeconds(5))
        {
            var perSecond = e.RowsWritten / Math.Max(1, (now - started).TotalSeconds);
            secondsLeft = (int)Math.Ceiling(Math.Max(0, e.RowsExpected - e.RowsWritten) / perSecond);
        }

        return new ExportView(
            e.Id, e.ListKey, source?.Names ?? new Dictionary<string, string>(), e.Query ?? "", e.Format, e.Mode.ToString(), e.RequestedBy, e.FullTaxIds,
            e.State.ToString(), e.RowsExpected, e.RowsWritten, percent, secondsLeft, e.Bytes, e.FileName, e.ErrorCode,
            e.RequestedAt, e.StartedAt, e.FinishedAt, e.ExpiresAt, e.CanceledBy);
    }
}

internal sealed record StartRequest(string? List, string? Query, string? Format);

internal sealed record StartOutcome(int Status, ExportView? Export, IReadOnlyList<ListProblem> Problems)
{
    public static readonly StartOutcome Forbidden = new(403, null, []);

    public static StartOutcome Problem(int status, string path, string code, string message) => new(status, null, [new ListProblem(path, code, message)]);
}

internal sealed record ActionOutcome(int Status, string? Code)
{
    public static readonly ActionOutcome Done = new(204, null);
    public static readonly ActionOutcome NotFound = new(404, null);

    public static ActionOutcome Conflict(string code) => new(409, code);
}

internal sealed record DownloadOutcome(int Status, string? Code, string? Url);

internal sealed record ExportListQuery(bool All, string? Tab, ListCriteria<Export> Criteria, int Page = 1, int PageSize = 50);

internal sealed record ExportView(
    Guid Id, string List, IReadOnlyDictionary<string, string> ListNames, string Query, string Format, string Mode, string RequestedBy, bool FullTaxIds,
    string State, int RowsExpected, int RowsWritten, int? Percent, int? SecondsLeft, long Bytes, string FileName, string? ErrorCode,
    DateTimeOffset RequestedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, DateTimeOffset? ExpiresAt, string? CanceledBy);

internal sealed record ExportTabCounts(int Running, int Ready, int All);

internal sealed record ExportPage(IReadOnlyList<ExportView> Items, int Total, int Page, int PageSize, ExportTabCounts Counts);
