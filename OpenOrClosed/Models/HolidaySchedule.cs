using System.Text.Json.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>The value of an <c>OpenOrClosed.Holidays</c> property.</summary>
public sealed class HolidaySchedule
{
    /// <summary>
    /// The hours a holiday uses when its mode is <see cref="HolidayHoursMode.Default"/>. Empty
    /// means such a holiday is closed, which is the intended reading of an empty default track.
    /// </summary>
    [JsonPropertyName("defaultHours")]
    public IReadOnlyList<HoursRange> DefaultHours { get; init; } = [];

    [JsonPropertyName("holidays")]
    public IReadOnlyList<Holiday> Holidays { get; init; } = [];

    /// <summary>The IANA zone the hours are in, or null when none is configured.</summary>
    [JsonPropertyName("timeZone")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TimeZone { get; init; }

    /// <summary>
    /// The region whose holidays apply, as a region path: <c>AU</c>, <c>AU/VIC</c> or <c>DE/BY/A</c>.
    /// Null means no region holidays.
    /// </summary>
    [JsonPropertyName("region")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Region { get; init; }

    /// <summary>The editor's changes to region holidays. A region holiday not listed here keeps its defaults.</summary>
    [JsonPropertyName("regionHolidays")]
    public IReadOnlyList<RegionHolidayOverride> RegionHolidays { get; init; } = [];

    /// <summary>
    /// The enabled holidays, the editor's own and the region's, widened, that end today or later and
    /// start within the next 365 days, in the location's time zone. Filled in by the property value
    /// converter; never stored.
    /// </summary>
    [JsonPropertyName("upcoming")]
    public IReadOnlyList<ResolvedHoliday> Upcoming { get; init; } = [];

    /// <summary>
    /// Region, rule and region-reference occurrences resolved by the converter for a window around
    /// today, which the opening-hours extension methods match against. Never serialised.
    /// </summary>
    [JsonIgnore]
    internal IReadOnlyList<ResolvedHoliday> Resolved { get; init; } = [];
}
