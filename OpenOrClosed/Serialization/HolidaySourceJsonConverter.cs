using System.Text.Json;
using System.Text.Json.Serialization;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Serialization;

/// <summary>Reads and writes <see cref="HolidaySource"/> as <c>"own"</c> and <c>"region"</c>.</summary>
/// <remarks>
/// Lenient on read, like <see cref="HolidayHoursModeJsonConverter"/>: anything unrecognised becomes
/// <see cref="HolidaySource.Own"/> rather than throwing.
/// </remarks>
internal sealed class HolidaySourceJsonConverter : JsonConverter<HolidaySource>
{
    public override HolidaySource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String
            && string.Equals(reader.GetString(), "region", StringComparison.OrdinalIgnoreCase)
                ? HolidaySource.Region
                : HolidaySource.Own;

    public override void Write(Utf8JsonWriter writer, HolidaySource value, JsonSerializerOptions options)
        => writer.WriteStringValue(value == HolidaySource.Region ? "region" : "own");
}
