using System.Text;
using HolidayRules;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.Holidays;

public sealed class HolidayCatalogProviderTests : IDisposable
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    private readonly TempCacheDirectory _temp = new();
    private readonly ListLogger<HolidayCatalogProvider> _logger = new();

    public void Dispose() => _temp.Dispose();

    private HolidayCatalogProvider Provider(bool offline = false) =>
        new(_temp.Cache, new TestOptionsMonitor<HolidaysSettings>(new HolidaysSettings { Offline = offline }), _logger);

    private static string ChristmasName(IHolidayCatalogProvider provider) =>
        provider.Current.Catalog.Holidays("AU/VIC", Christmas, Christmas, ["en"])
            .Single(h => h.Id == "christmas-day").Name;

    private void CacheAustralia(Action<System.Text.Json.Nodes.JsonObject>? change = null)
    {
        var au = BundledRules.Country("AU").WithName("christmas-day", "Cached Christmas");
        change?.Invoke(au);
        _temp.Write("rules/AU.json", au.ToJsonString());
    }

    [Fact]
    public void UnlistableRulesFolder_FallsBackToBundled_WithOneWarning()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        CacheAustralia();
        var rules = Path.Combine(_temp.Root, "rules");
        File.SetUnixFileMode(rules, UnixFileMode.None);
        try
        {
            var provider = Provider();

            provider.Current.Catalog.HasRegion("AU/VIC").Should().BeTrue();
            ChristmasName(provider).Should().Be("Christmas Day");
            _logger.Warnings.Should().ContainSingle();
        }
        finally
        {
            File.SetUnixFileMode(rules, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void NoCache_LoadsTheBundledRules()
    {
        var catalog = Provider().Current.Catalog;

        catalog.HasRegion("AU/VIC").Should().BeTrue();
        catalog.HasRegion("CN").Should().BeTrue();
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void CachedCountry_WinsOverBundled()
    {
        CacheAustralia();

        ChristmasName(Provider()).Should().Be("Cached Christmas");
        _logger.Warnings.Should().BeEmpty("the bundled AU file being skipped as already loaded is expected");
    }

    [Fact]
    public void Offline_IgnoresTheCache()
    {
        CacheAustralia();

        ChristmasName(Provider(offline: true)).Should().Be("Christmas Day");
    }

    [Fact]
    public void CachedFileWithNewerSchema_IsSkipped_BundledUsed()
    {
        CacheAustralia(au => au["schemaVersion"] = EngineInfo.SupportedSchemaVersion + 1);

        ChristmasName(Provider()).Should().Be("Christmas Day");
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("AU.json");
    }

    [Fact]
    public void CorruptCachedFile_IsSkipped_BundledUsed()
    {
        _temp.Write("rules/AU.json", "{ not json");

        ChristmasName(Provider()).Should().Be("Christmas Day");
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("AU.json");
    }

    [Fact]
    public void Current_IsLoadedOnce()
    {
        var provider = Provider();

        provider.Current.Should().BeSameAs(provider.Current);
    }

    [Fact]
    public void Reload_SwapsTheSnapshot_AndBumpsGeneration()
    {
        var provider = Provider();
        var first = provider.Current;
        ChristmasName(provider).Should().Be("Christmas Day");

        CacheAustralia();
        provider.Reload();

        provider.Current.Should().NotBeSameAs(first);
        provider.Current.Generation.Should().BeGreaterThan(first.Generation);
        ChristmasName(provider).Should().Be("Cached Christmas");
    }

    [Fact]
    public void Paths_AreUpperCaseUnderTheRoot()
    {
        var cache = _temp.Cache;

        cache.IndexPath.Should().Be(Path.Combine(_temp.Root, "index.json"));
        cache.RegionsPath.Should().Be(Path.Combine(_temp.Root, "regions.json"));
        cache.RulesPath("au").Should().Be(Path.Combine(_temp.Root, "rules", "AU.json"));
        cache.DatesPath("au/vic").Should().Be(Path.Combine(_temp.Root, "dates", "AU", "VIC.json"));
        cache.DatesPath("DE/BY/A").Should().Be(Path.Combine(_temp.Root, "dates", "DE", "BY", "A.json"));
    }

    [Fact]
    public void CachedRuleFiles_ListsOnlyRuleJson_AndIsEmptyWithoutAFolder()
    {
        _temp.Cache.CachedRuleFiles().Should().BeEmpty();

        _temp.Write("rules/AU.json", "{}");
        _temp.Write("rules/CN.json", "{}");
        _temp.Write("rules/CN.json.tmp", "{}");

        _temp.Cache.CachedRuleFiles().Select(Path.GetFileName).Should().BeEquivalentTo(["AU.json", "CN.json"]);
    }

    [Fact]
    public void WriteAtomic_LeavesNoTempFile_AndReplaces()
    {
        var path = _temp.Cache.RulesPath("AU");

        _temp.Cache.WriteAtomic(path, Encoding.UTF8.GetBytes("first"));
        _temp.Cache.WriteAtomic(path, Encoding.UTF8.GetBytes("second"));

        File.ReadAllText(path).Should().Be("second");
        File.Exists(path + ".tmp").Should().BeFalse();
    }
}
