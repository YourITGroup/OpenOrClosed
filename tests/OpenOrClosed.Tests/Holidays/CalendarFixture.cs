using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Tests.TestDoubles;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>
/// One offline, bundled-rules catalogue for a test class (loading it takes a few hundred ms), and a
/// calendar over it. <see cref="NewCalendar"/> gives a calendar with empty caches and a fresh tracker.
/// </summary>
public sealed class CalendarFixture : IDisposable
{
    private readonly TempCacheDirectory _temp = new();

    public CalendarFixture()
    {
        Settings = new TestOptionsMonitor<HolidaysSettings>(new HolidaysSettings { Offline = true });
        Provider = new HolidayCatalogProvider(_temp.Cache, Settings, new ListLogger<HolidayCatalogProvider>());
        _ = Provider.Current;
        Calendar = NewCalendar();
    }

    internal TestOptionsMonitor<HolidaysSettings> Settings { get; }

    internal HolidayCatalogProvider Provider { get; }

    internal TestCalendar Calendar { get; }

    internal TestCalendar NewCalendar()
    {
        var tracker = new HolidayRegionTracker(
            new HolidayCacheDirectory(Path.Combine(_temp.Root, Guid.NewGuid().ToString("N"))),
            new ListLogger<HolidayRegionTracker>());
        var source = new RegionHolidaySource(Provider, new HolidayDatesStore(_temp.Cache, new ListLogger<HolidayDatesStore>()), Settings);
        return new TestCalendar(new HolidayCalendar(source, tracker, new ListLogger<HolidayCalendar>()), source, tracker);
    }

    public void Dispose() => _temp.Dispose();

    internal sealed record TestCalendar(HolidayCalendar Calendar, RegionHolidaySource Source, HolidayRegionTracker Tracker);
}
