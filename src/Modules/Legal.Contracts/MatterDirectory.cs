namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Read access to Matters for the modules that record work against them (ADR-0031 §4), e.g. Time Entries in
/// Time &amp; Expense. A foreign key proves a Matter exists; whether it is closed or has time entries blocked is read here.
/// Matters are created and changed only through Legal's own API.
/// </summary>
public interface IMatterDirectory
{
    /// <summary>The Matters with these ids, with their Client's code and name.</summary>
    Task<IReadOnlyDictionary<Guid, MatterSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The ids of a Client's Matters (to filter records by Client).</summary>
    Task<IReadOnlyList<Guid>> IdsOfClientAsync(Guid clientId, CancellationToken cancellationToken);

    /// <summary>The ids of several Clients' Matters, in one query per 500 Clients.</summary>
    Task<IReadOnlyList<Guid>> IdsOfClientsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken);

    /// <summary>The ids of every Matter (the Coverage Check's repair pass: a few hundred thousand ids at most).</summary>
    Task<IReadOnlyList<Guid>> AllIdsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Who reviews these Matters' time now (ADR-0053 §3, the Matter route): the Responsible Partner, the Matter Reviewer and the
    /// Other Reviewers (in their stored order), read from the Matters themselves (one query on <c>matter</c> and one on <c>matter_reviewer</c> per 500
    /// Matters). Authorization of review actions reads this, never a read model. Ids that are no Matter are left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, MatterReviewers>> ReviewersAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken cancellationToken);

    /// <summary>
    /// The reviewers of the Matters after <paramref name="after"/> in id order, at most <paramref name="limit"/> (keyset; the
    /// Matter review route's reconciliation pages the whole table with it, ADR-0053).
    /// </summary>
    Task<IReadOnlyList<MatterReviewers>> ReviewersAfterAsync(Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Every descendant of these Matters (children, their children, …), one query per level of 500 parents (index on
    /// <c>parent_matter_id</c>); a Matter's children are few. A child is billed by its parent's arrangements (ADR-0045, rule 16).
    /// </summary>
    Task<IReadOnlyList<Guid>> DescendantsAsync(IReadOnlyCollection<Guid> parentIds, CancellationToken cancellationToken);

    /// <summary>
    /// The Matters that have a Parent Matter, with it, after <paramref name="after"/> in id order, at most <paramref name="limit"/> (keyset;
    /// Billing's nightly check pages every child with it, rule 16).
    /// </summary>
    Task<IReadOnlyList<(Guid MatterId, Guid ParentMatterId)>> ParentLinksAfterAsync(Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>Pre-load: the Matters migrated from these legacy rows (source <c>ldesk.cad_caso</c>), by legacy ID.</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken);
}

/// <summary>
/// A Matter as other modules see it. <paramref name="ClosedOn"/> is set while the Matter is closed; <paramref name="Active"/>
/// false only hides it from pickers. <paramref name="ParentMatterId"/> is the legal Parent Matter (ADR-0024; Rate Rules inherit along it, ADR-0039 §2). <paramref name="Code"/> is the Matter Code (ADR-0049), how every screen writes the Matter. <paramref name="OfficeId"/> is the Matter's Office and <paramref name="ResponsiblePartnerId"/> its Responsible Partner (both filled by <c>GetAsync</c>).
/// </summary>
public sealed record MatterSummary(
    Guid Id, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, bool Closed, DateOnly? ClosedOn,
    bool TimeEntriesBlocked, bool Active, DateOnly OpenedOn = default, string Code = "", Guid? ParentMatterId = null, Guid? OfficeId = null, string? LegacyId = null,
    Guid? ResponsiblePartnerId = null);

/// <summary>A Matter's role a Professional holds on its review route (ADR-0053 §3).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<MatterReviewRole>))]
public enum MatterReviewRole
{
    /// <summary>The Matter's Responsible Partner.</summary>
    Responsible,

    /// <summary>The Matter Reviewer.</summary>
    Reviewer,

    /// <summary>One of the Other Reviewers.</summary>
    Other,
}

/// <summary>
/// The Professionals on a Matter's review route (ADR-0053 §3), with the Matter's code and Client for read models that list
/// "the Matters I review". The Other Reviewers never repeat the Responsible Partner or the Matter Reviewer.
/// </summary>
/// <param name="ParentMatterId">The Matter's parent, when it is a child Matter (a Pre-bill flow falls back to the parent's route, ADR-0060).</param>
public sealed record MatterReviewers(
    Guid MatterId, string Code, Guid ClientId, Guid? ResponsiblePartnerId, Guid? ReviewerProfessionalId, IReadOnlyList<Guid> OtherReviewerIds,
    Guid? ParentMatterId = null)
{
    /// <summary>The role <paramref name="professionalId"/> holds on this Matter's route, the strongest first; null when none.</summary>
    public MatterReviewRole? RoleOf(Guid professionalId) =>
        professionalId == ResponsiblePartnerId ? MatterReviewRole.Responsible
        : professionalId == ReviewerProfessionalId ? MatterReviewRole.Reviewer
        : OtherReviewerIds.Contains(professionalId) ? MatterReviewRole.Other
        : null;

    /// <summary>Every Professional on the route with their role (a Professional at most once, with the strongest role).</summary>
    public IEnumerable<(Guid ProfessionalId, MatterReviewRole Role)> Route()
    {
        if (ResponsiblePartnerId is { } responsible)
        {
            yield return (responsible, MatterReviewRole.Responsible);
        }

        if (ReviewerProfessionalId is { } reviewer && reviewer != ResponsiblePartnerId)
        {
            yield return (reviewer, MatterReviewRole.Reviewer);
        }

        foreach (var other in OtherReviewerIds.Where(o => o != ResponsiblePartnerId && o != ReviewerProfessionalId).Distinct())
        {
            yield return (other, MatterReviewRole.Other);
        }
    }

    /// <summary>
    /// The order a Pre-bill section's reviewer flow follows on this route (docs/specs/prebill-review.md §3.2; owner decision
    /// 2026-12-05, Q1, reversing 2026-12-02): the Matter Reviewer, then the Responsible Partner, then the Other Reviewers in their
    /// stored order, each once. SISJURI's section reviewer is <c>NVL(revisor, socio_responsavel)</c> and LegalDesk 12 fills its
    /// Matter Reviewer the same way, so the Matter Reviewer comes first.
    /// </summary>
    public IEnumerable<Guid> PrebillFlowOrder()
    {
        if (ReviewerProfessionalId is { } reviewer)
        {
            yield return reviewer;
        }

        if (ResponsiblePartnerId is { } responsible && responsible != ReviewerProfessionalId)
        {
            yield return responsible;
        }

        foreach (var other in OtherReviewerIds.Where(o => o != ResponsiblePartnerId && o != ReviewerProfessionalId).Distinct())
        {
            yield return other;
        }
    }
}

/// <summary>
/// Told when Matters' review routes may have changed (ADR-0053 §3): a Matter created or saved with another Responsible
/// Partner, Matter Reviewer, Other Reviewers or code, or its code rewritten (ADR-0052). Time &amp; Expense implements it to keep
/// its Matter review route read model. Called after Legal's save commits, so a handler must be idempotent; a failure is
/// logged and repaired by the nightly reconciliation, never undoing the User's save.
/// </summary>
public interface IMatterReviewRouteHandler
{
    Task OnMatterReviewersChangedAsync(IReadOnlyCollection<MatterReviewers> matters, CancellationToken cancellationToken);
}
