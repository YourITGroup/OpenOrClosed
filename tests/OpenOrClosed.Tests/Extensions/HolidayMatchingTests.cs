using OpenOrClosed.Core.Extensions;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Tests.Extensions;

/// <summary>
/// The one rule that decides which holiday applies on a date (#91): the editor's own holidays,
/// fixed or resolved, beat the region's; within each group the earliest occurrence start wins,
/// then rank (list order for own holidays, the region's order for region ones).
/// </summary>
public class HolidayMatchingTests
{
    private static HoursRange Range(int startHour, int endHour) =>
        new() { Start = TimeSpan.FromHours(startHour), End = TimeSpan.FromHours(endHour) };

    private static readonly WeeklyHoursDay[] NineToFive =
    [
        .. Enum.GetValues<DayOfWeek>().Select(day => new WeeklyHoursDay { Day = day, Ranges = [Range(9, 17)] }),
    ];

    private static DateOnly D(string value) => DateOnly.Parse(value);

    private static ResolvedHoliday Region(string name, string start, string end, string id, int rank = 0,
        HolidayHoursMode mode = HolidayHoursMode.Closed) =>
        new() { Name = name, Start = D(start), End = D(end), Source = HolidaySource.Region, Id = id, Rank = rank, HoursMode = mode };

    private static ResolvedHoliday OwnResolved(string name, string start, string end, int rank,
        HolidayHoursMode mode = HolidayHoursMode.Closed) =>
        new() { Name = name, Start = D(start), End = D(end), Source = HolidaySource.Own, Rank = rank, HoursMode = mode };

    private static Holiday Fixed(string name, string start, string end, bool repeat = false,
        HolidayHoursMode mode = HolidayHoursMode.Closed, int daysBefore = 0, int daysAfter = 0, params HoursRange[] hours) =>
        new()
        {
            Name = name, Start = D(start), End = D(end), RepeatYearly = repeat, HoursMode = mode,
            Hours = hours, DaysBefore = daysBefore, DaysAfter = daysAfter,
        };

    [Fact]
    public void OwnHoliday_BeatsRegionHoliday_OnTheSameDate()
    {
        var schedule = new HolidaySchedule
        {
            Holidays = [Fixed("Open late", "2026-12-25", "2026-12-25", mode: HolidayHoursMode.Custom, hours: Range(18, 22))],
            Resolved = [Region("Christmas Day", "2026-12-25", "2026-12-25", "christmas-day")],
        };

        var result = NineToFive.OpeningHoursOn(D("2026-12-25"), schedule);

        result.Holiday!.Name.Should().Be("Open late");
        result.HolidaySource.Should().Be(HolidaySource.Own);
        result.RegionHolidayId.Should().BeNull();
        result.Ranges.Should().ContainSingle().Which.Start.Should().Be(TimeSpan.FromHours(18));
    }

    [Fact]
    public void RegionHoliday_Matches_AsANewNonRepeatingHolidayWithItsId()
    {
        var schedule = new HolidaySchedule
        {
            Resolved = [Region("Boxing Day", "2026-12-28", "2026-12-28", "boxing-day-substitute", mode: HolidayHoursMode.Default)],
        };

        var result = NineToFive.OpeningHoursOn(D("2026-12-28"), schedule);

        result.IsOpen.Should().BeFalse("an empty default track means a Default holiday is closed");
        result.Holiday!.Name.Should().Be("Boxing Day");
        result.Holiday.RepeatYearly.Should().BeFalse();
        result.Holiday.Start.Should().Be(D("2026-12-28"));
        result.Holiday.End.Should().Be(D("2026-12-28"));
        result.Holiday.HoursMode.Should().Be(HolidayHoursMode.Default);
        result.HolidaySource.Should().Be(HolidaySource.Region);
        result.RegionHolidayId.Should().Be("boxing-day-substitute");
    }

