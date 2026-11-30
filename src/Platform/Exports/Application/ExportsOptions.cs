namespace LegalDesk.Platform.Exports.Application;

/// <summary>Operations settings of Exports (configuration section <c>Exports</c>, ADR-0048 §3, §6), the same for every Tenant.</summary>
public sealed class ExportsOptions
{
    public const string Section = "Exports";

    /// <summary>Up to this many rows, the file is written within the request; above it, in the worker.</summary>
    public int InlineRowLimit { get; set; } = 10_000;

    /// <summary>Above this many rows, an Export is refused (Excel and LibreOffice open at most 1,048,576).</summary>
    public int SafetyLimit { get; set; } = Tenancy.Contracts.Lists.ListCsv.SafetyLimit;

    /// <summary>Background Exports running at once per Tenant (more wait Queued).</summary>
    public int PerTenant { get; set; } = 2;

    /// <summary>Exports Queued or Running per User; one more is refused (429 <c>too-many-exports</c>).</summary>
    public int PerUser { get; set; } = 3;

    /// <summary>A running Export fails with <c>export-timeout</c> after this.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>A download link (presigned, or the API's one-use link) lasts this long.</summary>
    public TimeSpan LinkLifetime { get; set; } = TimeSpan.FromMinutes(5);
}
