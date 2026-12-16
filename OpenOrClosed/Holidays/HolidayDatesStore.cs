using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using HolidayRules;
using Microsoft.Extensions.Logging;

namespace OpenOrClosed.Core.Holidays;

/// <summary>A region's published dates file: its holidays between <see cref="From"/> and <see cref="To"/>.</summary>
internal sealed record DatesFile(DateOnly From, DateOnly To, IReadOnlyList<DatesFileHoliday> Holidays);

/// <summary>One holiday of a dates file; <see cref="Type"/> is lower case, such as <c>public</c>.</summary>
internal sealed record DatesFileHoliday(
    string Id,
    IReadOnlyDictionary<string, string> Names,
    DateOnly Start,
    DateOnly End,
    string Type,
    bool Substitute);

/// <summary>
/// Reads the registry's dates files from the cache folder (<c>dates/AU/VIC.json</c>), each once until
/// <see cref="Clear"/>. A missing file gives null quietly; a corrupt one, or one with a
/// <c>schemaVersion</c> newer than the installed engine reads, gives null and one warning.
/// </summary>
internal sealed class HolidayDatesStore(HolidayCacheDirectory cache, ILogger<HolidayDatesStore> logger)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, DatesFile?> _files = new(StringComparer.Ordinal);
    private int _generation;

    /// <summary>Goes up on every <see cref="Clear"/>, so callers can key their own caches by it.</summary>
    public int Generation => Volatile.Read(ref _generation);

    public DatesFile? Find(string regionPath)
    {
        if (string.IsNullOrWhiteSpace(regionPath))
        {
            return null;
        }

        return _files.GetOrAdd(RegionHolidaySource.Normalise(regionPath), Read);
    }

    public void Clear()
    {
        _files.Clear();
        Interlocked.Increment(ref _generation);
    }

    private DatesFile? Read(string regionPath)
    {
        var path = cache.DatesPath(regionPath);

        Stored? stored;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = File.OpenRead(path);
            stored = JsonSerializer.Deserialize<Stored>(stream, Options);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "Could not read the holiday dates file {File}; the rules are used instead.", path);
            return null;
        }

        if (stored is null || stored.From is null || stored.To is null)
        {
            logger.LogWarning("The holiday dates file {File} has no from or to date; the rules are used instead.", path);
            return null;
        }

        if (stored.SchemaVersion > EngineInfo.SupportedSchemaVersion)
        {
            logger.LogWarning(
                "The holiday dates file {File} needs schema version {Version}, newer than this site's HolidayRules engine reads ({Supported}); the rules are used instead.",
                path,
                stored.SchemaVersion,
                EngineInfo.SupportedSchemaVersion);
            return null;
        }

        var holidays = (stored.Holidays ?? [])
            .Where(h => !string.IsNullOrWhiteSpace(h?.Id) && h.Start is not null)
            .Select(h => new DatesFileHoliday(
                h!.Id!,
                h.Name ?? new Dictionary<string, string>(),
                h.Start!.Value,
                h.End ?? h.Start.Value,
                (h.Type ?? string.Empty).ToLowerInvariant(),
                h.Substitute))
            .ToList();

        return new DatesFile(stored.From.Value, stored.To.Value, holidays);
    }

    private sealed class Stored
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("from")]
        public DateOnly? From { get; init; }

        [JsonPropertyName("to")]
        public DateOnly? To { get; init; }

        [JsonPropertyName("holidays")]
        public List<StoredHoliday?>? Holidays { get; init; }
    }

    private sealed class StoredHoliday
    {
        [JsonPropertyName("id")]
        public string? Id { get; init; }

        [JsonPropertyName("name")]
        public Dictionary<string, string>? Name { get; init; }

        [JsonPropertyName("start")]
        public DateOnly? Start { get; init; }

        [JsonPropertyName("end")]
        public DateOnly? End { get; init; }

        [JsonPropertyName("type")]
        public string? Type { get; init; }

        [JsonPropertyName("substitute")]
        public bool Substitute { get; init; }
    }
}
