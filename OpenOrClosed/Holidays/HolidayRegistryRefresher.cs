using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using HolidayRules;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// Brings the cache folder up to date with the registry: the rule file of each country in use and,
/// with <see cref="HolidayDataSource.Dates"/>, each region's dates file. A file is fetched when it is
/// missing or its <c>version</c> differs from the registry's <c>index.json</c>; the index is written
/// last, so a run that fails part-way is retried in full next time.
/// </summary>
internal sealed class HolidayRegistryRefresher(
    IHttpClientFactory http,
    HolidayCacheDirectory cache,
    HolidayRegionTracker tracker,
    IHolidayCatalogProvider catalog,
    HolidayDatesStore dates,
    IOptionsMonitor<HolidaysSettings> settings,
    ILogger<HolidayRegistryRefresher> logger)
{
    public const string HttpClientName = "OpenOrClosed.HolidayRegistry";

    private readonly Lock _lock = new();
    private readonly HashSet<string> _warnedNewerSchema = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _running = new(1, 1);

    /// <summary>Runs one refresh and returns the number of files written. Never throws but for cancellation.</summary>
    public async Task<int> RefreshAsync(CancellationToken cancellationToken)
    {
        var current = settings.CurrentValue;
        if (current.Offline)
        {
            return 0;
        }

        await _running.WaitAsync(cancellationToken).ConfigureAwait(false);
        var written = 0;
        var (rulesWritten, datesWritten) = (false, false);
        try
        {
            using var client = http.CreateClient(HttpClientName);
            var registry = current.RegistryBase;

            var (indexBytes, _) = await Fetch(client, registry, "index.json", allowNotFound: false, cancellationToken).ConfigureAwait(false);
            if (indexBytes is null || Parse(indexBytes, "index.json") is not { } index)
            {
                return 0;
            }

            if (index.SchemaVersion > EngineInfo.SupportedSchemaVersion)
            {
                WarnNewerSchema("index.json", index.Version, index.SchemaVersion);
                return 0;
            }

            foreach (var (relative, path, allowNotFound) in Needed(index, current.Source))
            {
                if (string.Equals(CachedVersion(path), index.Version, StringComparison.Ordinal))
                {
                    continue;
                }

                var (bytes, notFound) = await Fetch(client, registry, relative, allowNotFound, cancellationToken).ConfigureAwait(false);
                if (notFound)
                {
                    continue;
                }

                if (bytes is null)
                {
                    return written;
                }

                if (Parse(bytes, relative) is not { } file)
                {
                    return written;
                }

                if (file.SchemaVersion > EngineInfo.SupportedSchemaVersion)
                {
                    WarnNewerSchema(relative, file.Version, file.SchemaVersion);
                    continue;
                }

                if (!Write(path, bytes))
                {
                    return written;
                }

                written++;
                if (relative.StartsWith("rules/", StringComparison.Ordinal))
                {
                    rulesWritten = true;
                }
                else
                {
                    datesWritten = true;
                }
            }

            if (!string.Equals(CachedVersion(cache.IndexPath), index.Version, StringComparison.Ordinal)
                && Write(cache.IndexPath, indexBytes))
            {
                written++;
            }

            return written;
        }
        finally
        {
            _running.Release();

            // Only what changed: the catalogue holds every country's rules, so reloading it for a
            // new index.json alone would load tens of megabytes a site with no region never reads.
            if (rulesWritten)
            {
                catalog.Reload();
            }

            if (datesWritten)
            {
                dates.Clear();
            }
        }
    }

    /// <summary>
    /// The files the regions in use need: a rule file per country and, for the dates source, a dates
    /// file per region. Only paths the index lists are asked for, so a mistyped region is not fetched
    /// (and 404'd) on every run.
    /// </summary>
    private IEnumerable<(string Relative, string Path, bool AllowNotFound)> Needed(Index index, HolidayDataSource source)
    {
        var regions = tracker.Regions.Where(index.Paths.Contains).OrderBy(r => r, StringComparer.Ordinal).ToList();

        foreach (var country in regions.Select(r => r.Split('/')[0]).Distinct(StringComparer.Ordinal))
        {
            yield return ($"rules/{country}.json", cache.RulesPath(country), false);
        }

        if (source != HolidayDataSource.Dates)
        {
            yield break;
        }

        foreach (var region in regions)
        {
            yield return ($"dates/{region}.json", cache.DatesPath(region), true);
        }
    }

    /// <summary>
    /// The file's bytes; null bytes after a failure, which is logged. A 404 where
    /// <paramref name="allowNotFound"/> is set is not a failure: it gives <c>NotFound</c> quietly.
    /// </summary>
    private async Task<(byte[]? Bytes, bool NotFound)> Fetch(
        HttpClient client, Uri registry, string relative, bool allowNotFound, CancellationToken cancellationToken)
    {
        var url = new Uri(registry, relative);
        try
        {
            using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (allowNotFound && response.StatusCode == HttpStatusCode.NotFound)
            {
                return (null, true);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "The holiday registry answered {Status} for {Url}; the cached holiday files are kept and the refresh is retried later.",
                    (int)response.StatusCode,
                    url);
                return (null, false);
            }

            return (await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false), false);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(exception, "Could not fetch {Url}; the cached holiday files are kept and the refresh is retried later.", url);
            return (null, false);
        }
    }

    private Index? Parse(byte[] bytes, string relative)
    {
        try
        {
            var root = JsonNode.Parse(bytes)?.AsObject() ?? throw new JsonException("Not a JSON object.");
            var schemaVersion = root["schemaVersion"]?.GetValue<int>() ?? 0;
            var version = root["version"]?.GetValue<string>() ?? string.Empty;
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var country in root["countries"]?.AsArray() ?? [])
            {
                AddPaths(country, paths);
            }

            return new Index(schemaVersion, version, paths);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            logger.LogWarning(exception, "The holiday registry's {File} could not be read; the cached holiday files are kept.", relative);
            return null;
        }
    }

    private static void AddPaths(JsonNode? node, HashSet<string> paths)
    {
        if (node?["code"]?.GetValue<string>() is { Length: > 0 } code)
        {
            paths.Add(code.ToUpperInvariant());
        }

        foreach (var child in node?["regions"]?.AsArray() ?? [])
        {
            AddPaths(child, paths);
        }
    }

    private static string? CachedVersion(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                ? version.GetString()
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private bool Write(string path, byte[] bytes)
    {
        try
        {
            cache.WriteAtomic(path, bytes);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not write the holiday file {Path}; the refresh is retried later.", path);
            return false;
        }
    }

    private void WarnNewerSchema(string relative, string version, int schemaVersion)
    {
        lock (_lock)
        {
            if (!_warnedNewerSchema.Add($"{relative}@{version}"))
            {
                return;
            }
        }

        logger.LogWarning(
            "The holiday registry's {File} (version {Version}) needs schema version {SchemaVersion}, newer than this site's HolidayRules engine reads ({Supported}); update the HolidayRules package. The cached copy is kept.",
            relative,
            version,
            schemaVersion,
            EngineInfo.SupportedSchemaVersion);
    }

    private sealed record Index(int SchemaVersion, string Version, HashSet<string> Paths);
}
