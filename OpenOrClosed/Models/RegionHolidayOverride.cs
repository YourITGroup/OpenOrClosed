using System.Text.Json.Serialization;
using OpenOrClosed.Core.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>
/// An editor's change to one of the region's holidays. A region holiday with no override uses
/// its type's default (public holidays on, others off), <see cref="HolidayHoursMode.Default"/> and
/// no widening.
/// </summary>
/// <remarks>
/// An override whose <see cref="Id"/> the region no longer has is kept and ignored, so the choice is
/// not lost if the registry restores the holiday.
/// </remarks>
public sealed class RegionHolidayOverride
{
    /// <summary>The region holiday's stable id, such as <c>boxing-day</c> or <c>boxing-day-substitute</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Whether the holiday applies. Left out (null), its type decides: <c>public</c> holidays are on,
    /// <c>bank</c>, <c>school</c>, <c>optional</c> and <c>observance</c> are off. Switched off, the
    /// ordinary weekly hours apply that day.
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool? Enabled { get; init; }

    /// <summary>Renames the holiday on this value. Blank keeps the registry's name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Extra days closed before each occurrence.</summary>
    [JsonPropertyName("daysBefore")]
    public int DaysBefore { get; init; }

    /// <summary>Extra days closed after each occurrence.</summary>
    [JsonPropertyName("daysAfter")]
    public int DaysAfter { get; init; }

    [JsonPropertyName("hoursMode")]
    [JsonConverter(typeof(HolidayHoursModeJsonConverter))]
    public HolidayHoursMode HoursMode { get; init; }

    /// <summary>Ignored unless <see cref="HoursMode"/> is <see cref="HolidayHoursMode.Custom"/>.</summary>
    [JsonPropertyName("hours")]
    public IReadOnlyList<HoursRange> Hours { get; init; } = [];
}
