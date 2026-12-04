namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// The version stamp of what a reviewer may pick in the Pre-bill grid's comboboxes (Activity Types, Professionals and the names
/// they show; docs/specs/prebill-review-ux-v2.md §4.1): one row, incremented in the same transaction as every change to an
/// Activity Type, a Professional or a Professional Period (<c>TimeExpenseDbContext.SaveChangesAsync</c>), after a Person merge
/// moves Professionals, and when Legal renames a Person (<c>PersonNamesChanged</c>, through the outbox). Billing caches the choices
/// under this number, so the first read after a change, on any API instance, loads them again.
/// </summary>
public sealed class ChoicesGeneration
{
    /// <summary>The only row's key.</summary>
    public const int RowId = 1;

    public int Id { get; private set; } = RowId;

    public long Value { get; private set; }
}
