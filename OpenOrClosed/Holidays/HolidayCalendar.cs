using HolidayRules;
using Microsoft.Extensions.Logging;
using OpenOrClosed.Core.Extensions;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Holidays;

/// <inheritdoc />
internal sealed class HolidayCalendar(
    RegionHolidaySource source,
    HolidayRegionTracker tracker,
    ILogger<HolidayCalendar> logger) : IHolidayCalendar
{
    public IReadOnlyList<ResolvedHoliday> Resolve(HolidaySchedule schedule, DateOnly from, DateOnly to, IReadOnlyList<string> languages)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        if (from > to)
        {
            return [];
        }

        languages ??= [];
        var holidays = schedule.Holidays ?? [];

        tracker.Record(schedule.Region);
        foreach (var holiday in holidays)
        {
            tracker.Record(holiday?.RegionHoliday?.Region);
        }

        var resolved = new List<ResolvedHoliday>(HolidayMatching.FixedOccurrences(schedule, from, to));

        for (var index = 0; index < holidays.Count; index++)
        {
            var holiday = holidays[index];
            if (holiday is null)
            {
                continue;
            }

            if (HolidayMatching.HasRegionHoliday(holiday))
            {
                resolved.AddRange(ReferencedOccurrences(holiday, holiday.RegionHoliday!, index, from, to));
            }
            else if (HolidayMatching.HasRule(holiday))
            {
                resolved.AddRange(RuleOccurrences(holiday, holiday.Rule!, index, from, to));
            }
        }

        if (!string.IsNullOrWhiteSpace(schedule.Region) && source.HasRegion(schedule.Region))
        {
            resolved.AddRange(RegionOccurrences(schedule, from, to, languages));
        }

        return
        [
            .. resolved
                .OrderBy(r => r.Start)
                .ThenBy(r => r.Source == HolidaySource.Own ? 0 : 1)
                .ThenBy(r => r.Rank),
        ];
    }

    public IReadOnlyList<RegionHolidayOccurrence> RegionHolidays(string regionPath, DateOnly from, DateOnly to, IReadOnlyList<string> languages)
    {
        languages ??= [];
        return
        [
            .. source.Occurrences(regionPath, from, to).Select(o => new RegionHolidayOccurrence(
                o.Id,
                HolidayNames.Choose(o.Names, languages, o.FallbackName),
                o.Start,
                o.End,
                o.Type.ToString().ToLowerInvariant(),
                o.Substitute)),
        ];
    }

    public IReadOnlyList<HolidayRegion> Regions(IReadOnlyList<string> languages)
    {
        var catalog = source.Catalog;
        var languageList = (languages ?? []).ToArray();
        return Children(null);

        IReadOnlyList<HolidayRegion> Children(string? parent) =>
        [
            .. catalog.Regions(parent, languageList).Select(r => new HolidayRegion(
                r.Path,
                r.Code,
                r.Name,
                r.HasChildren ? Children(r.Path) : [])),
        ];
    }

    public bool HasRegion(string regionPath) => source.HasRegion(regionPath);

    private IEnumerable<ResolvedHoliday> ReferencedOccurrences(
        Holiday holiday, RegionHolidayReference reference, int index, DateOnly from, DateOnly to)
    {
        if (string.IsNullOrWhiteSpace(reference.Region) || string.IsNullOrWhiteSpace(reference.Id))
        {
            return [];
        }

        var (before, after) = Widening(holiday.DaysBefore, holiday.DaysAfter);
        return source
            .Occurrences(reference.Region, HolidayMatching.AddDays(from, -after), HolidayMatching.AddDays(to, before))
            .Where(o => string.Equals(o.Id, reference.Id, StringComparison.Ordinal))
            .Select(o => Own(holiday, index, o.Start, o.End, before, after, reference.Id));
    }

    private IEnumerable<ResolvedHoliday> RuleOccurrences(Holiday holiday, string rule, int index, DateOnly from, DateOnly to)
    {
        var (before, after) = Widening(holiday.DaysBefore, holiday.DaysAfter);
        var result = source.Rule(rule, HolidayMatching.AddDays(from, -after), HolidayMatching.AddDays(to, before));

        if (result.Status != RuleStatus.Ok)
        {
            logger.LogDebug("Holiday {Name}: rule {Rule} gives no dates ({Status}: {Reason})", holiday.Name, rule, result.Status, result.Reason);
            return [];
        }

        return result.Occurrences.Select(o => Own(holiday, index, o.Start, o.End, before, after, null));
    }

    private IEnumerable<ResolvedHoliday> RegionOccurrences(HolidaySchedule schedule, DateOnly from, DateOnly to, IReadOnlyList<string> languages)
    {
        var overrides = new Dictionary<string, RegionHolidayOverride>(StringComparer.Ordinal);
        foreach (var entry in schedule.RegionHolidays ?? [])
        {
            if (entry?.Id is { } id)
            {
                overrides[id] = entry;
            }
        }

        var occurrences = source.Occurrences(
            schedule.Region!,
            HolidayMatching.AddDays(from, -HolidayMatching.MaxWideningDays),
            HolidayMatching.AddDays(to, HolidayMatching.MaxWideningDays));

        for (var rank = 0; rank < occurrences.Count; rank++)
        {
            var occurrence = occurrences[rank];
            overrides.TryGetValue(occurrence.Id, out var entry);

            if (!(entry?.Enabled ?? occurrence.Type == HolidayType.Public))
            {
                continue;
            }

            var (before, after) = Widening(entry?.DaysBefore ?? 0, entry?.DaysAfter ?? 0);
            var start = HolidayMatching.AddDays(occurrence.Start, -before);
            var end = HolidayMatching.AddDays(occurrence.End, after);

            if (start > to || end < from)
            {
                continue;
            }

            yield return new ResolvedHoliday
            {
                Name = string.IsNullOrWhiteSpace(entry?.Name)
                    ? HolidayNames.Choose(occurrence.Names, languages, occurrence.FallbackName)
                    : entry.Name,
                Start = start,
                End = end,
                HoursMode = entry?.HoursMode ?? HolidayHoursMode.Default,
                Hours = entry?.Hours ?? [],
                Source = HolidaySource.Region,
                Id = occurrence.Id,
                Rank = rank,
            };
        }
    }

    private static ResolvedHoliday Own(Holiday holiday, int index, DateOnly start, DateOnly end, int before, int after, string? id) => new()
    {
        Name = holiday.Name,
        Start = HolidayMatching.AddDays(start, -before),
        End = HolidayMatching.AddDays(end, after),
        HoursMode = holiday.HoursMode,
        Hours = holiday.Hours ?? [],
        Source = HolidaySource.Own,
        Id = id,
        Rank = index,
    };

    private static (int Before, int After) Widening(int before, int after) =>
        (HolidayMatching.ClampWidening(before), HolidayMatching.ClampWidening(after));
}
