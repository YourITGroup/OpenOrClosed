using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenOrClosed.Core.PropertyValueConverters;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Extensions;
using PreValues = OpenOrClosed.Core.Constants.PropertyEditors.PreValues;

namespace OpenOrClosed.Core.TimeZones;

/// <summary>A configured time zone: the id exactly as configured (trimmed), and the zone it resolved to.</summary>
internal sealed record ResolvedTimeZone(string Id, TimeZoneInfo Zone);

/// <summary>Works out which time zone, if any, a hours property is expressed in.</summary>
internal static class HoursTimeZone
{
    // Unknown ids are logged once per id: converters run on every render and would otherwise flood the log.
    private static readonly ConcurrentDictionary<string, bool> Reported = new();

    /// <summary>
    /// Resolves the zone: the sibling property named by <c>timeZoneProperty</c> if it holds a usable id,
    /// then the data type's <c>timeZone</c>, then none. Never throws over a zone.
    /// </summary>
    internal static ResolvedTimeZone? Resolve(
        IPublishedElement? owner, IPublishedPropertyType propertyType, ILogger? logger = null)
    {
        var alias = DataTypeConfig.Text(propertyType, PreValues.TimeZoneProperty);
        var property = alias is null ? null : owner?.GetProperty(alias);

        // Read invariant: a culture-variant zone property has no single answer, so it counts as empty.
        if (property is not null && !property.PropertyType.VariesByCulture())
        {
            var fromProperty = Find(property.GetValue("")?.ToString()?.Trim(), logger);
            if (fromProperty is not null)
            {
                return fromProperty;
            }
        }

        return Find(DataTypeConfig.Text(propertyType, PreValues.TimeZone), logger);
    }

    /// <summary>Finds a zone by id, returning null (and logging once per id) when it is blank or unknown.</summary>
    internal static ResolvedTimeZone? Find(string? id, ILogger? logger = null)
    {
        id = id?.Trim();

        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        try
        {
            return new ResolvedTimeZone(id, TimeZoneInfo.FindSystemTimeZoneById(id));
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            if (Reported.TryAdd(id, true))
            {
                logger?.LogWarning("OpenOrClosed: time zone '{TimeZoneId}' is not recognised and was ignored.", id);
            }

            return null;
        }
    }
}
