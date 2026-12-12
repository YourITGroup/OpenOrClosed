using OpenOrClosed.Core.TimeZones;

namespace OpenOrClosed.Core.PropertyValueConverters;

/// <summary>
/// Helpers for placing stored opening and closing times onto a calendar date.
/// </summary>
/// <remarks>
/// Times are stored without a meaningful date (the editor writes "09:00:00"), so whatever date
/// the deserializer happens to attach to them has to be replaced before the value is handed out.
/// </remarks>
internal static class HoursDate
{
    /// <summary>Number of days from the Monday that starts the week (Monday = 0 ... Sunday = 6).</summary>
    internal static int DaysFromMonday(DayOfWeek dayOfWeek) => ((int)dayOfWeek + 6) % 7;

    /// <summary>Moves a stored time onto <paramref name="date"/>, keeping only its time of day.</summary>
    internal static DateTime? OnDate(DateTime date, DateTime? time)
        => time is null ? null : date.Date.Add(time.Value.TimeOfDay);

    /// <summary>
    /// Today's date: the zone's when there is one (<see cref="DateTimeKind.Unspecified"/>), otherwise
    /// the server's local date exactly as <c>DateTime.Now.Date</c> gives it.
    /// </summary>
    internal static DateTime TodayIn(ResolvedTimeZone? zone, DateTimeOffset utcNow)
        => zone is null
            ? utcNow.LocalDateTime.Date
            : TimeZoneInfo.ConvertTime(utcNow, zone.Zone).DateTime.Date;

    /// <summary>
    /// Attaches the zone's offset to a wall-clock time. A time skipped by a spring-forward change
    /// moves forward by the gap; an ambiguous fall-back time takes the earlier instant (the daylight offset).
    /// </summary>
    internal static DateTimeOffset ToOffset(DateTime wallClock, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);

        if (zone.IsInvalidTime(unspecified))
        {
            // The gap is the daylight delta of the rule in force; moving past it lands on a real time.
            var rule = zone.GetAdjustmentRules()
                .FirstOrDefault(r => r.DateStart <= unspecified.Date && unspecified.Date <= r.DateEnd);
            unspecified = unspecified.Add(rule?.DaylightDelta ?? TimeSpan.FromHours(1));
        }

        var offset = zone.IsAmbiguousTime(unspecified)
            ? zone.GetAmbiguousTimeOffsets(unspecified).Max()
            : zone.GetUtcOffset(unspecified);

        return new DateTimeOffset(unspecified, offset);
    }
}
