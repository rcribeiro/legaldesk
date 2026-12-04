namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// A Person's name changed. Legal publishes an outbox message of this kind (no scope: identical pending ones coalesce) in the same
/// transaction as the rename; a module that shows Person names from a cache (Time &amp; Expense's review choices) handles it by
/// moving its own version stamp.
/// </summary>
public static class PersonNamesChanged
{
    public const string Kind = "person-names-changed";

    public const string Scope = "{}";
}
