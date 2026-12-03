namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// Read access to Professionals for modules migrated before Time &amp; Expense (ADR-0051 §4), e.g. Legal's Responsible Partner
/// and Matter Reviewer. Their foreign keys to <c>professional</c> are added by Time &amp; Expense's migrations; whether a
/// Professional may hold a role on a day is read here. Professionals are created and changed only through Time &amp; Expense.
/// </summary>
public interface IProfessionalDirectory
{
    /// <summary>
    /// The Professionals with these ids, with the partner flag of the Professional Period of <paramref name="on"/>'s month and
    /// whether they work for the Tenant on that day. Ids that are no Professional are left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ProfessionalSummary>> GetAsync(IReadOnlyCollection<Guid> ids, DateOnly on, CancellationToken cancellationToken);

    /// <summary>Pre-load: the Professionals migrated from these legacy rows (source <c>ldesk.cad_profissional</c>), by legacy ID.</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken);

    /// <summary>The Professional whose User signs in as <paramref name="login"/> (case-insensitive), or null: one query by the unique index on login.</summary>
    Task<Guid?> OfLoginAsync(string login, CancellationToken cancellationToken);
}

/// <summary>
/// A Professional as other modules see it on a day. <paramref name="Name"/> is the display name, or the Person's name;
/// <paramref name="Active"/> means it works for the Tenant that day (status active and no exit date before it). <paramref name="Login"/>
/// is its User's sign-in name (lower case), null when it has no User.
/// </summary>
public sealed record ProfessionalSummary(Guid Id, string Initials, string Name, bool Active, bool Partner, bool Reviewer, string? Login = null)
{
    /// <summary>
    /// May be a Client's or Matter's Responsible Partner, or a Matter Reviewer (ADR-0051 §4): active, and a partner that month
    /// or flagged Reviewer (LegalDesk 12 offers the same Professionals for "Responsável").
    /// </summary>
    public bool CanBeResponsible => Active && (Partner || Reviewer);
}
