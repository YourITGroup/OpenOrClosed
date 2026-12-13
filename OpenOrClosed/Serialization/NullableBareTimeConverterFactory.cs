using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenOrClosed.Core.Serialization;

/// <summary>Applies <see cref="BareTimeDateTimeJsonConverter"/> to <c>DateTime?</c> as well.</summary>
internal sealed class NullableBareTimeConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(DateTime?);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        => new NullableBareTimeConverter();

    private sealed class NullableBareTimeConverter : JsonConverter<DateTime?>
    {
        private readonly BareTimeDateTimeJsonConverter _inner = new();

        /// <remarks>
        /// An empty string means no time: the editor stores "" when a time input is cleared. The
        /// non-nullable converter has to read it as default(DateTime), which anchored to a date
        /// turns into midnight - so it must not get that far.
        /// </remarks>
        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null ||
                (reader.TokenType == JsonTokenType.String && string.IsNullOrWhiteSpace(reader.GetString())))
            {
                return null;
            }

            return _inner.Read(ref reader, typeof(DateTime), options);
        }

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
        {
            if (value is null)
            {
                writer.WriteNullValue();
                return;
            }

            _inner.Write(writer, value.Value, options);
        }
    }
}
