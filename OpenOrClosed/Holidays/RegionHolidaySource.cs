using System.Collections.Concurrent;
using HolidayRules;

namespace OpenOrClosed.Core.Holidays;

/// <summary>One occurrence of a region holiday, with every language's name kept so callers can choose.</summary>
internal sealed record RegionOccurrence(
    string Id,
    IReadOnlyDictionary<string, string> Names,
    string FallbackName,
    DateOnly Start,
    DateOnly End,
    HolidayType Type,
    bool Substitute);

/// <summary>
/// Region holidays and rule occurrences from the HolidayRules engine, cached per region (or rule)
/// and calendar year. The engine is asked with no languages, so <see cref="RegionOccurrence.FallbackName"/>
/// is the country's own-language name and the caller picks a language from <see cref="RegionOccurrence.Names"/>.
/// </summary>
internal sealed class RegionHolidaySource(IHolidayCatalogProvider catalog)
{
    private readonly ConcurrentDictionary<(int Generation, string Path, int Year), IReadOnlyList<RegionOccurrence>> _regionYears = new();
    private readonly ConcurrentDictionary<(string Rule, int Year), RuleResult> _ruleYears = new();
    private int _engineCalls;

    /// <summary>How many times the engine was asked for a region's year; for tests of the cache.</summary>
    internal int EngineCalls => Volatile.Read(ref _engineCalls);

    public HolidayCatalog Catalog => catalog.Current.Catalog;

    public bool HasRegion(string? regionPath) =>
        !string.IsNullOrWhiteSpace(regionPath) && catalog.Current.Catalog.HasRegion(Normalise(regionPath));

    /// <summary>
    /// The region's occurrences overlapping <paramref name="from"/> to <paramref name="to"/>, ordered by
    /// start and then the region's own order; empty for an unknown region.
    /// </summary>
    public IReadOnlyList<RegionOccurrence> Occurrences(string regionPath, DateOnly from, DateOnly to)
    {
        if (from > to || !HasRegion(regionPath))
        {
            return [];
        }

        var snapshot = catalog.Current;
        var path = Normalise(regionPath);
        var seen = new HashSet<(string, DateOnly)>();
        var result = new List<RegionOccurrence>();

        // A year earlier too, in case the engine lists an occurrence that spans New Year only under
        // the year it starts in.
        for (var year = Math.Max(1, from.Year - 1); year <= to.Year; year++)
        {
            var occurrences = _regionYears.GetOrAdd(
                (snapshot.Generation, path, year), key => LoadYear(snapshot.Catalog, key.Path, key.Year));

            foreach (var occurrence in occurrences)
            {
                if (occurrence.Start <= to && occurrence.End >= from && seen.Add((occurrence.Id, occurrence.Start)))
                {
                    result.Add(occurrence);
                }
            }
        }

        // Stable, so occurrences with the same start keep the region's order.
        return [.. result.OrderBy(o => o.Start)];
    }

    /// <summary>A rule's occurrences overlapping the window; empty when the rule is invalid or unsupported.</summary>
    public RuleResult Rule(string rule, DateOnly from, DateOnly to)
    {
        var seen = new HashSet<DateOnly>();
        var occurrences = new List<DateRange>();
        RuleResult? last = null;

        // A year earlier too, in case the engine lists an occurrence that spans New Year only under
        // the year it starts in.
        for (var year = Math.Max(1, from.Year - 1); year <= to.Year; year++)
        {
            last = _ruleYears.GetOrAdd((rule, year), static k =>
                RuleEvaluator.Evaluate(k.Rule, new DateOnly(k.Year, 1, 1), new DateOnly(k.Year, 12, 31)));

            if (last.Status != RuleStatus.Ok)
            {
                return last;
            }

            occurrences.AddRange(last.Occurrences.Where(o => o.Start <= to && o.End >= from && seen.Add(o.Start)));
        }

        return new RuleResult(RuleStatus.Ok, null, [.. occurrences.OrderBy(o => o.Start)]);
    }

    internal static string Normalise(string regionPath) => regionPath.Trim().ToUpperInvariant();

    private IReadOnlyList<RegionOccurrence> LoadYear(HolidayCatalog catalogue, string path, int year)
    {
        Interlocked.Increment(ref _engineCalls);
        return
        [
            .. catalogue.Holidays(path, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), [])
                .Select(h => new RegionOccurrence(h.Id, h.Names, h.Name, h.Start, h.End, h.Type, h.Substitute)),
        ];
    }
}
