using System.Text.Json.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>A reference to one holiday in a region's list, such as Chinese New Year from <c>CN</c>.</summary>
/// <remarks>
/// Stored as a reference rather than copied into a rule, so registry corrections reach the page.
/// </remarks>
public sealed class RegionHolidayReference
{
    /// <summary>A region path: <c>CN</c>, <c>AU/VIC</c> or <c>DE/BY/A</c>.</summary>
    [JsonPropertyName("region")]
    public string Region { get; init; } = string.Empty;

    /// <summary>The holiday's stable id in that region's list, such as <c>spring-festival</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;
}
