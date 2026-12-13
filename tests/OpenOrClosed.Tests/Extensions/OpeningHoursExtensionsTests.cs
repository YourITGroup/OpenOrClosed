using OpenOrClosed.Core.Extensions;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Tests.Extensions;

public class OpeningHoursExtensionsTests
{
    /// <summary>
    /// Parses "HH:mm". Not <see cref="TimeSpan.Parse(string)"/>, which overflows on "24:00"
    /// because it caps the hour component at 23 - the whole reason HoursTimeSpanJsonConverter
    /// exists.
    /// </summary>
    private static TimeSpan Time(string value)
    {
        var parts = value.Split(':');
        return new TimeSpan(int.Parse(parts[0]), int.Parse(parts[1]), 0);
    }

    private static HoursRange Range(string start, string end) =>
        new() { Start = Time(start), End = Time(end) };

    /// <summary>Nine to five every day, so a holiday's effect is always visible.</summary>
    private static readonly WeeklyHoursDay[] NineToFive =
    [
        .. new[]
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
            DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
        }.Select(day => new WeeklyHoursDay { Day = day, Ranges = [Range("09:00", "17:00")] }),
    ];

    private static WeeklyHoursDay[] ClosedAllWeek =>
        [.. NineToFive.Select(day => new WeeklyHoursDay { Day = day.Day, Ranges = [] })];

    private static HolidaySchedule Schedule(params Holiday[] holidays) =>
        new() { DefaultHours = [Range("10:00", "14:00")], Holidays = holidays };

    private static Holiday Holiday(
        string name, string start, string end,
        HolidayHoursMode mode = HolidayHoursMode.Closed,
        bool repeat = false,
        params HoursRange[] hours) =>
        new()
        {
            Name = name,
            Start = DateOnly.Parse(start),
            End = DateOnly.Parse(end),
            RepeatYearly = repeat,
            HoursMode = mode,
            Hours = hours,
        };

    [Fact]
    public void OpeningHoursOn_WithNoHolidaysUsesTheWeeklySchedule()
    {
        var result = NineToFive.OpeningHoursOn(new DateOnly(2026, 8, 20));

        result.IsOpen.Should().BeTrue();
        result.Ranges.Should().HaveCount(1);
        result.Holiday.Should().BeNull();
        result.Date.Should().Be(new DateOnly(2026, 8, 20));
    }

    [Fact]
    public void OpeningHoursOn_PicksTheRangesForTheRightDayOfWeek()
    {
        var weekdaysOnly = new[]
        {
            new WeeklyHoursDay { Day = DayOfWeek.Thursday, Ranges = [Range("09:00", "17:00")] },
            new WeeklyHoursDay { Day = DayOfWeek.Friday, Ranges = [] },
        };

        // 20 August 2026 is a Thursday, 21 August a Friday.
        weekdaysOnly.OpeningHoursOn(new DateOnly(2026, 8, 20)).IsOpen.Should().BeTrue();
        weekdaysOnly.OpeningHoursOn(new DateOnly(2026, 8, 21)).IsOpen.Should().BeFalse();
    }

    [Fact]
    public void OpeningHoursOn_AClosedHolidayBeatsTheWeeklySchedule()
    {
        var result = NineToFive.OpeningHoursOn(
            new DateOnly(2026, 12, 25),
            Schedule(Holiday("Christmas", "2026-12-25", "2026-12-25")));

        result.IsOpen.Should().BeFalse();
        result.Ranges.Should().BeEmpty();
        result.Holiday!.Name.Should().Be("Christmas");
    }

    [Fact]
    public void OpeningHoursOn_ADefaultHolidayUsesTheScheduleDefaultHours()
    {
        var result = NineToFive.OpeningHoursOn(
            new DateOnly(2026, 12, 28),
            Schedule(Holiday("Boxing week", "2026-12-27", "2026-12-31", HolidayHoursMode.Default)));

        result.IsOpen.Should().BeTrue();
        result.Ranges.Should().HaveCount(1);
        result.Ranges[0].Start.Should().Be(TimeSpan.FromHours(10));
        result.Ranges[0].End.Should().Be(TimeSpan.FromHours(14));
    }

    [Fact]
    public void OpeningHoursOn_ADefaultHolidayOnAnEmptyDefaultTrackIsClosed()
    {
        // An empty default track means "closed on holidays" - that is the intended reading.
        var schedule = new HolidaySchedule
        {
            DefaultHours = [],
            Holidays = [Holiday("Shutdown", "2026-12-27", "2026-12-31", HolidayHoursMode.Default)],
        };

        var result = NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 28), schedule);

        result.IsOpen.Should().BeFalse();
        result.Ranges.Should().BeEmpty();
        result.Holiday.Should().NotBeNull();
    }

    [Fact]
    public void OpeningHoursOn_ACustomHolidayUsesItsOwnHours()
    {
        var result = NineToFive.OpeningHoursOn(
            new DateOnly(2027, 2, 4),
            Schedule(Holiday("Stocktake", "2027-02-03", "2027-02-05",
                HolidayHoursMode.Custom, false, Range("09:00", "12:00"))));

        result.Ranges.Should().HaveCount(1);
        result.Ranges[0].End.Should().Be(TimeSpan.FromHours(12));
    }

    [Fact]
    public void OpeningHoursOn_HolidayRangesAreInclusiveOfBothEnds()
    {
        var schedule = Schedule(Holiday("Shutdown", "2026-12-27", "2026-12-29"));

        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 26), schedule).Holiday.Should().BeNull();
        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 27), schedule).Holiday.Should().NotBeNull();
        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 29), schedule).Holiday.Should().NotBeNull();
        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 30), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void OpeningHoursOn_AYearlyHolidayMatchesInALaterYear()
    {
        var schedule = Schedule(Holiday("Christmas", "2020-12-25", "2020-12-25", repeat: true));

        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 25), schedule).Holiday.Should().NotBeNull();
    }

    [Fact]
    public void OpeningHoursOn_AYearlyHolidayStartingInDecemberStillMatchesInJanuary()
    {
        // This is why the previous year's occurrence has to be tested too.
        var schedule = Schedule(Holiday("Shutdown", "2020-12-27", "2021-01-02", repeat: true));

        NineToFive.OpeningHoursOn(new DateOnly(2027, 1, 1), schedule).Holiday.Should().NotBeNull();
        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 28), schedule).Holiday.Should().NotBeNull();
        NineToFive.OpeningHoursOn(new DateOnly(2027, 1, 3), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void OpeningHoursOn_AYearlyLeapDayHolidayClampsToThe28thInANonLeapYear()
    {
        // .NET's AddYears clamps 29 Feb to the 28th, which is the behaviour we want.
        var schedule = Schedule(Holiday("Leap day", "2024-02-29", "2024-02-29", repeat: true));

        NineToFive.OpeningHoursOn(new DateOnly(2026, 2, 28), schedule).Holiday.Should().NotBeNull();
        NineToFive.OpeningHoursOn(new DateOnly(2026, 3, 1), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void OpeningHoursOn_ANonRepeatingHolidayDoesNotMatchAnotherYear()
    {
        var schedule = Schedule(Holiday("One off", "2020-12-25", "2020-12-25"));

        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 25), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void OpeningHoursOn_TheEarliestStartingHolidayWinsWhenSeveralMatch()
    {
        var schedule = Schedule(
            Holiday("Later", "2026-12-24", "2026-12-26"),
            Holiday("Earlier", "2026-12-20", "2026-12-31", HolidayHoursMode.Default));

        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 25), schedule)
            .Holiday!.Name.Should().Be("Earlier");
    }

    [Fact]
    public void OpeningHoursOn_TiesBreakOnListOrder()
    {
        var schedule = Schedule(
            Holiday("First listed", "2026-12-25", "2026-12-25"),
            Holiday("Second listed", "2026-12-25", "2026-12-25", HolidayHoursMode.Default));

        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 25), schedule)
            .Holiday!.Name.Should().Be("First listed");
    }

    [Fact]
    public void OpeningHoursOn_ADayWithNoWeeklyRangesIsClosed()
    {
        var result = ClosedAllWeek.OpeningHoursOn(new DateOnly(2026, 8, 20));

        result.IsOpen.Should().BeFalse();
        result.Ranges.Should().BeEmpty();
    }

    [Fact]
    public void OpeningHoursOn_AnEmptyWeeklyScheduleIsClosedRatherThanThrowing()
    {
        Array.Empty<WeeklyHoursDay>().OpeningHoursOn(new DateOnly(2026, 8, 20))
            .IsOpen.Should().BeFalse();
    }

    [Fact]
    public void OpeningHoursOn_AnEmptyHolidayScheduleFallsBackToTheWeeklyHours()
    {
        var result = NineToFive.OpeningHoursOn(new DateOnly(2026, 8, 20), new HolidaySchedule());

        result.IsOpen.Should().BeTrue();
        result.Holiday.Should().BeNull();
    }

    [Theory]
    [InlineData("08:59", false)]
    [InlineData("09:00", true)]
    [InlineData("12:00", true)]
    [InlineData("16:59", true)]
    [InlineData("17:00", false)]  // closing at 17:00 means shut at exactly 17:00
    [InlineData("23:59", false)]
    public void IsOpenAt_TreatsARangeAsStartInclusiveEndExclusive(string time, bool expected)
    {
        var instant = new DateTime(2026, 8, 20).Add(Time(time));

        NineToFive.IsOpenAt(instant).Should().Be(expected);
    }

    [Theory]
    [InlineData("18:00")]
    [InlineData("23:59")]
    public void IsOpenAt_ARangeEndingAtMidnightCoversEveryInstantToTheEndOfTheDay(string time)
    {
        var openTillMidnight = new[]
        {
            new WeeklyHoursDay { Day = DayOfWeek.Thursday, Ranges = [Range("18:00", "24:00")] },
        };

        openTillMidnight.IsOpenAt(new DateTime(2026, 8, 20).Add(Time(time)))
            .Should().BeTrue($"{time} is before midnight");
    }

    [Fact]
    public void IsOpenAt_AClosedHolidayShutsADayThatWouldOtherwiseBeOpen()
    {
        var instant = new DateTime(2026, 12, 25, 12, 0, 0);

        NineToFive.IsOpenAt(instant).Should().BeTrue("25 December 2026 is a Friday");
        NineToFive.IsOpenAt(instant, Schedule(Holiday("Christmas", "2026-12-25", "2026-12-25")))
            .Should().BeFalse();
    }

    [Fact]
    public void IsOpenAt_UsesTheHolidayHoursNotTheWeeklyOnes()
    {
        var schedule = Schedule(Holiday("Boxing week", "2026-12-27", "2026-12-31",
            HolidayHoursMode.Default));

        // Default hours are 10:00-14:00, weekly are 09:00-17:00.
        NineToFive.IsOpenAt(new DateTime(2026, 12, 28, 9, 30, 0), schedule).Should().BeFalse();
        NineToFive.IsOpenAt(new DateTime(2026, 12, 28, 11, 0, 0), schedule).Should().BeTrue();
        NineToFive.IsOpenAt(new DateTime(2026, 12, 28, 16, 0, 0), schedule).Should().BeFalse();
    }

    [Fact]
    public void IsOpenAt_HandlesSeveralRangesInOneDay()
    {
        var split = new[]
        {
            new WeeklyHoursDay
            {
                Day = DayOfWeek.Thursday,
                Ranges = [Range("09:00", "12:30"), Range("13:30", "17:00")],
            },
        };

        split.IsOpenAt(new DateTime(2026, 8, 20, 10, 0, 0)).Should().BeTrue();
        split.IsOpenAt(new DateTime(2026, 8, 20, 13, 0, 0)).Should().BeFalse("that is the lunch gap");
        split.IsOpenAt(new DateTime(2026, 8, 20, 14, 0, 0)).Should().BeTrue();
    }

    private const string Sydney = "Australia/Sydney";

    private static WeeklyHoursDay[] SydneyDay(DayOfWeek day, string start, string end) =>
        [new WeeklyHoursDay { Day = day, TimeZone = Sydney, Ranges = [Range(start, end)] }];

    private static DateTimeOffset Utc(string iso) => DateTimeOffset.Parse(iso);

    [Fact]
    public void IsOpenAt_Instant_ConvertsIntoTheZone()
    {
        var weekly = SydneyDay(DayOfWeek.Monday, "08:00", "17:00");

        weekly.IsOpenAt(Utc("2026-12-13T21:30:00Z")).Should().BeTrue("that is Monday 08:30 in Sydney");
        weekly.IsOpenAt(Utc("2026-12-14T06:30:00Z")).Should().BeFalse("that is Monday 17:30 in Sydney");
    }

    [Fact]
    public void IsOpenAt_Instant_JustAfterLocalMidnight_UsesTheLocalDay()
    {
        var weekly = SydneyDay(DayOfWeek.Monday, "00:00", "02:00");

        weekly.IsOpenAt(Utc("2026-12-13T13:30:00Z")).Should().BeTrue("it is still Sunday in UTC but Monday 00:30 in Sydney");
    }

    [Fact]
    public void IsOpenAt_Instant_RangeEndingAt24()
    {
        var weekly = SydneyDay(DayOfWeek.Sunday, "20:00", "24:00");

        weekly.IsOpenAt(Utc("2026-12-13T12:59:00Z")).Should().BeTrue("Sunday 23:59 in Sydney");
        weekly.IsOpenAt(Utc("2026-12-13T13:00:00Z")).Should().BeFalse("Monday 00:00 in Sydney");
    }

    [Fact]
    public void OpeningHoursToday_HolidayOverridesInTheZonesToday()
    {
        var weekly = SydneyDay(DayOfWeek.Monday, "08:00", "17:00");
        var holidays = Schedule(Holiday("Closure", "2026-12-14", "2026-12-14"));

        var today = weekly.OpeningHoursToday(holidays, Utc("2026-12-13T21:30:00Z"));

        today.Date.Should().Be(new DateOnly(2026, 12, 14));
        today.Holiday.Should().NotBeNull();
        today.IsOpen.Should().BeFalse();
        today.TimeZone.Should().Be(Sydney);
    }

    [Fact]
    public void WeeklyZoneWinsOverHolidaysZone()
    {
        var weekly = SydneyDay(DayOfWeek.Monday, "08:00", "17:00");
        var holidays = new HolidaySchedule { TimeZone = "Pacific/Auckland" };

        weekly.OpeningHoursOn(new DateOnly(2026, 12, 14), holidays).TimeZone.Should().Be(Sydney);
    }

    [Fact]
    public void OpeningHoursOn_FallsBackToTheHolidaysZone()
    {
        var holidays = new HolidaySchedule { TimeZone = Sydney };

        NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 14), holidays).TimeZone.Should().Be(Sydney);
    }

    [Fact]
    public void StartOfEndOf_AreInstantsWithEachDatesOffset()
    {
        var weekly = SydneyDay(DayOfWeek.Monday, "09:00", "24:00");

        var day = weekly.OpeningHoursOn(new DateOnly(2026, 12, 14));
        var range = day.Ranges[0];

        day.StartOf(range).Should().Be(DateTimeOffset.Parse("2026-12-14T09:00:00+11:00"));
        day.EndOf(range).Should().Be(DateTimeOffset.Parse("2026-12-15T00:00:00+11:00"));
    }

    [Fact]
    public void StartOfEndOf_OnTheDayLondonsClocksGoForward_TakeEachMomentsOwnOffset()
    {
        // 29 March 2026: 01:00 GMT becomes 02:00 BST, so the day opens on +00:00 and ends on +01:00.
        var weekly = new[]
        {
            new WeeklyHoursDay { Day = DayOfWeek.Sunday, TimeZone = "Europe/London", Ranges = [Range("00:00", "24:00")] },
        };

        var day = weekly.OpeningHoursOn(new DateOnly(2026, 3, 29));
        var range = day.Ranges[0];

        day.StartOf(range).Should().Be(DateTimeOffset.Parse("2026-03-29T00:00:00+00:00"));
        day.EndOf(range).Should().Be(DateTimeOffset.Parse("2026-03-30T00:00:00+01:00"));
        day.EndOf(range)!.Value.Offset.Should().Be(TimeSpan.FromHours(1));
    }

    [Fact]
    public void EndOf_24_00_IntoSantiagosMidnightGap_MovesForwardByTheGap()
    {
        // Chile's clocks go forward at midnight: on 6 September 2026 00:00 -04:00 becomes 01:00 -03:00,
        // so a range ending at 24:00 on Saturday 5 September closes at a midnight that never happens.
        var weekly = new[]
        {
            new WeeklyHoursDay { Day = DayOfWeek.Saturday, TimeZone = "America/Santiago", Ranges = [Range("20:00", "24:00")] },
        };

        var day = weekly.OpeningHoursOn(new DateOnly(2026, 9, 5));
        var range = day.Ranges[0];

        day.StartOf(range).Should().Be(DateTimeOffset.Parse("2026-09-05T20:00:00-04:00"));
        var end = day.EndOf(range)!.Value;
        end.Should().Be(DateTimeOffset.Parse("2026-09-06T01:00:00-03:00"));
        end.DateTime.Should().Be(new DateTime(2026, 9, 6, 1, 0, 0));
        end.Offset.Should().Be(TimeSpan.FromHours(-3));
    }

    [Fact]
    public void IsOpenAt_Instant_WithoutZone_ReadsItInTheServersLocalTime()
    {
        // Each instant is carried at an offset 12 hours from the server's, whatever zone this machine
        // is in, so its own clock (instant.DateTime) reads 22:00 / 15:00 where the server's
        // (instant.LocalDateTime) reads 10:00 / 03:00, and the two readings give opposite answers.
        DateTimeOffset AwayFromServer(int hour)
        {
            var local = new DateTimeOffset(new DateTime(2026, 8, 20, hour, 0, 0, DateTimeKind.Local));
            var away = local.Offset >= TimeSpan.Zero ? local.Offset - TimeSpan.FromHours(12) : local.Offset + TimeSpan.FromHours(12);
            return local.ToOffset(away);
        }

        NineToFive.IsOpenAt(AwayFromServer(10)).Should().BeTrue("it is 10:00 on the server");
        NineToFive.IsOpenAt(AwayFromServer(3)).Should().BeFalse("it is 03:00 on the server");
    }

    [Fact]
    public void StartOf_WithoutZone_IsNull()
    {
        var day = NineToFive.OpeningHoursOn(new DateOnly(2026, 12, 14));

        day.StartOf(day.Ranges[0]).Should().BeNull();
        day.EndOf(day.Ranges[0]).Should().BeNull();
    }
}
