using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>A problem with what the User sent, located by field path (<c>initials</c>, <c>period.categoryId</c>).</summary>
/// <remarks><paramref name="Params"/>: values the screen formats into its message (ISO dates and instants), when the code needs them.</remarks>
public sealed record FieldProblem(string Path, string Code, string Message, IReadOnlyDictionary<string, string>? Params = null);

/// <summary>The result of a command: a value, problems (422, or 403 when <paramref name="Forbidden"/>), not found (404) or a stale version (409).</summary>
public sealed record Outcome<T>(T? Value, IReadOnlyList<FieldProblem> Problems, bool NotFound = false, bool Stale = false, bool Forbidden = false)
{
    public static Outcome<T> Ok(T value) => new(value, []);
    public static Outcome<T> Invalid(IReadOnlyList<FieldProblem> problems) => new(default, problems);
    public static Outcome<T> Invalid(string path, string code, string message) => new(default, [new(path, code, message)]);
    public static Outcome<T> Missing() => new(default, [], NotFound: true);
    public static Outcome<T> Conflict() => new(default, [], Stale: true);
}

/// <summary>Who is acting: the signed-in User, with the Permissions of their Active Profile (ADR-0036).</summary>
/// <remarks><paramref name="ActsAsAdministrator"/>: the Active Profile is the Administrator (ADR-0036 §5).</remarks>
public sealed record Actor(string Login, IReadOnlyList<string> Roles, IReadOnlySet<string>? Permissions = null, bool ActsAsAdministrator = false)
{
    public LayoutUser ToLayoutUser() => new(Login, Login, Roles);

    /// <summary>True when the User's Active Profile grants <paramref name="permission"/>.</summary>
    public bool Can(string permission) => Permissions?.Contains(permission) == true;
}

/// <summary>Now and today in the Tenant's time zone (Brasília until it becomes a Tenant Setting).</summary>
public sealed class TimeExpenseClock(TimeProvider time)
{
    /// <summary>The Tenant's time zone, from the one place that holds it (the business-day calendar).</summary>
    private static readonly TimeZoneInfo Zone = LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone;

    public DateTimeOffset Now => time.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone).DateTime);
}

/// <summary>JSON values (Custom Fields) as the plain values Conditions and validators expect.</summary>
internal static class JsonPlain
{
    public static Dictionary<string, object?> ToDictionary(JsonObject? json) =>
        json is null ? [] : json.ToDictionary(p => p.Key, p => ToPlain(p.Value));

    private static object? ToPlain(JsonNode? node) => node switch
    {
        null => null,
        JsonObject o => ToDictionary(o),
        JsonArray a => a.Select(ToPlain).ToList(),
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.String => v.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => v.GetValue<double>(),
            _ => null,
        },
        _ => null,
    };
}
