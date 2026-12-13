using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Extensions;
using PreValues = OpenOrClosed.Core.Constants.PropertyEditors.PreValues;

namespace OpenOrClosed.Core.TimeZones;

/// <summary>
/// A configured time zone: the id as configured (trimmed), or its IANA id when a Windows id was configured,
/// and the zone it resolved to.
/// </summary>
internal sealed record ResolvedTimeZone(string Id, TimeZoneInfo Zone);

/// <summary>Works out which time zone, if any, a hours property is expressed in.</summary>
internal static class HoursTimeZone
{
    // Unknown ids are logged once per id: converters run on every render and would otherwise flood the log.
    // It doubles as a negative cache, so a known-bad id is never probed against the system again.
    private static readonly ConcurrentDictionary<string, bool> Reported = new();

    // Reading an hours property's value runs its converter, which resolves the zone again: a zone property
    // naming one of these (itself, or another hours property naming this one back) would recurse forever.
    private static readonly HashSet<string> HoursEditorAliases =
    [
        StandardHoursPropertyEditor.EditorAlias,
        SpecialHoursPropertyEditor.EditorAlias,
        WeeklyHoursPropertyEditor.EditorAlias,
        HolidaysPropertyEditor.EditorAlias,
    ];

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
        if (property is not null
            && !HoursEditorAliases.Contains(property.PropertyType.EditorAlias)
            && !property.PropertyType.VariesByCulture())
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

        if (Reported.ContainsKey(id))
        {
            return null;
        }

        // The Try form, because FindSystemTimeZoneById throws SecurityException for a tz-database folder
        // name such as "Europe" on Linux and macOS, where it is a directory under zoneinfo.
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            // A Windows id is emitted as its IANA id: the browser, and most consumers, only know those.
            var ianaId = zone.HasIanaId || !TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var converted)
                ? id
                : converted;

            return new ResolvedTimeZone(ianaId, zone);
        }

        if (Reported.TryAdd(id, true))
        {
            logger?.LogWarning("OpenOrClosed: time zone '{TimeZoneId}' is not recognised and was ignored.", id);
        }

        return null;
    }
}
