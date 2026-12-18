using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// Which holiday features the site's Holidays values use, for the package's telemetry. The Holidays
/// converter records each stored value as it reads it, the way <see cref="HolidayRegionTracker"/>
/// records regions, so nothing scans content. It covers the values read since the application started,
/// which on a running site is every published Holidays value. Kept in memory only.
/// </summary>
/// <remarks>Public only because the converter's public constructor takes it.</remarks>
public sealed class HolidayUsage
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _ruleKinds = new(StringComparer.Ordinal);
    private bool _regions;
    private bool _overrides;
    private bool _regionReferences;
    private bool _extraDays;

    /// <summary>
    /// Records what <paramref name="stored"/> uses. A value with no region of its own takes the data
    /// type's <paramref name="defaultRegion"/>; <c>""</c> is an explicit "no region", as in the converter.
    /// </summary>
    internal void Record(HolidaySchedule? stored, string? defaultRegion)
    {
        if (stored is null)
        {
            return;
        }

        var holidays = (stored.Holidays ?? []).Where(holiday => holiday is not null).ToList();
        var overrides = (stored.RegionHolidays ?? []).Where(entry => entry is not null).ToList();

        var regions = !string.IsNullOrWhiteSpace(stored.Region ?? defaultRegion);
        var hasOverrides = overrides.Count > 0;
        var references = holidays.Any(holiday => holiday.RegionHoliday is not null);
        var extraDays = holidays.Any(holiday => holiday.DaysBefore > 0 || holiday.DaysAfter > 0)
            || overrides.Any(entry => entry.DaysBefore > 0 || entry.DaysAfter > 0);
        var kinds = holidays
            .Where(holiday => holiday.RegionHoliday is null && !string.IsNullOrWhiteSpace(holiday.Rule))
            .Select(holiday => RuleKinds.Of(holiday.Rule))
            .ToList();

        lock (_gate)
        {
            _regions |= regions;
            _overrides |= hasOverrides;
            _regionReferences |= references;
            _extraDays |= extraDays;
            _ruleKinds.UnionWith(kinds);
        }
    }

    /// <summary>What has been recorded so far; the rule kinds in the dialog's order.</summary>
    internal HolidayUsageSnapshot Snapshot()
    {
        lock (_gate)
        {
            return new HolidayUsageSnapshot(
                _regions,
                _overrides,
                _regionReferences,
                _extraDays,
                [.. RuleKinds.All.Where(_ruleKinds.Contains)]);
        }
    }
}

/// <summary>Which holiday features have been seen in any Holidays value.</summary>
internal sealed record HolidayUsageSnapshot(
    bool Regions, bool Overrides, bool RegionReferences, bool ExtraDays, IReadOnlyList<string> RuleKinds);
