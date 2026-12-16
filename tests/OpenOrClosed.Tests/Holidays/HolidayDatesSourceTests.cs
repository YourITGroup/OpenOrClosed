using HolidayRules;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.Holidays;

/// <summary><c>Source: Dates</c> reads the registry's dates files and falls back to the rules per year (#91).</summary>
public sealed class HolidayDatesSourceTests : IDisposable
{
    private static readonly string[] English = ["en"];

    private readonly TempCacheDirectory _temp = new();
    private readonly TestOptionsMonitor<HolidaysSettings> _settings =
        new(new HolidaysSettings { Offline = true, Source = HolidayDataSource.Dates });
    private readonly ListLogger<HolidayDatesStore> _datesLogger = new();

    public HolidayDatesSourceTests() => WriteVictoria(EngineInfo.SupportedSchemaVersion);

    public void Dispose() => _temp.Dispose();

    private static DateOnly D(string value) => DateOnly.Parse(value);

    private void WriteVictoria(int schemaVersion) => _temp.Write("dates/AU/VIC.json", $$"""
        {
          "schemaVersion": {{schemaVersion}},
          "version": "2026.12.14.1",
          "region": "AU/VIC",
          "from": "2026-01-01",
          "to": "2026-12-31",
          "holidays": [
            { "id": "christmas-day", "name": { "en": "From dates file" }, "start": "2026-12-25", "end": "2026-12-25", "type": "public", "substitute": false }
          ]
        }
        """);

    private HolidayCalendar NewCalendar()
    {
        var provider = new HolidayCatalogProvider(_temp.Cache, _settings, new ListLogger<HolidayCatalogProvider>());
        var dates = new HolidayDatesStore(_temp.Cache, _datesLogger);
        var source = new RegionHolidaySource(provider, dates, _settings);
        var tracker = new HolidayRegionTracker(
            new HolidayCacheDirectory(Path.Combine(_temp.Root, "tracker")), new ListLogger<HolidayRegionTracker>());
        return new HolidayCalendar(source, tracker, new ListLogger<HolidayCalendar>());
    }

    private IReadOnlyList<ResolvedHoliday> Resolve(string region, string from, string to) =>
        NewCalendar().Resolve(new HolidaySchedule { Region = region }, D(from), D(to), English);

    [Fact]
    public void Dates_InsideWindow_UsesTheFile()
    {
        Resolve("AU/VIC", "2026-12-20", "2026-12-31").Select(r => (r.Id, r.Name, r.Start))
            .Should().Equal(("christmas-day", "From dates file", D("2026-12-25")));
    }

    [Fact]
    public void Dates_OutsideWindow_FallsBackToRules()
    {
        Resolve("AU/VIC", "2027-03-20", "2027-03-31").Should().Contain(r => r.Id == "good-friday" && r.Start == D("2027-03-26"));
    }

    [Fact]
    public void Dates_NoFileForRegion_FallsBackToRules()
    {
        Resolve("AU/NSW", "2026-12-25", "2026-12-25").Should().ContainSingle()
            .Which.Name.Should().Be("Christmas Day");
    }

    [Fact]
    public void Dates_NewerSchemaFile_Ignored()
    {
        WriteVictoria(EngineInfo.SupportedSchemaVersion + 1);

        Resolve("AU/VIC", "2026-12-25", "2026-12-25").Should().ContainSingle()
            .Which.Name.Should().Be("Christmas Day");
        _datesLogger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public void Dates_CorruptFile_Ignored_WithOneWarning()
    {
        _temp.Write("dates/AU/VIC.json", "{ not json");
        var calendar = NewCalendar();

        calendar.Resolve(new HolidaySchedule { Region = "AU/VIC" }, D("2026-12-25"), D("2026-12-25"), English)
            .Should().ContainSingle().Which.Name.Should().Be("Christmas Day");
        calendar.Resolve(new HolidaySchedule { Region = "AU/VIC" }, D("2026-12-26"), D("2026-12-26"), English);
        _datesLogger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public void Dates_NameWithoutTheLanguage_FallsBackToTheRulesName()
    {
        _temp.Write("dates/AU/VIC.json", """
            {
              "schemaVersion": 1, "version": "x", "region": "AU/VIC", "from": "2026-01-01", "to": "2026-12-31",
              "holidays": [
                { "id": "christmas-day", "name": { "fr": "Noël" }, "start": "2026-12-25", "end": "2026-12-25", "type": "public", "substitute": false },
                { "id": "only-here", "name": { "fr": "Seulement ici" }, "start": "2026-12-26", "end": "2026-12-26", "type": "public", "substitute": false }
              ]
            }
            """);

        Resolve("AU/VIC", "2026-12-25", "2026-12-26").Select(r => r.Name).Should().Equal("Christmas Day", "Seulement ici");
    }

    [Fact]
    public void Rules_IgnoresDatesFiles()
    {
        _settings.CurrentValue = new HolidaysSettings { Offline = true, Source = HolidayDataSource.Rules };

        Resolve("AU/VIC", "2026-12-25", "2026-12-25").Should().ContainSingle()
            .Which.Name.Should().Be("Christmas Day");
    }
}
