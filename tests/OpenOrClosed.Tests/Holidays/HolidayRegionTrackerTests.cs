using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.Holidays;

public sealed class HolidayRegionTrackerTests : IDisposable
{
    private readonly TempCacheDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private HolidayRegionTracker Tracker() => new(_temp.Cache, new ListLogger<HolidayRegionTracker>());

    [Fact]
    public void Record_NormalisesAndPersists_AndANewTrackerReloads()
    {
        var tracker = Tracker();

        tracker.Record("au/vic").Should().BeTrue();
        tracker.Record("CN").Should().BeTrue();

        File.Exists(_temp.Cache.RegionsPath).Should().BeTrue();
        Tracker().Regions.Should().BeEquivalentTo(["AU/VIC", "CN"]);
    }

    [Fact]
    public void Record_Duplicate_ReturnsFalse_AndRaisesRegionAddedOnce()
    {
        var tracker = Tracker();
        var raised = 0;
        tracker.RegionAdded += () => raised++;

        tracker.Record("AU/VIC").Should().BeTrue();
        tracker.Record("AU/VIC").Should().BeFalse();
        tracker.Record("au/vic").Should().BeFalse();

        raised.Should().Be(1);
    }

    [Fact]
    public void Record_NullOrBlank_IsIgnored()
    {
        var tracker = Tracker();

        tracker.Record(null).Should().BeFalse();
        tracker.Record("  ").Should().BeFalse();
        tracker.Regions.Should().BeEmpty();
    }

    [Fact]
    public void CorruptRegionsFile_StartsEmpty_AndIsRewritten()
    {
        _temp.Write("regions.json", "{ not json");
        var logger = new ListLogger<HolidayRegionTracker>();
        var tracker = new HolidayRegionTracker(_temp.Cache, logger);

        tracker.Regions.Should().BeEmpty();
        logger.Warnings.Should().ContainSingle();
        tracker.Record("CN").Should().BeTrue();
        Tracker().Regions.Should().BeEquivalentTo(["CN"]);
    }

    [Fact]
    public void UnwritableFolder_StillTracksInMemory()
    {
        // A file where the cache folder should be makes every write fail.
        var blocked = Path.Combine(_temp.Root, "blocked");
        _temp.Write("blocked", "a file, not a folder");
        var logger = new ListLogger<HolidayRegionTracker>();
        var tracker = new HolidayRegionTracker(new HolidayCacheDirectory(blocked), logger);

        tracker.Record("CN").Should().BeTrue();

        tracker.Regions.Should().BeEquivalentTo(["CN"]);
        logger.Warnings.Should().ContainSingle();
    }
}
