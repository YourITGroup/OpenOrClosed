using System.Net;
using System.Text.Json.Nodes;
using HolidayRules;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>The background refresh from the registry, against a stub registry (#91).</summary>
public sealed class HolidayRegistryRefresherTests : IDisposable
{
    private const string Version = "2026.12.20.1";

    private readonly TempCacheDirectory _temp = new();
    private readonly StubHttpMessageHandler _registry = new();
    private readonly TestOptionsMonitor<HolidaysSettings> _settings =
        new(new HolidaysSettings { RegistryUrl = "https://registry.test" });
    private readonly ListLogger<HolidayRegistryRefresher> _logger = new();
    private readonly HolidayCatalogProvider _catalog;
    private readonly HolidayRegionTracker _tracker;
    private HolidayCacheDirectory _cache;
    private HolidayDatesStore? _dates;

    public HolidayRegistryRefresherTests()
    {
        _cache = _temp.Cache;
        _catalog = new HolidayCatalogProvider(_cache, _settings, new ListLogger<HolidayCatalogProvider>());
        _tracker = new HolidayRegionTracker(_cache, new ListLogger<HolidayRegionTracker>());
        _tracker.Record("AU/VIC");
        _tracker.Record("CN");
        ServeRegistry(Version);
    }

    public void Dispose() => _temp.Dispose();

    private void ServeRegistry(string version, int schemaVersion = 0)
    {
        _registry.Serve("index.json", Index(version, schemaVersion == 0 ? EngineInfo.SupportedSchemaVersion : schemaVersion));
        foreach (var code in new[] { "AU", "CN", "DE" })
        {
            _registry.Serve($"rules/{code}.json", RuleFile(code, version));
        }
    }

    private static string Index(string version, int schemaVersion) => new JsonObject
    {
        ["schemaVersion"] = schemaVersion,
        ["version"] = version,
        ["generated"] = "2026-12-20T00:00:00Z",
        ["countries"] = new JsonArray(
            Country("AU", new JsonObject { ["code"] = "AU/VIC", ["names"] = new JsonObject(), ["regions"] = new JsonArray() }),
            Country("CN"),
            Country("DE", new JsonObject { ["code"] = "DE/BY", ["names"] = new JsonObject(), ["regions"] = new JsonArray() })),
    }.ToJsonString();

    private static JsonObject Country(string code, params JsonNode[] regions) => new()
    {
        ["code"] = code,
        ["names"] = new JsonObject { ["en"] = code },
        ["langs"] = new JsonArray("en"),
        ["regions"] = new JsonArray(regions),
    };

    private static string RuleFile(string code, string version, int? schemaVersion = null)
    {
        var file = BundledRules.Country(code);
        file["version"] = version;
        if (schemaVersion is { } schema)
        {
            file["schemaVersion"] = schema;
        }

        return file.ToJsonString();
    }

    private static string DatesFile(string region, string version) =>
        $$"""{"schemaVersion":1,"version":"{{version}}","region":"{{region}}","from":"2026-01-01","to":"2031-12-31","holidays":[]}""";

    private HolidayRegistryRefresher NewRefresher(HolidayRegionTracker? tracker = null, IHolidayCatalogProvider? catalog = null) => new(
        new StubHttpClientFactory(_registry),
        _cache,
        tracker ?? _tracker,
        catalog ?? _catalog,
        _dates = new HolidayDatesStore(_cache, new ListLogger<HolidayDatesStore>()),
        _settings,
        _logger);

    private Task<int> Refresh() => NewRefresher().RefreshAsync(CancellationToken.None);

    private List<string> TakeRequests()
    {
        var requests = _registry.Requests.ToList();
        _registry.Requests.Clear();
        return requests;
    }

    [Fact]
    public async Task Offline_MakesNoRequests()
    {
        _settings.CurrentValue = new HolidaysSettings { RegistryUrl = "https://registry.test", Offline = true };

        (await Refresh()).Should().Be(0);

        _registry.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task FirstRefresh_FetchesRulesForTrackedCountries_AndTheIndex()
    {
        var generation = _catalog.Current.Generation;

        (await Refresh()).Should().Be(3);

        TakeRequests().Should().BeEquivalentTo(["index.json", "rules/AU.json", "rules/CN.json"]);
        File.Exists(_cache.IndexPath).Should().BeTrue();
        File.Exists(_cache.RulesPath("AU")).Should().BeTrue();
        File.Exists(_cache.RulesPath("CN")).Should().BeTrue();
        _catalog.Current.Generation.Should().BeGreaterThan(generation);
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task IndexOnly_DoesNotReloadTheCatalogue()
    {
        // No regions in use: only index.json is written, and loading every country's rules for it
        // would cost tens of megabytes for nothing.
        var nothingTracked = new HolidayRegionTracker(
            new HolidayCacheDirectory(Path.Combine(_temp.Root, "empty-tracker")), new ListLogger<HolidayRegionTracker>());
        var catalog = new CountingCatalog();

        (await NewRefresher(nothingTracked, catalog).RefreshAsync(CancellationToken.None)).Should().Be(1);

        catalog.Reloads.Should().Be(0);
        _dates!.Generation.Should().Be(0);
    }

    [Fact]
    public async Task RulesOnly_ReloadsTheCatalogue_ButKeepsTheDatesCache()
    {
        var catalog = new CountingCatalog();

        await NewRefresher(catalog: catalog).RefreshAsync(CancellationToken.None);

        catalog.Reloads.Should().Be(1);
        _dates!.Generation.Should().Be(0);
    }

    [Fact]
    public async Task DatesWritten_ClearsTheDatesCache()
    {
        _settings.CurrentValue = new HolidaysSettings { RegistryUrl = "https://registry.test", Source = HolidayDataSource.Dates };
        _registry.Serve("dates/AU/VIC.json", DatesFile("AU/VIC", Version));

        await Refresh();

        _dates!.Generation.Should().Be(1);
    }

    [Fact]
    public async Task SameVersion_SecondRefreshFetchesOnlyTheIndex()
    {
        await Refresh();
        TakeRequests();
        var generation = _catalog.Current.Generation;

        (await Refresh()).Should().Be(0);

        TakeRequests().Should().Equal("index.json");
        _catalog.Current.Generation.Should().Be(generation);
    }

    [Fact]
    public async Task NewVersion_RefetchesTrackedFiles()
    {
        await Refresh();
        TakeRequests();
        ServeRegistry("2026.12.21.1");

        (await Refresh()).Should().Be(3);

        TakeRequests().Should().BeEquivalentTo(["index.json", "rules/AU.json", "rules/CN.json"]);
    }

    [Fact]
    public async Task NewTrackedRegion_IsFetchedWithoutAVersionChange()
    {
        await Refresh();
        TakeRequests();
        _tracker.Record("DE/BY");

        await Refresh();

        TakeRequests().Should().BeEquivalentTo(["index.json", "rules/DE.json"]);
    }

    [Fact]
    public async Task TrackedRegionTheIndexDoesNotList_IsNotRequested()
    {
        _tracker.Record("XX/YY");

        await Refresh();

        TakeRequests().Should().NotContain(r => r.Contains("XX"));
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task DatesSource_AlsoFetchesDatesFiles_404Skipped()
    {
        _settings.CurrentValue = new HolidaysSettings { RegistryUrl = "https://registry.test", Source = HolidayDataSource.Dates };
        _registry.Serve("dates/AU/VIC.json", DatesFile("AU/VIC", Version));

        (await Refresh()).Should().Be(4);

        TakeRequests().Should().BeEquivalentTo(["index.json", "rules/AU.json", "rules/CN.json", "dates/AU/VIC.json", "dates/CN.json"]);
        File.Exists(_cache.DatesPath("AU/VIC")).Should().BeTrue();
        File.Exists(_cache.DatesPath("CN")).Should().BeFalse();
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task NewerSchemaIndex_WarnsOncePerVersion_KeepsCache()
    {
        await Refresh();
        var cachedIndex = File.ReadAllText(_cache.IndexPath);
        ServeRegistry("2027.01.01.1", EngineInfo.SupportedSchemaVersion + 1);
        var refresher = NewRefresher();

        (await refresher.RefreshAsync(CancellationToken.None)).Should().Be(0);
        (await refresher.RefreshAsync(CancellationToken.None)).Should().Be(0);

        _logger.Warnings.Should().ContainSingle();
        File.ReadAllText(_cache.IndexPath).Should().Be(cachedIndex);

        ServeRegistry("2027.01.02.1", EngineInfo.SupportedSchemaVersion + 1);
        await refresher.RefreshAsync(CancellationToken.None);
        _logger.Warnings.Should().HaveCount(2);
    }

    [Fact]
    public async Task NewerSchemaRuleFile_KeepsThePreviousCopy()
    {
        await Refresh();
        var cachedAustralia = File.ReadAllText(_cache.RulesPath("AU"));
        ServeRegistry("2026.12.21.1");
        _registry.Serve("rules/AU.json", RuleFile("AU", "2026.12.21.1", EngineInfo.SupportedSchemaVersion + 1));

        await Refresh();

        File.ReadAllText(_cache.RulesPath("AU")).Should().Be(cachedAustralia);
        File.ReadAllText(_cache.RulesPath("CN")).Should().Contain("2026.12.21.1");
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("rules/AU.json");
    }

    [Fact]
    public async Task NetworkFailure_LogsAndKeepsCache()
    {
        await Refresh();
        var cachedIndex = File.ReadAllText(_cache.IndexPath);
        _registry.Throw = new HttpRequestException("no route to host");

        var act = () => Refresh();

        (await act.Should().NotThrowAsync()).Subject.Should().Be(0);
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("index.json");
        File.ReadAllText(_cache.IndexPath).Should().Be(cachedIndex);
    }

    [Fact]
    public async Task ReadOnlyCache_LogsAndDoesNotThrow()
    {
        var blocker = Path.Combine(_temp.Root, "blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        _cache = new HolidayCacheDirectory(Path.Combine(blocker, "cache"));

        var act = () => Refresh();

        (await act.Should().NotThrowAsync()).Subject.Should().Be(0);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task IndexIsWrittenLast_SoAFailedRunRetries()
    {
        _registry.Responses["rules/CN.json"] = (HttpStatusCode.InternalServerError, string.Empty);

        await Refresh();

        File.Exists(_cache.IndexPath).Should().BeFalse();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("rules/CN.json");
        TakeRequests();

        _registry.Serve("rules/CN.json", RuleFile("CN", Version));
        await Refresh();

        TakeRequests().Should().Contain("rules/CN.json");
        File.Exists(_cache.IndexPath).Should().BeTrue();
    }

    private sealed class CountingCatalog : IHolidayCatalogProvider
    {
        public int Reloads { get; private set; }

        public HolidayCatalogSnapshot Current => throw new InvalidOperationException("The refresher must not load the catalogue.");

        public void Reload() => Reloads++;
    }
}
