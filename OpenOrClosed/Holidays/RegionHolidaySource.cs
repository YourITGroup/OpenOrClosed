using System.Collections.Concurrent;
using HolidayRules;
using Microsoft.Extensions.Options;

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
/// Region holidays and rule occurrences, cached per region (or rule) and calendar year. Region
/// holidays come from the HolidayRules engine or, with <see cref="HolidayDataSource.Dates"/>, from the
/// region's dates file for the years it covers. The engine is asked with no languages, so
/// <see cref="RegionOccurrence.FallbackName"/> is the country's own-language name and the caller picks
/// a language from <see cref="RegionOccurrence.Names"/>.
/// </summary>
internal sealed class RegionHolidaySource(
    IHolidayCatalogProvider catalog,
    HolidayDatesStore dates,
    IOptionsMonitor<HolidaysSettings> settings)
{
    private readonly ConcurrentDictionary<YearKey, IReadOnlyList<RegionOccurrence>> _regionYears = new();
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
        var file = settings.CurrentValue.Source == HolidayDataSource.Dates ? dates.Find(path) : null;
        var datesGeneration = file is null ? -1 : dates.Generation;
        var seen = new HashSet<(string, DateOnly)>();
        var result = new List<RegionOccurrence>();

        // A year earlier too, in case the engine lists an occurrence that spans New Year only under
        // the year it starts in.
        for (var year = Math.Max(1, from.Year - 1); year <= to.Year; year++)
        {
            var fromFile = file is not null && file.From.Year <= year && year <= file.To.Year;
            var occurrences = _regionYears.GetOrAdd(
                new YearKey(snapshot.Generation, fromFile ? datesGeneration : -1, path, year),
                key => fromFile ? LoadFileYear(snapshot.Catalog, file!, key.Path, key.Year) : LoadYear(snapshot.Catalog, key.Path, key.Year));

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

    /// <summary>
    /// A year from the dates file: its holidays overlapping the year. A name with no language the
    /// caller asks for falls back to the rules' own-language name for the same id and start, then to the
    /// file's first name.
    /// </summary>
    private IReadOnlyList<RegionOccurrence> LoadFileYear(HolidayCatalog catalogue, DatesFile file, string path, int year)
    {
        var (first, last) = (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
        var ruleNames = new Dictionary<(string, DateOnly), string>();
        foreach (var occurrence in LoadYear(catalogue, path, year))
        {
            ruleNames.TryAdd((occurrence.Id, occurrence.Start), occurrence.FallbackName);
        }

        return
        [
            .. file.Holidays
                .Where(h => h.Start <= last && h.End >= first)
                .Select(h => new RegionOccurrence(
                    h.Id,
                    h.Names,
                    ruleNames.GetValueOrDefault((h.Id, h.Start)) ?? h.Names.Values.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? h.Id,
                    h.Start,
                    h.End,
                    ParseType(h.Type),
                    h.Substitute)),
        ];
    }

    /// <summary>An unknown type (from a newer registry) counts as an observance: listed, but off by default.</summary>
    private static HolidayType ParseType(string type) =>
        Enum.TryParse<HolidayType>(type, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : HolidayType.Observance;

    private IReadOnlyList<RegionOccurrence> LoadYear(HolidayCatalog catalogue, string path, int year)
    {
        Interlocked.Increment(ref _engineCalls);
        return
        [
            .. catalogue.Holidays(path, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), [])
                .Select(h => new RegionOccurrence(h.Id, h.Names, h.Name, h.Start, h.End, h.Type, h.Substitute)),
        ];
    }

    /// <summary>
    /// A cached year: <see cref="DatesGeneration"/> is the dates store's generation for a year read from
    /// a dates file and -1 for one worked out from the rules, so switching <c>Source</c> or clearing the
    /// store never serves the other kind.
    /// </summary>
    private readonly record struct YearKey(int Generation, int DatesGeneration, string Path, int Year);
}
