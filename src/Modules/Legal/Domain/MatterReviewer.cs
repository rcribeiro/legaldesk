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

    /// <summary>
    /// Where this Other Reviewer stands among the Matter's Other Reviewers, from 0: the order a Pre-bill section's reviewer flow
    /// follows after the Matter Reviewer and the Responsible Partner (docs/specs/prebill-review.md §3.2; owner decision 2026-12-05).
    /// Not unique: a reorder rewrites every row of the Matter in one save; ties (none written by the platform) fall back to the
    /// Professional's id, so every reader gets the same order on PostgreSQL and Oracle.
    /// </summary>
    public int Position { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), <c>ldesk.cad_caso_revisores</c>; null for rows added here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key (<c>ID_CASO_REVISOR</c>) of the first legacy row for this pair.</summary>
    public string? LegacyId { get; private set; }

    internal static MatterReviewer Of(
        Guid matterId, Guid professionalId, int position, string user, DateTimeOffset now, string? legacySource = null, string? legacyId = null) =>
        new()
        {
            MatterId = matterId,
            ProfessionalId = professionalId,
            Position = position,
            AddedBy = user,
            AddedAt = now,
            LegacySource = legacySource,
            LegacyId = legacyId,
        };

    internal void MoveTo(int position) => Position = position;
}
