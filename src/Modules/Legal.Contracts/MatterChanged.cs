namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// What a Matter shows by changed: its code, title, Client or Responsible Partner, or its Client's code or Person (a merge). Legal publishes an outbox
/// message of this kind in the same transaction as the save (ADR-0041 §3), naming the Matters (<see cref="Matters"/>) or, for a
/// Client's code, the Clients (<see cref="Clients"/>), at most <c>OutboxIds.PerMessage</c> ids
/// a message (<c>OutboxIds</c>). A module that mirrors those names (Billing's Pre-bill sections)
/// reads the current values from the directories.
/// </summary>
public static class MatterChanged
{
    public const string Kind = "matter-changed";

    public const string Matters = "matters";

    public const string Clients = "clients";
}

/// <summary>
/// Persons were renamed: like <see cref="PersonNamesChanged"/>, published in the rename's transaction, but naming the Persons
/// (<see cref="Persons"/>, <c>OutboxIds</c>) for a module that mirrors names by record.
/// </summary>
public static class PersonRenamed
{
    public const string Kind = "person-renamed";

    public const string Persons = "persons";
}
