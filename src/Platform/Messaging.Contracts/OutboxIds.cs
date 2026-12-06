using System.Text.Json;

namespace LegalDesk.Platform.Messaging.Contracts;

/// <summary>
/// An outbox scope that names records by id (<c>{"matters":["…"]}</c>), split so each message stays under
/// <see cref="OutboxMessage.ScopeMaxLength"/>: <see cref="PerMessage"/> ids of 39 characters each fit with room to spare.
/// </summary>
public static class OutboxIds
{
    public const int PerMessage = 90;

    /// <summary>One scope per <see cref="PerMessage"/> distinct ids, under the property <paramref name="name"/>; none for no ids.</summary>
    public static IEnumerable<string> Scopes(string name, IEnumerable<Guid> ids) =>
        ids.Distinct().Chunk(PerMessage).Select(chunk => JsonSerializer.Serialize(new Dictionary<string, Guid[]> { [name] = chunk }));

    /// <summary>The ids a scope names under <paramref name="name"/>; none when it names none.</summary>
    public static IReadOnlyList<Guid> Read(string scope, string name)
    {
        using var json = JsonDocument.Parse(scope);
        return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(name, out var ids) && ids.ValueKind == JsonValueKind.Array
            ? ids.EnumerateArray().Select(i => i.GetGuid()).ToList()
            : [];
    }
}
