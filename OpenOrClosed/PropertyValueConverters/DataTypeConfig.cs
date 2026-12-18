using System.Text.Json;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace OpenOrClosed.Core.PropertyValueConverters;

/// <summary>Reads data type settings without trusting how they were stored.</summary>
internal static class DataTypeConfig
{
    /// <summary>
    /// Reads a boolean setting, returning <paramref name="fallback"/> when it is absent.
    /// </summary>
    /// <remarks>
    /// Toggles have been stored as booleans, as 1/0 and as "1"/"0" over the years, and an
    /// unconverted System.Text.Json value can arrive here too - so never hard cast.
    /// </remarks>
    internal static bool Toggle(IPublishedPropertyType propertyType, string alias, bool fallback)
    {
        var config = propertyType.DataType.ConfigurationAs<Dictionary<string, object>>();

        if (config?.TryGetValue(alias, out var value) != true)
        {
            return fallback;
        }

        return value switch
        {
            bool b => b,
            string s => s is "1" or "true" or "True",
            _ => value is not null && Convert.ToString(value) is "1" or "true" or "True",
        };
    }

    /// <summary>
    /// Reads a text setting, trimmed, returning null when it is absent or blank.
    /// </summary>
    /// <remarks>Accepts a string or an unconverted System.Text.Json string value.</remarks>
    internal static string? Text(IPublishedPropertyType propertyType, string alias)
        => Text(propertyType.DataType.ConfigurationAs<Dictionary<string, object>>(), alias);

    /// <summary>
    /// Reads a text setting from a data type's stored configuration (<c>IDataType.ConfigurationData</c>),
    /// trimmed, returning null when it is absent or blank.
    /// </summary>
    /// <remarks>Accepts a string or an unconverted System.Text.Json string value.</remarks>
    internal static string? Text(IDictionary<string, object>? configuration, string alias)
    {
        if (configuration?.TryGetValue(alias, out var value) != true)
        {
            return null;
        }

        var text = value switch
        {
            string s => s,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null,
        };

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