    [Fact]
    public void RegionHoliday_UsesTheDefaultTrack_WhenItHasOne()
    {
        var schedule = new HolidaySchedule
        {
            DefaultHours = [Range(10, 14)],
            Resolved = [Region("Anzac Day", "2027-04-25", "2027-04-25", "anzac-day", mode: HolidayHoursMode.Default)],
        };

        NineToFive.OpeningHoursOn(D("2027-04-25"), schedule)
            .Ranges.Should().ContainSingle().Which.Start.Should().Be(TimeSpan.FromHours(10));
    }

    [Fact]
    public void RegionHolidays_TieOnStart_BreaksOnRank()
    {
        var schedule = new HolidaySchedule
        {
            Resolved =
            [
                Region("Second", "2026-10-01", "2026-10-01", "b", rank: 5),
                Region("First", "2026-10-01", "2026-10-01", "a", rank: 2),
            ],
        };

        NineToFive.OpeningHoursOn(D("2026-10-01"), schedule).RegionHolidayId.Should().Be("a");
    }

    [Fact]
    public void RegionHolidays_EarlierStartBeatsLowerRank()
    {
        var schedule = new HolidaySchedule
        {
            Resolved =
            [
                Region("Short", "2026-12-24", "2026-12-24", "short", rank: 0),
                Region("Long", "2026-12-20", "2026-12-30", "long", rank: 9),
            ],
        };

        NineToFive.OpeningHoursOn(D("2026-12-24"), schedule).RegionHolidayId.Should().Be("long");
    }

    [Fact]
    public void OwnResolved_AndOwnFixed_CompareByStartThenListOrder()
    {
        // List order: [0] fixed 12-20..12-31, [1] a rule holiday resolved to 12-20..12-24.
        var tie = new HolidaySchedule
        {
            Holidays = [Fixed("Fixed", "2026-12-20", "2026-12-31"), new Holiday { Name = "Rule", Rule = "12-20 P5D" }],
            Resolved = [OwnResolved("Rule", "2026-12-20", "2026-12-24", rank: 1)],
        };
        NineToFive.OpeningHoursOn(D("2026-12-22"), tie).Holiday!.Name.Should().Be("Fixed");

        // The rule holiday's occurrence starts earlier, so it wins despite its later list position.
        var earlier = new HolidaySchedule
        {
            Holidays = [Fixed("Fixed", "2026-12-20", "2026-12-31"), new Holiday { Name = "Rule", Rule = "12-18 P7D" }],
            Resolved = [OwnResolved("Rule", "2026-12-18", "2026-12-24", rank: 1)],
        };
        var result = NineToFive.OpeningHoursOn(D("2026-12-22"), earlier);
        result.Holiday!.Name.Should().Be("Rule");
        result.HolidaySource.Should().Be(HolidaySource.Own);
    }

