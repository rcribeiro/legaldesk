namespace LegalDesk.Modules.Billing.Application;

/// <summary>A problem with what the User sent, located by field path (<c>code</c>, <c>payors[1].share</c>).</summary>
public sealed record FieldProblem(string Path, string Code, string Message);

/// <summary>The result of a command: a value, problems (422), not found (404) or a stale version (409).</summary>
public sealed record Outcome<T>(T? Value, IReadOnlyList<FieldProblem> Problems, bool NotFound = false, bool Stale = false)
{
    public static Outcome<T> Ok(T value) => new(value, []);
    public static Outcome<T> Invalid(IReadOnlyList<FieldProblem> problems) => new(default, problems);
    public static Outcome<T> Invalid(string path, string code, string message) => new(default, [new(path, code, message)]);
    public static Outcome<T> Missing() => new(default, [], NotFound: true);
    public static Outcome<T> Conflict() => new(default, [], Stale: true);
}

/// <summary>Who is acting: the signed-in User's sign-in name.</summary>
public sealed record Actor(string Login);

/// <summary>Now and today in the Tenant's time zone (Brasília until it becomes a Tenant Setting).</summary>
public sealed class BillingClock(TimeProvider time)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public DateTimeOffset Now => time.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone).DateTime);
}
