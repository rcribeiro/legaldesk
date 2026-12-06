namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// What one file holds (docs/specs/invoices.md §3.8.1, "Two document kinds"): the invoice letter (<i>carta de cobrança</i>), the invoice
/// report (<i>relatório da fatura</i>), both in one file (the delivery <c>combined</c>), or a volume of the complete time detail.
/// </summary>
public enum InvoiceDocumentPart
{
    Letter,
    Report,
    Combined,
    TimeDetail,
}

public enum InvoiceDocumentState
{
    /// <summary>Written with the Draft Invoice or Invoice (or by a regenerate); its job renders it.</summary>
    Queued,

    /// <summary>The PDF is in the file store.</summary>
    Ready,

    /// <summary>Its job failed after its retries; <see cref="InvoiceDocument.ErrorCode"/> says why. <i>Tentar de novo</i> writes a new version.</summary>
    Failed,
}

/// <summary>Where a document came from: rendered by the platform, or a legacy PDF copied by the Pre-load (§6.4, version 0).</summary>
public enum InvoiceDocumentOrigin
{
    Platform,
    Legacy,
}

/// <summary>
/// One rendered (or to be rendered) PDF of a Draft Invoice or Invoice (<c>invoice_document</c>, docs/specs/invoices.md §3.8.4): its owner,
/// part, language, volume and version, the templates and Print Model it used, and the file the winning attempt wrote. Written in the Issuance
/// commit together with its job, so an issued document never lacks its row; never deleted (§3.8.4 "Retention").
/// </summary>
public sealed class InvoiceDocument
{
    public const int FileKeyMaxLength = 400;
    public const int SectionsMaxLength = 2000;

    /// <summary>The language of a legacy document whose language the legacy doesn't record (ISO 639 "undetermined").</summary>
    public const string UndeterminedLanguage = "und";

    private InvoiceDocument()
    {
        Language = RequestedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The Draft Invoice or Invoice.</summary>
    public Guid OwnerId { get; private set; }

    public SeriesDocument OwnerKind { get; private set; }
    public InvoiceDocumentOrigin Origin { get; private set; }
    public InvoiceDocumentPart Part { get; private set; }

    /// <summary>The file's language (the report's for a combined file); <see cref="UndeterminedLanguage"/> for a legacy file that doesn't say.</summary>
    public string Language { get; private set; }

    /// <summary>1 for a file that is not a time-detail volume.</summary>
    public int Volume { get; private set; }

    /// <summary>1 for the file written at issue, each regenerate adds one; 0 for a legacy file.</summary>
    public int DocumentVersion { get; private set; }

    /// <summary>The issue date's year, which the file key starts with.</summary>
    public int Year { get; private set; }

    /// <summary>
    /// What the file holds, in order, as JSON (<see cref="DocumentSection"/>): each section's part, template code and version (null for a
    /// built-in template) and language. Null for a legacy file.
    /// </summary>
    public string? Sections { get; private set; }

    public int? PrintModelVersion { get; private set; }

    /// <summary>The renderer that wrote the file (<c>stub</c>, <c>telerik</c>); null until it is ready.</summary>
    public string? Renderer { get; private set; }

    /// <summary>The key of the file the winning attempt wrote (the store adds the Tenant prefix); null until it is ready.</summary>
    public string? FileKey { get; private set; }

    /// <summary>The job attempt that wrote <see cref="FileKey"/> (§3.8.4 "fenced by attempt").</summary>
    public int? Attempt { get; private set; }

    public long? SizeBytes { get; private set; }

    /// <summary>SHA-256 of the file, lowercase hex.</summary>
    public string? Sha256 { get; private set; }

    public InvoiceDocumentState State { get; private set; }
    public string? ErrorCode { get; private set; }
    public string RequestedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? GeneratedAt { get; private set; }

    /// <summary>A queued file of <paramref name="owner"/>, version <paramref name="documentVersion"/> (§3.8.4 "Rows first").</summary>
    public static InvoiceDocument Queue(
        Guid owner, SeriesDocument ownerKind, InvoiceDocumentPart part, string language, int documentVersion, IReadOnlyList<DocumentSection> sections, int printModelVersion,
        DateOnly issueDate, string requestedBy, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OwnerId = owner,
            OwnerKind = ownerKind,
            Origin = InvoiceDocumentOrigin.Platform,
            Part = part,
            Language = language,
            Volume = 1,
            DocumentVersion = documentVersion,
            Year = issueDate.Year,
            Sections = System.Text.Json.JsonSerializer.Serialize(sections, SectionJson),
            PrintModelVersion = printModelVersion,
            State = InvoiceDocumentState.Queued,
            RequestedBy = requestedBy,
            CreatedAt = now,
        };

    public IReadOnlyList<DocumentSection> SectionList() =>
        Sections is null ? [] : System.Text.Json.JsonSerializer.Deserialize<List<DocumentSection>>(Sections, SectionJson) ?? [];

    private static readonly System.Text.Json.JsonSerializerOptions SectionJson = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.KebabCaseLower) },
    };

    /// <summary>
    /// The key attempt <paramref name="attempt"/> writes the file at (§3.8.4 "Output"):
    /// <c>invoices/{yyyy}/{ownerId}/v{n}/{part}[-{volume}].{lang}.a{attempt}.pdf</c>, only ids, digits and codes.
    /// </summary>
    public string KeyFor(int attempt) =>
        $"invoices/{Year:D4}/{OwnerId:N}/v{DocumentVersion}/{PartCode(Part)}{(Part == InvoiceDocumentPart.TimeDetail ? $"-{Volume}" : "")}.{Language}.a{attempt}.pdf";

    public static string PartCode(InvoiceDocumentPart part) => part switch
    {
        InvoiceDocumentPart.Letter => "letter",
        InvoiceDocumentPart.Report => "report",
        InvoiceDocumentPart.Combined => "combined",
        _ => "time-detail",
    };
}

/// <summary>One section of a document file: the part it prints, its template (code, version; null version: built-in) and its language.</summary>
public sealed record DocumentSection(InvoiceDocumentPart Part, string TemplateCode, int? TemplateVersion, string Language);

public enum DocumentDownloadVia
{
    /// <summary>A short-lived signed link to the store (ADR-0048 §4).</summary>
    SignedLink,

    /// <summary>A one-use token the API redeems by streaming the file, for stores that can't sign links.</summary>
    ApiStream,
}

/// <summary>
/// One download of a document (<c>invoice_document_download</c>, §3.8.4): who and when, and for stores that can't sign links the one-use
/// token (its SHA-256, expiry and when it was redeemed). The audit record of who took an Invoice's PDF.
/// </summary>
public sealed class InvoiceDocumentDownload
{
    private InvoiceDocumentDownload()
    {
        By = "";
    }

    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public string By { get; private set; }
    public DateTimeOffset At { get; private set; }
    public DocumentDownloadVia Via { get; private set; }
    public string? TokenHash { get; private set; }
    public DateTimeOffset? TokenExpiresAt { get; private set; }
    public DateTimeOffset? RedeemedAt { get; private set; }

    public static InvoiceDocumentDownload Of(Guid document, string by, DocumentDownloadVia via, string? tokenHash, DateTimeOffset? expires, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            DocumentId = document,
            By = by,
            At = now,
            Via = via,
            TokenHash = tokenHash,
            TokenExpiresAt = expires,
        };
}