    [Fact]
    public void FixedHoliday_WidenedAcrossNewYear_MatchesInJanuary()
    {
        var schedule = new HolidaySchedule
        {
            Holidays = [Fixed("Christmas break", "2020-12-25", "2020-12-25", repeat: true, daysAfter: 10)],
        };

        var hit = NineToFive.OpeningHoursOn(D("2027-01-04"), schedule);
        hit.Holiday!.Name.Should().Be("Christmas break");
        NineToFive.OpeningHoursOn(D("2027-01-05"), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void FixedHoliday_WidenedBefore_MatchesTheDayBefore()
    {
        var schedule = new HolidaySchedule { Holidays = [Fixed("Stocktake", "2027-02-03", "2027-02-05", daysBefore: 2)] };

        NineToFive.OpeningHoursOn(D("2027-02-01"), schedule).Holiday.Should().NotBeNull();
        NineToFive.OpeningHoursOn(D("2027-01-31"), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void FixedHoliday_WithRuleSet_IsIgnoredByTheFixedPath()
    {
        var schedule = new HolidaySchedule
        {
            Holidays = [new Holiday { Name = "Christmas", Start = D("2026-12-25"), End = D("2026-12-25"), Rule = "12-25" }],
        };

        NineToFive.OpeningHoursOn(D("2026-12-25"), schedule).Holiday.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void BlankRule_CountsAsFixed_AndMatchesOnItsDates(string rule)
    {
        var holiday = new Holiday { Name = "Christmas", Start = D("2026-12-25"), End = D("2026-12-25"), Rule = rule };

        HolidayMatching.IsFixed(holiday).Should().BeTrue();
        NineToFive.OpeningHoursOn(D("2026-12-25"), new HolidaySchedule { Holidays = [holiday] })
            .Holiday!.Name.Should().Be("Christmas");
    }

    [Theory]
    [InlineData("CN", null)]
    [InlineData("CN", " ")]
    [InlineData(null, "spring-festival")]
    [InlineData("", "spring-festival")]
    public void IncompleteRegionHoliday_CountsAsFixed(string? region, string? id)
    {
        var holiday = new Holiday
        {
            Name = "Stocktake", Start = D("2026-12-25"), End = D("2026-12-25"),
            RegionHoliday = new RegionHolidayReference { Region = region!, Id = id! },
        };

        HolidayMatching.IsFixed(holiday).Should().BeTrue();
    }

    [Fact]
    public void FixedHoliday_WithRegionHolidaySet_IsIgnoredByTheFixedPath()
    {
        var schedule = new HolidaySchedule
        {
            Holidays =
            [
                new Holiday
                {
                    Name = "Chinese New Year", Start = D("2026-12-25"), End = D("2026-12-25"),
                    RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "spring-festival" },
                },
            ],
        };

        NineToFive.OpeningHoursOn(D("2026-12-25"), schedule).Holiday.Should().BeNull();
    }

    [Fact]
    public void ResolvedFixedEntries_AreNotCountedTwice()
    {
        var stocktake = Fixed("Stocktake", "2027-02-03", "2027-02-05");
        var schedule = new HolidaySchedule
        {
            Holidays = [stocktake],
            Resolved =
            [
                new ResolvedHoliday
                {
                    Name = "Stocktake copy", Start = D("2027-02-03"), End = D("2027-02-05"),
                    Source = HolidaySource.Own, Rank = 0, IsFixed = true,
                },
            ],
        };

        NineToFive.OpeningHoursOn(D("2027-02-04"), schedule).Holiday.Should().BeSameAs(stocktake);
    }

    [Fact]
    public void FixedOccurrences_RepeatsYearly_AndWidens()
    {
        var schedule = new HolidaySchedule
        {
            Holidays =
            [
                new Holiday { Name = "Ignored rule", Start = D("2026-01-01"), End = D("2026-01-01"), Rule = "01-01" },
                Fixed("Anzac eve", "2020-04-25", "2020-04-25", repeat: true, daysBefore: 1),
            ],
        };

        var occurrences = HolidayMatching.FixedOccurrences(schedule, D("2026-01-01"), D("2027-12-31")).ToList();

        occurrences.Select(o => (o.Start, o.End)).Should().Equal(
            (D("2026-04-24"), D("2026-04-25")),
            (D("2027-04-24"), D("2027-04-25")));
        occurrences.Should().AllSatisfy(o =>
        {
            o.Rank.Should().Be(1);
            o.IsFixed.Should().BeTrue();
            o.Source.Should().Be(HolidaySource.Own);
            o.Id.Should().BeNull();
            o.Name.Should().Be("Anzac eve");
        });
    }

    [Fact]
    public void FixedOccurrences_IncludesOneThatStartedBeforeTheWindow()
    {
        var schedule = new HolidaySchedule { Holidays = [Fixed("Shutdown", "2026-12-27", "2027-01-02", repeat: true)] };

        HolidayMatching.FixedOccurrences(schedule, D("2027-01-01"), D("2027-01-01"))
            .Select(o => o.Start).Should().Equal(D("2026-12-27"));
    }

    [Fact]
    public void FixedOccurrences_NonRepeatingOutsideTheWindow_IsLeftOut()
    {
        var schedule = new HolidaySchedule { Holidays = [Fixed("Old", "2020-02-03", "2020-02-05")] };

        HolidayMatching.FixedOccurrences(schedule, D("2026-01-01"), D("2027-12-31")).Should().BeEmpty();
    }
}
