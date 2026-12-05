namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A problem with what the User sent, located by field path (<c>code</c>, <c>payors[1].share</c>). <paramref name="Params"/>:
/// values the screen puts into its own message for the code (ISO months <c>2026-07</c>, Matter Codes, names).
/// </summary>
public sealed record FieldProblem(string Path, string Code, string Message, IReadOnlyDictionary<string, string>? Params = null);

/// <summary>The result of a command: a value, problems (422), not found (404) or a stale version (409).</summary>
public sealed record Outcome<T>(T? Value, IReadOnlyList<FieldProblem> Problems, bool NotFound = false, bool Stale = false, bool Forbidden = false)
{
    public static Outcome<T> Ok(T value) => new(value, []);
    public static Outcome<T> Invalid(IReadOnlyList<FieldProblem> problems) => new(default, problems);
    public static Outcome<T> Invalid(string path, string code, string message) => new(default, [new(path, code, message)]);
    public static Outcome<T> Missing() => new(default, [], NotFound: true);
    public static Outcome<T> Conflict() => new(default, [], Stale: true);
    public static Outcome<T> Forbid() => new(default, [], Forbidden: true);
}

/// <summary>Who is acting: the signed-in User's sign-in name, and the Permissions of their Active Profile (ADR-0036).</summary>
/// <param name="ProfileId">The Active Profile, when work done later as this User must be checked again (<c>IAccess.AsProfileAsync</c>).</param>
public sealed record Actor(string Login, IReadOnlySet<string>? Permissions = null, Guid? ProfileId = null)
{
    public bool Can(string permission) => Permissions?.Contains(permission) == true;
}

/// <summary>Now and today in the Tenant's time zone (Brasília until it becomes a Tenant Setting).</summary>
public sealed class BillingClock(TimeProvider time)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public DateTimeOffset Now => time.GetUtcNow();

    public DateOnly Today => TodayIn(time);

    /// <summary>Today in Brasília for this clock.</summary>
    public static DateOnly TodayIn(TimeProvider time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone).DateTime);
}
