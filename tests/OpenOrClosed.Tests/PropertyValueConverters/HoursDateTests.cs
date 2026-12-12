using OpenOrClosed.Core.PropertyValueConverters;
using OpenOrClosed.Core.TimeZones;

namespace OpenOrClosed.Tests.PropertyValueConverters;

public class HoursDateTests
{
    private static ResolvedTimeZone Sydney => HoursTimeZone.Find("Australia/Sydney")!;

    [Fact]
    public void TodayIn_Zone_IsTheZonesDate()
    {
        // 21:30 UTC on Sunday 13 December is already Monday 14 December in Sydney (UTC+11).
        var today = HoursDate.TodayIn(Sydney, new DateTimeOffset(2026, 12, 13, 21, 30, 0, TimeSpan.Zero));

        today.Should().Be(new DateTime(2026, 12, 14));
        today.Kind.Should().Be(DateTimeKind.Unspecified);
    }

    [Fact]
    public void TodayIn_NoZone_IsServerLocalDate()
    {
        var utcNow = new DateTimeOffset(2026, 12, 13, 21, 30, 0, TimeSpan.Zero);

        var today = HoursDate.TodayIn(null, utcNow);

        today.Should().Be(utcNow.LocalDateTime.Date);
        today.Kind.Should().Be(DateTimeKind.Local);
    }

    [Fact]
    public void ToOffset_Summer()
        => HoursDate.ToOffset(new DateTime(2026, 12, 14, 9, 0, 0), Sydney.Zone)
            .Should().Be(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(11)));

    [Fact]
    public void ToOffset_Winter()
        => HoursDate.ToOffset(new DateTime(2026, 7, 14, 9, 0, 0), Sydney.Zone)
            .Should().Be(new DateTimeOffset(2026, 7, 14, 9, 0, 0, TimeSpan.FromHours(10)));

    [Fact]
    public void ToOffset_SpringForwardGap_MovesForward()
    {
        var result = HoursDate.ToOffset(new DateTime(2026, 10, 4, 2, 30, 0), Sydney.Zone);

        result.Should().Be(new DateTimeOffset(2026, 10, 4, 3, 30, 0, TimeSpan.FromHours(11)));
        result.Offset.Should().Be(TimeSpan.FromHours(11));
    }

    [Fact]
    public void ToOffset_FallBackOverlap_TakesEarlier()
    {
        var result = HoursDate.ToOffset(new DateTime(2026, 4, 5, 2, 30, 0), Sydney.Zone);

        result.Should().Be(new DateTimeOffset(2026, 4, 5, 2, 30, 0, TimeSpan.FromHours(11)));
        result.Offset.Should().Be(TimeSpan.FromHours(11));
    }
}
