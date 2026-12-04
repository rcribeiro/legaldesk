using System.Security.Cryptography;
using System.Text;
using LegalDesk.Platform.Configuration.Contracts;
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
    ExportsOptions options, ITenantContext tenant, TimeProvider clock, IUserPreferences preferences)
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
            // A field the User's Profile doesn't show is 422 field-not-permitted (ADR-0036 §11), as on the list.
            return new StartOutcome(plan.Problems.Any(p => p.Code == "field-not-permitted") ? 422 : 400, null, plan.Problems);
        }

        if (rows.Rows == 0)
        {
            return StartOutcome.Problem(422, "export", "export-empty", "No rows match these filters.");
        }

        if (rows.Rows > options.SafetyLimit)
        {
            return StartOutcome.Problem(422, "export", ListCsv.TooLargeCode, $"At most {options.SafetyLimit} rows; this list has {rows.Rows}.");
        }

        var inline = rows.Rows <= options.InlineRowLimit && !rows.Background && rows.CountLater is null;
        var export = Export.Request(source.Key, query, Csv, access.Login, access.ActiveProfile.Id, signInAdministrator, plan.FullTaxIds, rows.Rows,
            writer.FileName(source), inline, clock.GetUtcNow(), plan.Contacts,
            ListCsvLanguage.For(await preferences.GetAsync(access.Login, IUserPreferences.Locale, ct)).Locale, request.Filters);
        db.Exports.Add(export);
        await db.SaveChangesAsync(ct);

        // The count before was a quick refusal; this one holds when requests race: each counts every other active Export of the
        // User, its own saved, so of two racing requests both may give way, never both pass.
        var others = await db.Exports.CountAsync(e => e.RequestedBy == access.Login && (e.State == ExportState.Queued || e.State == ExportState.Running)
            && e.Id != export.Id, ct);
        if (others >= options.PerUser)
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

        // Saved: from here the request must finish even if the User leaves, or the Export would wait with no job (the clean-up
        // queues one for an Export left so after a few minutes). The job id is written without the version, so the worker's own
        // save of the Export never conflicts with it.
        var jobId = await jobs.EnqueueAsync(ExportJob.Kind, export.Id, access.Login, CancellationToken.None);
        await db.Exports.Where(e => e.Id == export.Id && e.JobId == null).ExecuteUpdateAsync(s => s.SetProperty(e => e.JobId, jobId), CancellationToken.None);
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

    /// <summary>The Exports lists' filters; they are read newest first only (keyset pages), so no other sort is offered.</summary>
    public static readonly ListFields<Export> Fields = new ListFields<Export>()
        .Text("requestedBy", e => e.RequestedBy, sortable: false)
        .Text("list", e => e.ListKey, sortable: false)
        .Enum("state", e => e.State, sortable: false)
        .Boolean("fullTaxIds", e => e.FullTaxIds, sortable: false)
        .Boolean("contacts", e => e.Contacts, sortable: false)
        .Number("rows", e => e.RowsExpected, sortable: false)
        .Instant("requestedAt", e => e.RequestedAt)
        .ThenBy(e => e.Id)
        .SortByDefault("-requestedAt");

    /// <summary>My Exports (the User's own) or, with <paramref name="all"/>, every User's; status tabs Em andamento, Prontas, Todas.</summary>
    public async Task<ExportPage> ListAsync(ExportListQuery q, AccessSnapshot access, CancellationToken ct)
    {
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

        // Keyset pages, newest first (ADR-0048; the audit grows for 5 years): the page after a cursor starts at its moment, skipping
        // the rows of that same moment already shown (a handful at most), so no page re-reads what came before.
        var cursor = ExportCursor.Parse(q.After);
        if (cursor is { } c)
        {
            query = query.Where(e => e.RequestedAt <= c.At);
        }

        var rows = await query.OrderByDescending(e => e.RequestedAt).ThenByDescending(e => e.Id)
            .Skip(cursor?.SeenAtSameMoment ?? 0).Take(pageSize + 1).ToListAsync(ct);
        var items = rows.Take(pageSize).ToList();
        string? next = null;
        if (rows.Count > pageSize)
        {
            var last = items[^1].RequestedAt;
            var seen = items.Count(e => e.RequestedAt == last) + (cursor is { } before && before.At == last ? before.SeenAtSameMoment : 0);
            next = new ExportCursor(last, seen).ToString();
        }

        return new ExportPage(
            items.Select(e => View(e, Source(e.ListKey))).ToList(), total, next, pageSize,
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
                await NotifyEndedAsync(export.Id);
                return ActionOutcome.Done;
            case JobCancel.Requested:
                // The worker stops after the current page and the job's end marks it Canceled; written without the version, so the
                // worker's own save doesn't conflict (a cancel after the last page leaves it Ready, without CanceledBy).
                var by = access.Login;
                await db.Exports.Where(e => e.Id == id && (e.State == ExportState.Queued || e.State == ExportState.Running))
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.CanceledBy, by), ct); // Queued too: the worker may not have started it yet
                return ActionOutcome.Done;
            default:
                return ActionOutcome.Conflict("export-not-running"); // it ended meanwhile
        }
    }

    /// <summary>
    /// Tells the requester an Export ended, at most once (ADR-0048 §7): Ready or Failed in the worker, or canceled by someone else.
    /// It claims the Export first (<c>notified_at</c> from null); a notification that then fails gives the claim back, and
    /// <see cref="ExportsNotifier"/> tries again a minute later, so an Export that ended is never left unannounced.
    /// </summary>
    public async Task NotifyEndedAsync(Guid id)
    {
        var e = await db.Exports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, CancellationToken.None);
        var outcome = e switch
        {
            { Mode: ExportMode.Background, State: ExportState.Ready } => "ready",
            { Mode: ExportMode.Background, State: ExportState.Failed } => "failed",
            { State: ExportState.Canceled } when e.CanceledBy is { } by && by != e.RequestedBy => "canceled",
            _ => null,
        };
        var now = clock.GetUtcNow();
        if (e is null || outcome is null
            || await db.Exports.Where(x => x.Id == id && x.NotifiedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.NotifiedAt, now), CancellationToken.None) == 0)
        {
            return;
        }

        try
        {
            await notifications.NotifyAsync(ExportNotifications.Of(e.RequestedBy, e.Id, e.ListKey, Source(e.ListKey)?.Names ?? new Dictionary<string, string>(),
                outcome, outcome == "ready" ? e.RowsWritten : 0), CancellationToken.None);
        }
        catch (Exception)
        {
            await db.Exports.Where(x => x.Id == id && x.NotifiedAt == now).ExecuteUpdateAsync(s => s.SetProperty(x => x.NotifiedAt, (DateTimeOffset?)null), CancellationToken.None);
            throw;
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

        if (Source(export.ListKey) is not { } source || !MaySee(source, access) || (export.FullTaxIds && !access.Has(Permissions.ClientsExportTaxIds))
            || (export.Contacts && !access.Has(Permissions.ClientsExportContacts)))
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
            e.RequestedAt, e.StartedAt, e.FinishedAt, e.ExpiresAt, e.CanceledBy, e.Contacts, e.Labels());
    }
}

