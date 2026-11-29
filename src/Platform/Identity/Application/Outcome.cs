namespace LegalDesk.Platform.Identity.Application;

/// <summary>A problem with what the User sent, located by field path.</summary>
public sealed record FieldProblem(string Path, string Code, string Message);

/// <summary>The result of a command: a value, problems (422, or 403 when <paramref name="Forbidden"/>), not found (404) or a stale version (409).</summary>
public sealed record Outcome<T>(T? Value, IReadOnlyList<FieldProblem> Problems, bool NotFound = false, bool Stale = false, bool Forbidden = false)
{
    public static Outcome<T> Denied(string path, string code, string message) => new(default, [new(path, code, message)], Forbidden: true);
    public static Outcome<T> Ok(T value) => new(value, []);
    public static Outcome<T> Invalid(IReadOnlyList<FieldProblem> problems) => new(default, problems);
    public static Outcome<T> Invalid(string path, string code, string message) => new(default, [new(path, code, message)]);
    public static Outcome<T> Missing() => new(default, [], NotFound: true);
    public static Outcome<T> Conflict() => new(default, [], Stale: true);
}

/// <summary>Now, for the module's records.</summary>
internal sealed class IdentityClock(TimeProvider time)
{
    public DateTimeOffset Now => time.GetUtcNow();
}
