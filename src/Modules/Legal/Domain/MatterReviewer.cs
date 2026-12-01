namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// One of a Matter's Other Reviewers (glossary; ADR-0053 §3; docs/specs/time-review-by-matter.md §3.1): a Professional
/// besides the Responsible Partner and the Matter Reviewer who reviews the Matter's time (LegalDesk 12 <c>CAD_CASO_REVISORES</c>).
/// The foreign key to <c>professional</c> is added by Time &amp; Expense's migration <c>MatterReviewerProfessional</c> (ADR-0051).
/// </summary>
public sealed class MatterReviewer
{
    /// <summary>At most this many Other Reviewers on a Matter (<c>too-many-reviewers</c>).</summary>
    public const int Limit = 20;

    private MatterReviewer()
    {
        AddedBy = "";
    }

    public Guid MatterId { get; private set; }
    public Guid ProfessionalId { get; private set; }
    public string AddedBy { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), <c>ldesk.cad_caso_revisores</c>; null for rows added here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key (<c>ID_CASO_REVISOR</c>) of the first legacy row for this pair.</summary>
    public string? LegacyId { get; private set; }

    internal static MatterReviewer Of(Guid matterId, Guid professionalId, string user, DateTimeOffset now, string? legacySource = null, string? legacyId = null) =>
        new() { MatterId = matterId, ProfessionalId = professionalId, AddedBy = user, AddedAt = now, LegacySource = legacySource, LegacyId = legacyId };
}
