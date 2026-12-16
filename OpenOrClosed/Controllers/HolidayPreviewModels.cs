using System.Text.Json.Serialization;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Controllers;

/// <summary>What the editor previews: a rule, or a holiday picked from a region's list, never both.</summary>
public sealed class HolidayPreviewRequest
{
    [JsonPropertyName("rule")]
    public string? Rule { get; init; }

    [JsonPropertyName("regionHoliday")]
    public RegionHolidayReference? RegionHoliday { get; init; }

    [JsonPropertyName("daysBefore")]
    public int DaysBefore { get; init; }

    [JsonPropertyName("daysAfter")]
    public int DaysAfter { get; init; }

    /// <summary>How many years to list, 1 to 10.</summary>
    [JsonPropertyName("years")]
    public int Years { get; init; } = 1;

    /// <summary>The first day to list; today when left out.</summary>
    [JsonPropertyName("from")]
    public DateOnly? From { get; init; }
}

/// <summary>
/// The previewed dates. <see cref="Status"/> is <c>ok</c>, <c>unsupported</c> or <c>invalid</c> (for a
/// rule, with <see cref="Reason"/>), or <c>missing</c> (a region or region holiday the registry no
/// longer has).
/// </summary>
public sealed class HolidayPreviewResponse
{
    [JsonPropertyName("status")]
    public string Status { get; init; } = "ok";

    [JsonPropertyName("reason")]
    public string? Reason { get; init; }

    [JsonPropertyName("occurrences")]
    public IReadOnlyList<HolidayPreviewOccurrence> Occurrences { get; init; } = [];
}

/// <summary>One previewed occurrence, widened, with an inclusive end.</summary>
public sealed record HolidayPreviewOccurrence(
    [property: JsonPropertyName("start")] DateOnly Start,
    [property: JsonPropertyName("end")] DateOnly End);
