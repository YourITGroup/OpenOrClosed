using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// Works out a holiday schedule's dates: the editor's own holidays (fixed, rule or picked from a
/// region's list) and the region's holidays, from the HolidayRules registry.
/// </summary>
public interface IHolidayCalendar
{
    /// <summary>
    /// Every holiday of <paramref name="schedule"/> overlapping <paramref name="from"/> to
    /// <paramref name="to"/>: the editor's own (fixed, rule and region-reference) and the region's
    /// enabled ones, widened, ordered by start, then own before region, then rank. Records the
    /// schedule's regions as in use.
    /// </summary>
    IReadOnlyList<ResolvedHoliday> Resolve(HolidaySchedule schedule, DateOnly from, DateOnly to, IReadOnlyList<string> languages);

    /// <summary>A region's holidays of every type, unwidened; empty for an unknown region.</summary>
    IReadOnlyList<RegionHolidayOccurrence> RegionHolidays(string regionPath, DateOnly from, DateOnly to, IReadOnlyList<string> languages);

    /// <summary>Every country, with its regions beneath it.</summary>
    IReadOnlyList<HolidayRegion> Regions(IReadOnlyList<string> languages);

    /// <summary>Whether the registry knows the region (case ignored).</summary>
    bool HasRegion(string regionPath);
}
