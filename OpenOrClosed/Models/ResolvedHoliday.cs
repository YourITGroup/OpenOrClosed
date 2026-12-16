using System.Text.Json.Serialization;
using OpenOrClosed.Core.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>
/// One occurrence of a holiday, with its dates worked out and widened: an editor's own holiday or
/// one of the region's. <see cref="HolidaySchedule.Upcoming"/> lists these.
/// </summary>
public sealed class ResolvedHoliday
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>The first day, after <c>daysBefore</c> is applied.</summary>
    [JsonPropertyName("start")]
    public DateOnly Start { get; init; }

    /// <summary>The last day (inclusive), after <c>daysAfter</c> is applied.</summary>
    [JsonPropertyName("end")]
    public DateOnly End { get; init; }

    [JsonPropertyName("hoursMode")]
    [JsonConverter(typeof(HolidayHoursModeJsonConverter))]
    public HolidayHoursMode HoursMode { get; init; }

    /// <summary>Ignored unless <see cref="HoursMode"/> is <see cref="HolidayHoursMode.Custom"/>.</summary>
    [JsonPropertyName("hours")]
    public IReadOnlyList<HoursRange> Hours { get; init; } = [];

    [JsonPropertyName("source")]
    [JsonConverter(typeof(HolidaySourceJsonConverter))]
    public HolidaySource Source { get; init; }

    /// <summary>The region holiday's id, such as <c>good-friday</c>; null for an editor's fixed or rule holiday.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>
    /// Tie-break among occurrences with the same start: the list index for an editor's own holiday,
    /// the region's order for a region holiday.
    /// </summary>
    [JsonIgnore]
    internal int Rank { get; init; }

    /// <summary>
    /// True for an editor's fixed-date holiday, which the matching code tests directly; such entries
    /// appear in <see cref="HolidaySchedule.Upcoming"/> but are never matched from the resolved list.
    /// </summary>
    [JsonIgnore]
    internal bool IsFixed { get; init; }
}
