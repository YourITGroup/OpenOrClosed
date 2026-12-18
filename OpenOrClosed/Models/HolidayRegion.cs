using System.Text.Json.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>A country, state or region in the holiday registry, with the regions inside it.</summary>
/// <param name="Path">The region path: <c>AU</c>, <c>AU/VIC</c> or <c>DE/BY/A</c>.</param>
/// <param name="Code">The last segment of the path: <c>VIC</c>.</param>
/// <param name="Name">The name in the first requested language the data has.</param>
/// <param name="Children">The regions inside this one.</param>
public sealed record HolidayRegion(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("children")] IReadOnlyList<HolidayRegion> Children);
