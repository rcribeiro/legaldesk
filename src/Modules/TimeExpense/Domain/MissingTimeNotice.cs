namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// That a Missing Time Reminder or a Leader digest went to a User on a day (docs/specs/timesheet-productivity.md §3.3): the
/// primary key (login, kind, day) makes the job send at most one of each per User per day, however many workers run it.
/// Kept 90 days.
/// </summary>
public sealed class MissingTimeNotice(string login, string kind, DateOnly day, DateTimeOffset sentAt)
{
    public const string Reminder = "reminder";
    public const string Digest = "digest";

    public string Login { get; private set; } = login;

    public string Kind { get; private set; } = kind;

    public DateOnly Day { get; private set; } = day;

    public DateTimeOffset SentAt { get; private set; } = sentAt;
}
