using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Exports.Domain;

/// <summary>
/// An Export (glossary): one list written to a file for one User, and the audit record of it (ADR-0048 §1, §9): who, with which
/// Active Profile, which list, filters and sort, whether CPFs were unmasked, when, how many rows, the outcome. Kept 5 years; its file for
/// the Tenant Setting <c>exports.fileRetentionDays</c> after it is Ready.
/// </summary>
public sealed class Export : IVersioned
{
    public const int ListKeyMaxLength = 60;
    public const int QueryMaxLength = 2000;
    public const int FileNameMaxLength = 200;
    public const int CodeMaxLength = 60;

    /// <summary>How long Export records are kept (decided by the product owner 2026-11-30; DPO to review).</summary>
    public static readonly TimeSpan RecordsKeptFor = TimeSpan.FromDays(5 * 365);

    private Export()
    {
        ListKey = Format = RequestedBy = FileName = "";
    }

    public Guid Id { get; private set; }

    public string ListKey { get; private set; }

    /// <summary>
    /// The list's query string as the User had it (filters, search, status tab, sort); null for none (Oracle stores an empty text as
    /// NULL, ADR-0026).
    /// </summary>
    public string? Query { get; private set; }

    /// <summary>
    /// The filters as the requester's screen showed them when they asked ("Situação é Ativo", "Busca: “silva”"), one per line, in
    /// their language: what My Exports and Administração › Exportações show in Filtros. Descriptive only; <see cref="Query"/> is
    /// what the file was made from. Null when the screen sent none (older Exports, the API).
    /// </summary>
    public string? FilterLabels { get; private set; }

    public const int FilterLabelsMaxLength = 2000;

    /// <summary>At most this many labels, each at most <see cref="FilterLabelMaxLength"/> characters.</summary>
    public const int FilterLabelsMax = 20;

    public const int FilterLabelMaxLength = 200;

    /// <summary><c>csv</c> (XLSX later).</summary>
    public string Format { get; private set; }

    public ExportMode Mode { get; private set; }

    public string RequestedBy { get; private set; }

    /// <summary>The Active Profile when it was requested; the worker runs with it (ADR-0048 §8).</summary>
    public Guid ProfileId { get; private set; }

    /// <summary>
    /// The requester's token had the <c>tenant-admin</c> realm role when they asked (audit only: the worker reads the role as of the
    /// User's latest sign-in).
    /// </summary>
    public bool SignInAdministrator { get; private set; }

    /// <summary>The file shows CPFs unmasked (<c>clients.export-tax-ids</c>).</summary>
    public bool FullTaxIds { get; private set; }

    /// <summary>The file has the Clients' main e-mail, phone and Social Profile (<c>clients.export-contacts</c>, ADR-0035).</summary>
    public bool Contacts { get; private set; }

    /// <summary>
    /// The language the file is written in (<c>pt-BR</c>, <c>en</c>, <c>es</c>): the requester's when the Export was asked for
    /// (docs/specs/exports.md §4.9), so a file written later in the worker speaks the same. Null on Exports from before it.
    /// </summary>
    public string? Language { get; private set; }

    public const int LanguageMaxLength = 5;

    public ExportState State { get; private set; }

    /// <summary>Rows counted when it was requested, then again when the worker starts.</summary>
    public int RowsExpected { get; private set; }

    public int RowsWritten { get; private set; }

    public long Bytes { get; private set; }

    public string? FileKey { get; private set; }

    public string FileName { get; private set; }

