using System.Text.Json.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>One occurrence of a holiday in a region's list, as the registry defines it (not widened, any type).</summary>
/// <param name="Id">The stable id, such as <c>boxing-day</c> or <c>boxing-day-substitute</c>.</param>
/// <param name="Name">The name in the first requested language the data has, otherwise the country's own language.</param>
/// <param name="Start">The first day.</param>
/// <param name="End">The last day (inclusive).</param>
/// <param name="Type"><c>public</c>, <c>bank</c>, <c>school</c>, <c>optional</c> or <c>observance</c>.</param>
/// <param name="Substitute">Whether this is a substitute day for a holiday that fell on a weekend.</param>
public sealed record RegionHolidayOccurrence(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("start")] DateOnly Start,
    [property: JsonPropertyName("end")] DateOnly End,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("substitute")] bool Substitute);
