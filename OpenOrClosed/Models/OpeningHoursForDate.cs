using OpenOrClosed.Core.PropertyValueConverters;

namespace OpenOrClosed.Core.Models;

/// <summary>The opening hours that apply on one date, after holidays have been taken into account.</summary>
public sealed class OpeningHoursForDate
{
    public DateOnly Date { get; init; }

    public bool IsOpen { get; init; }

    public IReadOnlyList<HoursRange> Ranges { get; init; } = [];

    /// <summary>Set when a holiday applied on this date, otherwise null.</summary>
    public Holiday? Holiday { get; init; }

    /// <summary>Whether <see cref="Holiday"/> is the editor's own or the region's; null when no holiday applied.</summary>
    public HolidaySource? HolidaySource { get; init; }

    /// <summary>The region holiday's id (such as <c>boxing-day-substitute</c>) when the holiday came from a region's list.</summary>
    public string? RegionHolidayId { get; init; }

    /// <summary>The IANA zone the hours are in, or null when none is configured.</summary>
    public string? TimeZone { get; init; }

    /// <summary>The resolved zone, kept so <see cref="StartOf"/> and <see cref="EndOf"/> need no second lookup.</summary>
    internal TimeZoneInfo? Zone { get; init; }

    /// <summary>
    /// The instant <paramref name="range"/> opens on <see cref="Date"/>, or null when no time zone is configured.
    /// </summary>
    public DateTimeOffset? StartOf(HoursRange range) => Place(range.Start);

    /// <summary>
    /// The instant <paramref name="range"/> closes: an <c>End</c> of 24:00 lands on the next day's midnight.
    /// Null when no time zone is configured.
    /// </summary>
    public DateTimeOffset? EndOf(HoursRange range) => Place(range.End);

    private DateTimeOffset? Place(TimeSpan time)
        => Zone is null ? null : HoursDate.ToOffset(Date.ToDateTime(TimeOnly.MinValue).Add(time), Zone);
}
