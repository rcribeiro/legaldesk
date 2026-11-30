using System.Text.Json;
using System.Text.Json.Serialization;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// A request property that may be left out: absent means "keep the saved value", an explicit <c>null</c> clears it
/// (docs/specs/pilot-fields.md §2, API). Used for the optional reference fields of Clients and Matters, so a client written
/// before they existed can't clear them by omission.
/// </summary>
[JsonConverter(typeof(OptionalConverterFactory))]
public readonly record struct Optional<T>(bool IsSet, T Value)
{
    /// <summary>The value sent, or <paramref name="saved"/> when the property was left out.</summary>
    public T Or(T saved) => IsSet ? Value : saved;
}

internal sealed class OptionalConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Optional<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(OptionalConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;

    private sealed class OptionalConverter<T> : JsonConverter<Optional<T>>
    {
        public override bool HandleNull => true;

        // Called only when the property is present: an absent one stays default (IsSet false).
        public override Optional<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new(true, JsonSerializer.Deserialize<T>(ref reader, options)!);

        public override void Write(Utf8JsonWriter writer, Optional<T> value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.Value, options);
    }
}
