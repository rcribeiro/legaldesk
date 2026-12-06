using System.Data.Common;

namespace LegalDesk.Platform.Identity.Contracts;

/// <summary>
/// Reads and changes the grants of the built-in Profiles in bulk, in the caller's transaction (ADR-0059 §2: a Workflow Template is
/// applied in one transaction with its Settings). It applies the same rules as the Profiles screen: the privileged-Profile guard
/// (ADR-0036 §6), view follows edit (<see cref="ViewFollowsEdit"/>), each touched Profile's version incremented, one
/// <c>access_change</c> row per Profile with its source, and the access generation incremented once.
/// </summary>
public interface IProfileGrants
{
    /// <summary>
    /// The built-in Profiles the Tenant still has, the Administrator excepted, with their grants and versions, and the access generation.
    /// With a <paramref name="transaction"/>, read on its connection.
    /// </summary>
    Task<BuiltInProfileGrants> ReadAsync(ProfileGrantsActor actor, DbTransaction? transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the touched Profiles (by id) and the access generation, in that order, checks the versions read, then writes the plan.
    /// Nothing is written unless the outcome is <see cref="ProfileGrantsOutcome.Applied"/>; the caller rolls the transaction back otherwise.
    /// </summary>
    Task<ProfileGrantsResult> ApplyAsync(ProfileGrantPlan plan, ProfileGrantsActor actor, string source, DbTransaction transaction, CancellationToken cancellationToken);
}

/// <summary>Who reads or applies a plan: their sign-in, and whether their Active Profile is the Administrator (ADR-0036 §6).</summary>
public sealed record ProfileGrantsActor(string Login, bool ActsAsAdministrator)
{
    public static ProfileGrantsActor From(AccessSnapshot access) => new(access.Login, access.ActsAsAdministrator);
}

/// <summary>The built-in Profiles (Administrator excepted) and the access generation, as read.</summary>
public sealed record BuiltInProfileGrants(IReadOnlyList<BuiltInProfileState> Profiles, long AccessGeneration);

/// <summary>
/// One built-in Profile as it is now. <paramref name="ChangeableByActor"/>: false when it is privileged (it grants <c>profiles.manage</c>)
/// and the reader is not acting as Administrator (ADR-0036 §6). <paramref name="LastChangedAt"/> and <paramref name="LastChangedBy"/>: its
/// latest history row, for display.
/// </summary>
public sealed record BuiltInProfileState(
    Guid Id, string BuiltInKey, string Name, int Version, IReadOnlySet<string> Granted, bool ChangeableByActor,
    DateTimeOffset? LastChangedAt, string? LastChangedBy);

/// <summary>
/// The grants to add and remove per Profile, with the versions read: <paramref name="AccessGeneration"/> and each touched Profile's version.
/// </summary>
public sealed record ProfileGrantPlan(IReadOnlyList<ProfileGrantChange> Changes, long AccessGeneration);

public sealed record ProfileGrantChange(Guid ProfileId, int Version, IReadOnlySet<string> Add, IReadOnlySet<string> Remove);

public enum ProfileGrantsOutcome
{
    Applied,

    /// <summary>A Profile or the access changed since they were read: 409 <c>stale</c>.</summary>
    Stale,

    /// <summary>A change to a privileged Profile by a User not acting as Administrator: 403 <c>administrator-only</c>.</summary>
    AdministratorOnly,

    /// <summary>The plan would leave an edit Permission without its view: 422 <c>view-follows-edit</c>.</summary>
    ViewFollowsEdit,

    /// <summary>A Profile that is not built-in, the Administrator, an unknown Permission, or a Profile that no longer exists: 422.</summary>
    Invalid,
}

/// <summary><paramref name="Changed"/>: how many grants were added or removed; <paramref name="Profiles"/>: how many Profiles changed.</summary>
public sealed record ProfileGrantsResult(ProfileGrantsOutcome Outcome, int Changed, int Profiles, string? Message = null);

/// <summary>
/// "View follows edit" (docs/specs/access-by-permission.md; workflow-templates.md §3.2 rule 3): whoever holds a Permission that acts on
/// some data also holds the Permission to see it. <c>prebills.review-own</c> is not in the list: a Section Reviewer sees their own
/// sections through <i>Minhas revisões</i> without seeing every Pre-bill (prebill-review.md §3.13).
/// </summary>
public static class ViewFollowsEdit
{
    /// <summary>Each acting Permission and the view Permission it needs. Keys not yet in the catalogue are harmless here.</summary>
    public static IReadOnlyDictionary<string, string> ViewOf { get; } = Build();

    /// <summary>The acting Permissions <paramref name="granted"/> holds without their view.</summary>
    public static IEnumerable<(string Edit, string View)> Missing(IReadOnlySet<string> granted) =>
        ViewOf.Where(p => granted.Contains(p.Key) && !granted.Contains(p.Value)).Select(p => (p.Key, p.Value));

    private static Dictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string view, params string[] edits)
        {
            foreach (var edit in edits)
            {
                map[edit] = view;
            }
        }

        Add(Permissions.PrebillsView,
            Permissions.PrebillsReviewEdit, Permissions.PrebillsDelegate, Permissions.PrebillsForward, Permissions.PrebillsRecall,
            Permissions.PrebillsCancel, "prebills.lower-total", "prebills.raise-total");
        Add(Permissions.InvoicesView,
            Permissions.DraftInvoicesIssue, Permissions.DraftInvoicesApprove, Permissions.DraftInvoicesCancel,
            Permissions.InvoicesIssue, Permissions.InvoicesIssueUnapproved, "invoices.send", Permissions.InvoicesReissue, Permissions.InvoicesCancel);
        Add(Permissions.TimeEntriesViewBilling,
            Permissions.TimeEntriesBillingReview, Permissions.TimeEntriesBillingReviewAny, Permissions.TimeEntriesEditBillableTime,
            Permissions.TimeEntriesEditNarrative, Permissions.TimeEntriesTransfer, Permissions.TimeEntriesEditDay,
            Permissions.TimeEntriesRecordOnReview, Permissions.TimeEntriesSetBillable, Permissions.TimeEntriesChangeBilledAs,
            Permissions.TimeEntriesChangeActivityType, Permissions.TimeEntriesEditProductiveTime, "time-entries.write-off");
        Add(Permissions.BillingArrangementsView, Permissions.BillingArrangementsEdit, Permissions.BillingArrangementsFeeTypes);
        Add(Permissions.RatesView, Permissions.RatesEdit);
        return map;
    }
}
