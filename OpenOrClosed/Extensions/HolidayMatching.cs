using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Extensions;

/// <summary>The holiday that applies on a date, and where it came from.</summary>
internal sealed record HolidayMatch(Holiday Holiday, HolidaySource Source, string? RegionHolidayId);

/// <summary>
/// The one place that decides which holiday applies on a date (#91). It works on a plain
/// <see cref="HolidaySchedule"/>, so the opening-hours extension methods need no services.
/// </summary>
/// <remarks>
/// <para>Candidates are the editor's fixed-date holidays, tested here directly, plus the occurrences
/// the property value converter resolved into <see cref="HolidaySchedule.Resolved"/> (rule holidays,
/// holidays picked from a region's list, and the region's own holidays).</para>
/// <para>The editor's own holidays beat the region's. Within each group the earliest occurrence
/// start wins, then the lowest <see cref="ResolvedHoliday.Rank"/>: list order for own holidays,
/// the region's order for region ones.</para>
/// </remarks>
internal static class HolidayMatching
{
    /// <summary>The most a holiday can be widened by on either side; larger stored values are clamped.</summary>
    internal const int MaxWideningDays = 366;

    /// <summary>
    /// The editor's fixed-date holidays (no <see cref="Holiday.Rule"/>, no <see cref="Holiday.RegionHoliday"/>)
    /// whose widened occurrences overlap <paramref name="from"/> to <paramref name="to"/>, including
    /// ones that began earlier. A repeating holiday yields one occurrence per year.
    /// </summary>
    internal static IEnumerable<ResolvedHoliday> FixedOccurrences(HolidaySchedule schedule, DateOnly from, DateOnly to)
    {
        var holidays = schedule.Holidays ?? [];

        for (var index = 0; index < holidays.Count; index++)
        {
            var holiday = holidays[index];

            if (!IsFixed(holiday))
            {
                continue;
            }

            foreach (var (start, end) in Occurrences(holiday, from, to))
            {
                yield return new ResolvedHoliday
                {
                    Name = holiday.Name,
                    Start = start,
                    End = end,
                    HoursMode = holiday.HoursMode,
                    Hours = holiday.Hours ?? [],
                    Source = HolidaySource.Own,
                    Rank = index,
                    IsFixed = true,
                };
            }
        }
    }

    /// <summary>The holiday that applies on <paramref name="date"/>, or null.</summary>
    internal static HolidayMatch? Match(HolidaySchedule? schedule, DateOnly date)
    {
        if (schedule is null)
        {
            return null;
        }

        var covering = FixedOccurrences(schedule, date, date)
            .Concat((schedule.Resolved ?? []).Where(r => !r.IsFixed && r.Start <= date && date <= r.End))
            .ToList();

        var best = Earliest(covering.Where(r => r.Source == HolidaySource.Own))
            ?? Earliest(covering.Where(r => r.Source == HolidaySource.Region));

        if (best is null)
        {
            return null;
        }

        // A fixed holiday matches as itself, as it always has; anything resolved is a new,
        // non-repeating holiday for that one occurrence.
        var holiday = best.IsFixed
            ? schedule.Holidays[best.Rank]
            : new Holiday
            {
                Name = best.Name,
                Start = best.Start,
                End = best.End,
                RepeatYearly = false,
                HoursMode = best.HoursMode,
                Hours = best.Hours ?? [],
            };

        return new HolidayMatch(holiday, best.Source, best.Id);
    }

    /// <summary>Whether the holiday's own dates count: not when a rule or a region reference replaces them.</summary>
    /// <summary>
    /// Whether the holiday's own dates apply: it has no rule and no reference to a region's holiday.
    /// A blank rule, or a reference missing its region or id, counts as absent - a hand-edited value
    /// that says <c>"rule": ""</c> keeps working as the fixed-date holiday it otherwise is.
    /// </summary>
    internal static bool IsFixed(Holiday holiday) => !HasRule(holiday) && !HasRegionHoliday(holiday);

    /// <summary>Whether <see cref="Holiday.Rule"/> is set to something other than white space.</summary>
    internal static bool HasRule(Holiday holiday) => !string.IsNullOrWhiteSpace(holiday.Rule);

    /// <summary>Whether <see cref="Holiday.RegionHoliday"/> names both a region and an id.</summary>
    internal static bool HasRegionHoliday(Holiday holiday) =>
        holiday.RegionHoliday is { } reference
        && !string.IsNullOrWhiteSpace(reference.Region)
        && !string.IsNullOrWhiteSpace(reference.Id);

    internal static int ClampWidening(int days) => Math.Clamp(days, 0, MaxWideningDays);

    private static ResolvedHoliday? Earliest(IEnumerable<ResolvedHoliday> candidates)
        => candidates.OrderBy(r => r.Start).ThenBy(r => r.Rank).FirstOrDefault();

    private static IEnumerable<(DateOnly Start, DateOnly End)> Occurrences(Holiday holiday, DateOnly from, DateOnly to)
    {
        var before = ClampWidening(holiday.DaysBefore);
        var after = ClampWidening(holiday.DaysAfter);

        if (!holiday.RepeatYearly)
        {
            var (start, end) = (AddDays(holiday.Start, -before), AddDays(holiday.End, after));
            if (start <= to && end >= from)
            {
                yield return (start, end);
            }

            yield break;
        }

        // One occurrence per year, moved with AddYears, which clamps 29 February to the 28th as
        // desired. Starting two years early catches an occurrence that began last year (a range
        // beginning in December still matches in January) even after widening; ending a year late
        // catches next year's occurrence pulled into this one by daysBefore.
        var span = holiday.End.Year - holiday.Start.Year;
        for (var year = Math.Max(1, from.Year - 2); year <= Math.Min(9999 - span, to.Year + 1); year++)
        {
            var offset = year - holiday.Start.Year;
            var start = AddDays(holiday.Start.AddYears(offset), -before);
            var end = AddDays(holiday.End.AddYears(offset), after);

            if (start <= to && end >= from)
            {
                yield return (start, end);
            }
        }
    }

    // Saturates rather than throwing at the ends of the calendar: a stored default date
    // (0001-01-01) with daysBefore must not take a page down.
    /// <summary>Adds days, saturating at <see cref="DateOnly.MinValue"/> and <see cref="DateOnly.MaxValue"/>.</summary>
    internal static DateOnly AddDays(DateOnly date, int days)
    {
        var target = (long)date.DayNumber + days;
        return DateOnly.FromDayNumber((int)Math.Clamp(target, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));
    }
}
