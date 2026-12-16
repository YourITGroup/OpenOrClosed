using System.Text.Json.Serialization;
using OpenOrClosed.Core.Serialization;

namespace OpenOrClosed.Core.Models;

/// <summary>A named date range that overrides the weekly schedule.</summary>
public sealed class Holiday
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("start")]
    public DateOnly Start { get; init; }

    /// <summary>Inclusive - a one-day holiday has <see cref="End"/> equal to <see cref="Start"/>.</summary>
    [JsonPropertyName("end")]
    public DateOnly End { get; init; }

    /// <summary>When true the range recurs every year and never expires.</summary>
    [JsonPropertyName("repeatYearly")]
    public bool RepeatYearly { get; init; }

    /// <summary>
    /// Explicit rather than inferred from whether <see cref="Hours"/> is empty, because that
    /// distinction does not survive a round-trip reliably.
    /// </summary>
    /// <remarks>
    /// The attribute matters independently of <see cref="StoredValueJson.Options"/>: the Delivery
    /// API serializes this model with Umbraco's own options, so the wire format has to travel on
    /// the property itself.
    /// </remarks>
    [JsonPropertyName("hoursMode")]
    [JsonConverter(typeof(HolidayHoursModeJsonConverter))]
    public HolidayHoursMode HoursMode { get; init; }

    /// <summary>Ignored unless <see cref="HoursMode"/> is <see cref="HolidayHoursMode.Custom"/>.</summary>
    [JsonPropertyName("hours")]
    public IReadOnlyList<HoursRange> Hours { get; init; } = [];

    /// <summary>
    /// A HolidayRules engine rule string, such as <c>easter -2 P4D</c> or <c>last sunday in every month</c>.
    /// When present, <see cref="Start"/>, <see cref="End"/> and <see cref="RepeatYearly"/> are ignored.
    /// </summary>
    [JsonPropertyName("rule")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Rule { get; init; }

    /// <summary>
    /// A holiday picked from any region's list. When present, the dates come from the registry, and
    /// <see cref="Start"/>, <see cref="End"/>, <see cref="RepeatYearly"/> and <see cref="Rule"/> are ignored.
    /// </summary>
    [JsonPropertyName("regionHoliday")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegionHolidayReference? RegionHoliday { get; init; }

    /// <summary>Extra days added before every occurrence, whatever kind of holiday this is.</summary>
    [JsonPropertyName("daysBefore")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DaysBefore { get; init; }

    /// <summary>Extra days added after every occurrence, whatever kind of holiday this is.</summary>
    [JsonPropertyName("daysAfter")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int DaysAfter { get; init; }
}
