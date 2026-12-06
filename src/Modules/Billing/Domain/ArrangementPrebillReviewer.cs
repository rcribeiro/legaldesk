namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// One of a Billing Arrangement's Pre-bill Reviewers (glossary; ADR-0060 §2.3; billing-arrangements.md §1.4): an ordered list of up to
/// <see cref="Limit"/> Professionals who review a section of the arrangement's Pre-bill when its Matter's route (and its parent's) gives
/// nobody who may review. It replaces the route; it is not a sign-off after it. <see cref="Position"/> is the order (0 first), renumbered
/// with no gaps on every save; readers break ties by Professional.
/// </summary>
public sealed class ArrangementPrebillReviewer
{
    public const int Limit = 10;

    private ArrangementPrebillReviewer()
    {
        AddedBy = "";
    }

    public Guid ArrangementId { get; private set; }

    public Guid ProfessionalId { get; private set; }

    public int Position { get; private set; }

    public string AddedBy { get; private set; }

    public DateTimeOffset AddedAt { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    internal static ArrangementPrebillReviewer Of(Guid arrangementId, Guid professionalId, int position, string user, DateTimeOffset now, string? legacySource = null, string? legacyId = null) => new()
    {
        ArrangementId = arrangementId,
        ProfessionalId = professionalId,
        Position = position,
        AddedBy = user,
        AddedAt = now,
        LegacySource = legacySource,
        LegacyId = legacyId,
    };

    internal void MoveTo(int position) => Position = position;
}
