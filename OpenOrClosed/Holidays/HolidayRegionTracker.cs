using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// The regions some Holidays value uses: a value's <c>region</c> and every <c>regionHoliday.region</c>,
/// recorded as the holiday calendar resolves them. The background refresh fetches files for these.
/// Persisted to <c>regions.json</c> so a restart remembers them.
/// </summary>
internal sealed class HolidayRegionTracker(HolidayCacheDirectory cache, ILogger<HolidayRegionTracker> logger)
{
    private readonly Lock _gate = new();
    private HashSet<string>? _regions;

    /// <summary>Raised, outside the lock, when a region is recorded for the first time.</summary>
    public event Action? RegionAdded;

    /// <summary>Upper-case region paths, such as <c>AU/VIC</c>.</summary>
    public IReadOnlyCollection<string> Regions
    {
        get
        {
            lock (_gate)
            {
                return [.. Load()];
            }
        }
    }

    /// <summary>Records <paramref name="regionPath"/>; true when it was not already recorded.</summary>
    public bool Record(string? regionPath)
    {
        if (string.IsNullOrWhiteSpace(regionPath))
        {
            return false;
        }

        var path = regionPath.Trim().ToUpperInvariant();
        string[] snapshot;

        lock (_gate)
        {
            var regions = Load();
            if (!regions.Add(path))
            {
                return false;
            }

            snapshot = [.. regions.Order(StringComparer.Ordinal)];
        }

        try
        {
            cache.WriteAtomic(cache.RegionsPath, JsonSerializer.SerializeToUtf8Bytes(snapshot));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not save the holiday regions in use to {Path}; they are kept in memory.", cache.RegionsPath);
        }

        RegionAdded?.Invoke();
        return true;
    }

    private HashSet<string> Load()
    {
        if (_regions is not null)
        {
            return _regions;
        }

        _regions = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            if (File.Exists(cache.RegionsPath))
            {
                foreach (var region in JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(cache.RegionsPath)) ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(region))
                    {
                        _regions.Add(region.Trim().ToUpperInvariant());
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "Could not read the holiday regions in use from {Path}; starting with none.", cache.RegionsPath);
        }

        return _regions;
    }
}
