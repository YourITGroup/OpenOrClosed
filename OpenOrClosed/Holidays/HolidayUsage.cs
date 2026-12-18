using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenOrClosed.Core.Extensions;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// Which holiday features the site's Holidays values use, for the package's telemetry. The Holidays
/// converter records each stored value as it reads it, the way <see cref="HolidayRegionTracker"/>
/// records regions, so nothing scans content. Persisted to <c>usage.json</c> beside <c>regions.json</c>,
/// so what one run of the site saw still counts after a restart.
/// </summary>
public sealed class HolidayUsage
{
    private static readonly JsonSerializerOptions FileJson = new(JsonSerializerDefaults.Web);

    private readonly HolidayCacheDirectory _cache;
    private readonly ILogger<HolidayUsage> _logger;
    private bool _loaded;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _ruleKinds = new(StringComparer.Ordinal);
    private bool _regions;
    private bool _overrides;
    private bool _regionReferences;
    private bool _extraDays;

    internal HolidayUsage(HolidayCacheDirectory cache, ILogger<HolidayUsage> logger)
    {
        _cache = cache;
        _logger = logger;
    }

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
        // Read each holiday as the calendar does: a complete region reference first, then a rule.
        var references = holidays.Any(HolidayMatching.HasRegionHoliday);
        var extraDays = holidays.Any(holiday => holiday.DaysBefore > 0 || holiday.DaysAfter > 0)
            || overrides.Any(entry => entry.DaysBefore > 0 || entry.DaysAfter > 0);
        var kinds = holidays
            .Where(holiday => !HolidayMatching.HasRegionHoliday(holiday) && HolidayMatching.HasRule(holiday))
            .Select(holiday => RuleKinds.Of(holiday.Rule))
            .ToList();

        lock (_gate)
        {
            Load();

            var changed = (regions && !_regions)
                || (hasOverrides && !_overrides)
                || (references && !_regionReferences)
                || (extraDays && !_extraDays)
                || !_ruleKinds.IsSupersetOf(kinds);
            if (!changed)
            {
                return;
            }

            _regions |= regions;
            _overrides |= hasOverrides;
            _regionReferences |= references;
            _extraDays |= extraDays;
            _ruleKinds.UnionWith(kinds);

            // Inside the lock, so a slower write never replaces a newer one. A site writes this a few
            // times in its life: only when a feature is seen for the first time.
            Save();
        }
    }

    /// <summary>What has been recorded so far; the rule kinds in the dialog's order.</summary>
    internal HolidayUsageSnapshot Snapshot()
    {
        lock (_gate)
        {
            Load();
            return Current();
        }
    }

    private HolidayUsageSnapshot Current() =>
        new(_regions, _overrides, _regionReferences, _extraDays, [.. RuleKinds.All.Where(_ruleKinds.Contains)]);

    private void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;

        try
        {
            if (!File.Exists(_cache.UsagePath))
            {
                return;
            }

            var stored = JsonSerializer.Deserialize<StoredUsage>(File.ReadAllText(_cache.UsagePath), FileJson); // text skips a byte order mark
            if (stored is null)
            {
                return;
            }

            _regions = stored.Regions;
            _overrides = stored.Overrides;
            _regionReferences = stored.RegionReferences;
            _extraDays = stored.ExtraDays;
            _ruleKinds.UnionWith((stored.RuleKinds ?? []).Where(kind => kind is not null && RuleKinds.All.Contains(kind))!);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(exception, "Could not read the holiday features in use from {Path}; starting with none.", _cache.UsagePath);
        }
    }

    private void Save()
    {
        var current = Current();
        var stored = new StoredUsage(current.Regions, current.Overrides, current.RegionReferences, current.ExtraDays, [.. current.RuleKinds]);

        try
        {
            _cache.WriteAtomic(_cache.UsagePath, JsonSerializer.SerializeToUtf8Bytes(stored, FileJson));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Could not save the holiday features in use to {Path}; they are kept in memory.", _cache.UsagePath);
        }
    }

    /// <summary>The shape of <c>usage.json</c>.</summary>
    private sealed record StoredUsage(bool Regions, bool Overrides, bool RegionReferences, bool ExtraDays, string?[]? RuleKinds);
}

/// <summary>Which holiday features have been seen in any Holidays value.</summary>
internal sealed record HolidayUsageSnapshot(
    bool Regions, bool Overrides, bool RegionReferences, bool ExtraDays, IReadOnlyList<string> RuleKinds);
