using HolidayRules;
using HolidayRules.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OpenOrClosed.Core.Holidays;

/// <summary>A loaded catalogue and the generation that produced it, which caches key on.</summary>
internal sealed record HolidayCatalogSnapshot(HolidayCatalog Catalog, int Generation);

/// <summary>Gives the current holiday catalogue: cached registry files layered over the bundled ones.</summary>
internal interface IHolidayCatalogProvider
{
    /// <summary>The current snapshot, loaded on first use.</summary>
    HolidayCatalogSnapshot Current { get; }

    /// <summary>Builds a new snapshot from the files now on disk, then swaps it in.</summary>
    void Reload();
}

/// <summary>
/// Loads the catalogue from the cached rule files first, unless <see cref="HolidaysSettings.Offline"/>,
/// then the rule files bundled in the installed HolidayRules.Data package. The engine keeps the first
/// file for each country, so a cached country replaces its bundled copy; a cached file the engine
/// can't read (corrupt, or a newer schema) is skipped and the bundled copy is used instead.
/// </summary>
internal sealed class HolidayCatalogProvider(
    HolidayCacheDirectory cache,
    IOptionsMonitor<HolidaysSettings> settings,
    ILogger<HolidayCatalogProvider> logger) : IHolidayCatalogProvider
{
    private readonly Lock _gate = new();
    private HolidayCatalogSnapshot? _current;
    private int _generation;

    public HolidayCatalogSnapshot Current
    {
        get
        {
            var current = Volatile.Read(ref _current);
            if (current is not null)
            {
                return current;
            }

            lock (_gate)
            {
                return _current ??= Build();
            }
        }
    }

    public void Reload()
    {
        var snapshot = Build();
        lock (_gate)
        {
            Volatile.Write(ref _current, snapshot);
        }
    }

    private HolidayCatalogSnapshot Build()
    {
        var catalog = HolidayCatalog.Load(OpenCachedFiles().Concat(RuleFiles.Open()));

        foreach (var problem in catalog.Problems)
        {
            switch (problem.Kind)
            {
                // Expected: every cached country makes its bundled copy a duplicate.
                case CatalogProblemKind.InvalidFile when problem.Reason.Contains("was already loaded", StringComparison.Ordinal):
                    break;
                case CatalogProblemKind.InvalidFile or CatalogProblemKind.NewerSchema:
                    logger.LogWarning(
                        "Skipped the holiday rules file {File}: {Reason}. The bundled rules are used for that country instead.",
                        problem.File, problem.Reason);
                    break;
                default:
                    logger.LogDebug(
                        "Holiday {Rule} in {Region} ({File}) was skipped: {Reason}",
                        problem.Rule, problem.RegionPath, problem.File, problem.Reason);
                    break;
            }
        }

        return new HolidayCatalogSnapshot(catalog, Interlocked.Increment(ref _generation));
    }

    private List<Stream> OpenCachedFiles()
    {
        var streams = new List<Stream>();
        if (settings.CurrentValue.Offline)
        {
            return streams;
        }

        IReadOnlyList<string> paths;
        try
        {
            paths = [.. cache.CachedRuleFiles()];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not list the cached holiday rules folder under {Root}; the bundled rules are used instead.", cache.Root);
            return streams;
        }

        foreach (var path in paths)
        {
            try
            {
                streams.Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Could not open the cached holiday rules file {File}; the bundled rules are used instead.", path);
            }
        }

        return streams;
    }
}