    public string? ErrorCode { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>When the file is deleted (Ready), or was (Expired).</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    public string? CanceledBy { get; private set; }

    /// <summary>The worker's job (background Exports).</summary>
    public Guid? JobId { get; private set; }

    /// <summary>SHA-256 of the one-use download token, while one is outstanding (stores that can't sign links, ADR-0048 §4).</summary>
    public string? DownloadTokenHash { get; private set; }

    public DateTimeOffset? DownloadTokenExpiresAt { get; private set; }

    /// <summary>Who the outstanding one-use token was issued to: the download is recorded for them when the file is served.</summary>
    public string? DownloadTokenFor { get; private set; }

    /// <summary>
    /// A Failed or Canceled Export's file key was cleared (any part written was deleted), so the clean-up stops looking at it.
    /// </summary>
    public bool FilesCleared { get; private set; }

    /// <summary>When the requester was told it ended (null while not yet, or when there is nothing to tell).</summary>
    public DateTimeOffset? NotifiedAt { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static Export Request(
        string listKey, string query, string format, string requestedBy, Guid profileId, bool signInAdministrator, bool fullTaxIds, int rows,
        string fileName, bool inline, DateTimeOffset now, bool contacts = false, string? language = null, IEnumerable<string>? filterLabels = null) => new()
        {
            Id = Guid.CreateVersion7(now),
            ListKey = listKey,
            Query = query.Length == 0 ? null : query,
            Format = format,
            Mode = inline ? ExportMode.Inline : ExportMode.Background,
            RequestedBy = requestedBy,
            ProfileId = profileId,
            SignInAdministrator = signInAdministrator,
            FullTaxIds = fullTaxIds,
            Contacts = contacts,
            Language = language,
            FilterLabels = LabelsText(filterLabels),
            State = ExportState.Queued,
            RowsExpected = rows,
            FileName = fileName,
            RequestedAt = now,
        };

    /// <summary>The labels as stored: trimmed, one line each, control characters out, bounded in count and length.</summary>
    public static string? LabelsText(IEnumerable<string>? labels)
    {
        if (labels is null)
        {
            return null;
        }

        var kept = new List<string>();
        var length = 0;
        foreach (var raw in labels.Take(FilterLabelsMax))
        {
            var label = new string((raw ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            if (label.Length == 0)
            {
                continue;
            }

            label = label.Length > FilterLabelMaxLength ? label[..(FilterLabelMaxLength - 1)] + "…" : label;
            if (length + label.Length + 1 > FilterLabelsMaxLength)
            {
                break;
            }

            kept.Add(label);
            length += label.Length + 1;
        }

        return kept.Count == 0 ? null : string.Join('\n', kept);
    }

    /// <summary>The stored labels as a list (empty when none).</summary>
    public IReadOnlyList<string> Labels() => FilterLabels is { } text ? text.Split('\n') : [];

    public string FileKeyFor() => $"exports/{Id:N}/{FileName}";

    public void Start(int rows, DateTimeOffset now)
    {
        State = ExportState.Running;
        RowsExpected = rows;
        RowsWritten = 0;
        StartedAt = now;
        ErrorCode = null;
    }

    public void Ready(int rows, long bytes, DateTimeOffset now, TimeSpan keepFileFor)
    {
        State = ExportState.Ready;
        CanceledBy = null; // a cancel that came after the last page changed nothing
        RowsWritten = rows;
        Bytes = bytes;
        FileKey = FileKeyFor();
        FinishedAt = now;
        ExpiresAt = now + keepFileFor;
    }

    public void Fail(string code, DateTimeOffset now)
    {
        State = ExportState.Failed;
        ErrorCode = code;
        FinishedAt = now;
    }

    public void Cancel(string by, DateTimeOffset now)
    {
        State = ExportState.Canceled;
        CanceledBy ??= by;
        FinishedAt = now;
    }

    /// <summary>The file is gone (its retention ended, or the requester deleted it); the record stays.</summary>
    public void Expire(DateTimeOffset now, string? code = null)
    {
        State = ExportState.Expired;
        FileKey = null;
        ExpiresAt = now;
        ErrorCode = code;
        DownloadTokenHash = null;
        DownloadTokenExpiresAt = null;
        DownloadTokenFor = null;
    }

    public void IssueDownloadToken(string hash, DateTimeOffset expiresAt, string issuedTo)
    {
        DownloadTokenHash = hash;
        DownloadTokenExpiresAt = expiresAt;
        DownloadTokenFor = issuedTo;
    }
}

/// <summary>Stored as text, with a CHECK constraint.</summary>
public enum ExportState
{
    Queued,
    Running,
    Ready,
    Failed,
    Canceled,
    Expired,
}

public enum ExportMode
{
    Inline,
    Background,
}

/// <summary>One download of an Export's file (<c>export_download</c>, ADR-0048 §9).</summary>
public sealed class ExportDownload
{
    private ExportDownload()
    {
        DownloadedBy = "";
    }

    public Guid Id { get; private set; }

    public Guid ExportId { get; private set; }

    public string DownloadedBy { get; private set; }

    public DateTimeOffset DownloadedAt { get; private set; }

    /// <summary>
    /// <see cref="ExportDownloadVia.Api"/>: the API served the file (recorded when it did). <see cref="ExportDownloadVia.SignedLink"/>:
    /// a presigned link was issued (recorded then; the store serves it, valid for minutes, and can't tell the API it did).
    /// </summary>
    public ExportDownloadVia Via { get; private set; }

    public static ExportDownload Of(Guid exportId, string by, ExportDownloadVia via, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), ExportId = exportId, DownloadedBy = by, Via = via, DownloadedAt = now };
}

public enum ExportDownloadVia
{
    Api,
    SignedLink,
}
