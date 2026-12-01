using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LamuFlix.Api.Status;

public sealed class StatusStateJsonConverter : JsonConverter<StatusState>
{
    public override StatusState Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String
            || reader.GetString() is not { } name
            || !StatusState.TryFromName(name, false, out var state))
        {
            throw new JsonException();
        }

        return state;
    }

    public override void Write(Utf8JsonWriter writer, StatusState value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStringValue(value.Name);
    }
}

public sealed class StatusKindJsonConverter : JsonConverter<StatusKind>
{
    public override StatusKind Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String
            || reader.GetString() is not { } name
            || !StatusKind.TryFromName(name, false, out var kind))
        {
            throw new JsonException();
        }

        return kind;
    }

    public override void Write(Utf8JsonWriter writer, StatusKind value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStringValue(value.Name);
    }
}
