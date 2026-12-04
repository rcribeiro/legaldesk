namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// What a reviewer may pick when editing a Time Entry in a grid cell (docs/specs/prebill-review-ux-v2.md §4.1): the active Activity
/// Types and the active Professionals a line may be billed as, each with the Category of the month asked. A short Tenant list
/// (≤ 200 types, ≤ 2,000 Professionals); the edit itself checks every choice again.
/// </summary>
public interface IReviewEditChoices
{
    /// <summary>The active Activity Types by name, and the active Professionals by initials with their Category of <paramref name="month"/>.</summary>
    Task<ReviewEditChoices> ListAsync(DateOnly month, CancellationToken cancellationToken);

    /// <summary>
    /// What decides whether cached choices are still current, for a cache key: a version stamp that every change to an Activity Type,
    /// a Professional or a Professional Period moves in its own transaction, as do a Person merge and (through the outbox, within
    /// seconds) a Person rename. One query.
    /// </summary>
    Task<string> StampAsync(CancellationToken cancellationToken);
}

/// <summary>The choices of <see cref="IReviewEditChoices"/>.</summary>
public sealed record ReviewEditChoices(IReadOnlyList<ActivityTypeChoice> ActivityTypes, IReadOnlyList<BilledAsChoice> Professionals);

/// <summary>An active Activity Type; <paramref name="ZeroesBillableTime"/>: given to an entry on review, it bills no time.</summary>
public sealed record ActivityTypeChoice(Guid Id, string Name, bool ZeroesBillableTime);

/// <summary>An active Professional: its initials, display name (or its Person's name) and the Category of the month asked.</summary>
public sealed record BilledAsChoice(Guid Id, string Initials, string Name, Guid? CategoryId);
