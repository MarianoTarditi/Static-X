using System.Text.Json;
using System.Text.Json.Serialization;

namespace Entity;

/// <summary>Serializes a catalog instance as its numeric value, matching default enum JSON.</summary>
public sealed class SmartEnumValueJsonConverter<TEnum> : JsonConverter<TEnum> where TEnum : SmartEnum<TEnum>
{
    /// <summary>Reads a defined numeric value.</summary>
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value) && SmartEnum<TEnum>.TryFromValue(value, out var result))
            return result;
        throw new JsonException($"Invalid {typeof(TEnum).Name} value.");
    }

    /// <summary>Writes the numeric value.</summary>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);

    /// <summary>Reads a dictionary key written as the stable name, as enum keys were.</summary>
    public override TEnum ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        SmartEnum<TEnum>.TryParse(reader.GetString(), null, out var result) ? result : throw new JsonException($"Invalid {typeof(TEnum).Name} key.");

    /// <summary>Writes a dictionary key as the stable name, as enum keys were.</summary>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => writer.WritePropertyName(value.Name);
}

/// <summary>Serializes a catalog instance as its stable name, matching JsonStringEnumConverter.</summary>
public sealed class SmartEnumNameJsonConverter<TEnum> : JsonConverter<TEnum> where TEnum : SmartEnum<TEnum>
{
    /// <summary>Reads a case-insensitive name or a defined numeric value.</summary>
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && SmartEnum<TEnum>.TryFromName(reader.GetString(), out var named, ignoreCase: true))
            return named;
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value) && SmartEnum<TEnum>.TryFromValue(value, out var numbered))
            return numbered;
        throw new JsonException($"Invalid {typeof(TEnum).Name} value.");
    }

    /// <summary>Writes the stable name.</summary>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => writer.WriteStringValue(value.Name);
}