/// <summary><paramref name="Filters"/>: the filters as the screen shows them, to show in Filtros (descriptive only, bounded).</summary>
internal sealed record StartRequest(string? List, string? Query, string? Format, IReadOnlyList<string>? Filters = null);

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

internal sealed record ExportListQuery(bool All, string? Tab, ListCriteria<Export> Criteria, string? After = null, int PageSize = 50);

/// <summary>Where a keyset page of Exports starts: the moment of the last row shown, and how many rows of that moment were shown.</summary>
internal readonly record struct ExportCursor(DateTimeOffset At, int SeenAtSameMoment)
{
    public override string ToString() => $"{At.UtcTicks}.{SeenAtSameMoment}";

    public static ExportCursor? Parse(string? text)
    {
        var parts = (text ?? "").Split('.');
        return parts.Length == 2 && long.TryParse(parts[0], out var ticks) && ticks > 0 && ticks < DateTime.MaxValue.Ticks
            && int.TryParse(parts[1], out var seen) && seen is >= 0 and < 10_000
            ? new ExportCursor(new DateTimeOffset(ticks, TimeSpan.Zero), seen)
            : null;
    }
}

internal sealed record ExportView(
    Guid Id, string List, IReadOnlyDictionary<string, string> ListNames, string Query, string Format, string Mode, string RequestedBy, bool FullTaxIds,
    string State, int RowsExpected, int RowsWritten, int? Percent, int? SecondsLeft, long Bytes, string FileName, string? ErrorCode,
    DateTimeOffset RequestedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, DateTimeOffset? ExpiresAt, string? CanceledBy, bool Contacts,
    IReadOnlyList<string> Filters);

internal sealed record ExportTabCounts(int Running, int Ready, int All);

internal sealed record ExportPage(IReadOnlyList<ExportView> Items, int Total, string? Next, int PageSize, ExportTabCounts Counts);
