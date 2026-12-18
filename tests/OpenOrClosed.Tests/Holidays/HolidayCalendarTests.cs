using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>The holiday calendar against the real bundled HolidayRules.Data rules (#91).</summary>
public class HolidayCalendarTests(CalendarFixture fixture) : IClassFixture<CalendarFixture>
{
    private static readonly string[] English = ["en"];

    private HolidayCalendar Calendar => fixture.Calendar.Calendar;

    private static DateOnly D(string value) => DateOnly.Parse(value);

    private IReadOnlyList<ResolvedHoliday> Resolve(HolidaySchedule schedule, string from, string to, IReadOnlyList<string>? languages = null) =>
        Calendar.Resolve(schedule, D(from), D(to), languages ?? English);

    private static HolidaySchedule Victoria(params RegionHolidayOverride[] overrides) =>
        new() { Region = "AU/VIC", RegionHolidays = overrides };

    [Fact]
    public void Region_PublicHolidaysOn_OtherTypesOff()
    {
        var resolved = Resolve(Victoria(), "2026-12-18", "2026-12-31");

        resolved.Select(r => r.Id).Should().Equal("christmas-day", "boxing-day", "boxing-day-substitute");
        resolved.Should().AllSatisfy(r =>
        {
            r.Source.Should().Be(HolidaySource.Region);
            r.HoursMode.Should().Be(HolidayHoursMode.Default);
            r.IsFixed.Should().BeFalse();
        });
        resolved.Single(r => r.Id == "boxing-day-substitute").Start.Should().Be(D("2026-12-28"));
    }

    [Fact]
    public void Override_SwitchesOff_EnablesAType_RenamesAndWidens()
    {
        var schedule = Victoria(
            new RegionHolidayOverride { Id = "boxing-day", Enabled = false },
            new RegionHolidayOverride { Id = "term-4-holidays", Enabled = true },
            new RegionHolidayOverride
            {
                Id = "christmas-day", DaysBefore = 1, DaysAfter = 2, Name = "Xmas shutdown", HoursMode = HolidayHoursMode.Closed,
            });

        var resolved = Resolve(schedule, "2026-12-18", "2026-12-31");

        var christmas = resolved.Single(r => r.Id == "christmas-day");
        (christmas.Start, christmas.End).Should().Be((D("2026-12-24"), D("2026-12-27")));
        christmas.Name.Should().Be("Xmas shutdown");
        christmas.HoursMode.Should().Be(HolidayHoursMode.Closed);

        resolved.Should().NotContain(r => r.Id == "boxing-day");
        resolved.Should().Contain(r => r.Id == "boxing-day-substitute");
        var term = resolved.Single(r => r.Id == "term-4-holidays");
        (term.Start, term.End).Should().Be((D("2026-12-19"), D("2026-12-30")));
    }

    [Fact]
    public void Override_BlankName_KeepsTheRegistryName_AndLastOverrideWins()
    {
        var schedule = Victoria(
            new RegionHolidayOverride { Id = "christmas-day", Name = "Ignored", HoursMode = HolidayHoursMode.Closed },
            new RegionHolidayOverride { Id = "christmas-day", Name = " " });

        var christmas = Resolve(schedule, "2026-12-25", "2026-12-25").Single(r => r.Id == "christmas-day");

        christmas.Name.Should().Be("Christmas Day");
        christmas.HoursMode.Should().Be(HolidayHoursMode.Default);
    }

    [Fact]
    public void Override_ForARemovedId_IsKeptAndIgnored()
    {
        var plain = Resolve(Victoria(), "2026-12-18", "2026-12-31");
        var withOrphan = Resolve(Victoria(new RegionHolidayOverride { Id = "no-such-day", Enabled = false }), "2026-12-18", "2026-12-31");

        withOrphan.Select(r => (r.Id, r.Start)).Should().Equal(plain.Select(r => (r.Id, r.Start)));
    }

    [Fact]
    public void UnknownOrLowerCaseRegion()
    {
        Resolve(new HolidaySchedule { Region = "XX/YY" }, "2026-01-01", "2026-12-31").Should().BeEmpty();

        Resolve(new HolidaySchedule { Region = "au/vic" }, "2026-12-18", "2026-12-31").Select(r => r.Id)
            .Should().Equal(Resolve(Victoria(), "2026-12-18", "2026-12-31").Select(r => r.Id));
    }

    [Fact]
    public void NoRegion_OnlyOwnHolidays()
    {
        var schedule = new HolidaySchedule
        {
            Holidays = [new Holiday { Name = "Stocktake", Start = D("2027-02-03"), End = D("2027-02-05") }],
        };

        var resolved = Resolve(schedule, "2027-01-01", "2027-12-31");

        resolved.Should().ContainSingle().Which.Should().Match<ResolvedHoliday>(r =>
            r.Name == "Stocktake" && r.IsFixed && r.Source == HolidaySource.Own && r.Id == null);
    }

    [Fact]
    public void OwnRuleHoliday_EasterLongWeekend()
    {
        var schedule = new HolidaySchedule
        {
            Holidays = [new Holiday { Name = "Easter long weekend", Rule = "easter -2 P4D", HoursMode = HolidayHoursMode.Closed }],
        };

        var easter = Resolve(schedule, "2027-01-01", "2027-12-31").Should().ContainSingle().Subject;

        (easter.Start, easter.End).Should().Be((D("2027-03-26"), D("2027-03-29")));
        easter.Name.Should().Be("Easter long weekend");
        easter.Source.Should().Be(HolidaySource.Own);
        easter.Id.Should().BeNull();
        easter.HoursMode.Should().Be(HolidayHoursMode.Closed);
        easter.IsFixed.Should().BeFalse();
    }

    [Fact]
    public void OwnRuleHoliday_Widens_AndEveryNWeeksRepeats()
    {
        var schedule = new HolidaySchedule
        {
            Holidays = [new Holiday { Name = "Fortnightly", Rule = "every 2 weeks since 2027-01-07", DaysAfter = 1 }],
        };

        Resolve(schedule, "2027-01-01", "2027-02-10").Select(r => (r.Start, r.End)).Should().Equal(
            (D("2027-01-07"), D("2027-01-08")),
            (D("2027-01-21"), D("2027-01-22")),
            (D("2027-02-04"), D("2027-02-05")));
    }

    [Fact]
    public void BlankRule_IsTreatedAsAFixedHoliday_NotEvaluated()
    {
        var schedule = new HolidaySchedule
        {
            Holidays =
            [
                new Holiday { Name = "Stocktake", Start = D("2027-02-03"), End = D("2027-02-05"), Rule = " " },
                new Holiday
                {
                    Name = "Audit", Start = D("2027-03-03"), End = D("2027-03-03"),
                    RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "" },
                },
            ],
        };

        var resolved = Resolve(schedule, "2027-01-01", "2027-12-31");

        resolved.Select(r => r.Name).Should().Equal("Stocktake", "Audit");
        resolved.Should().OnlyContain(r => r.IsFixed);
    }

    [Fact]
    public void OwnRuleHoliday_InvalidRule_NoDates_NoThrow()
    {
        var schedule = new HolidaySchedule
        {
            Holidays =
            [
                new Holiday { Name = "Broken", Rule = "nonsense rule" },
                new Holiday { Name = "Stocktake", Start = D("2027-02-03"), End = D("2027-02-05") },
            ],
        };

        Resolve(schedule, "2027-01-01", "2027-12-31").Select(r => r.Name).Should().Equal("Stocktake");
    }

    [Fact]
    public void OwnRegionHoliday_FromAnotherCountry()
    {
        var schedule = new HolidaySchedule
        {
            Region = "AU/VIC",
            Holidays =
            [
                new Holiday
                {
                    Name = "Chinese New Year",
                    RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "spring-festival" },
                    HoursMode = HolidayHoursMode.Closed,
                },
            ],
        };

        var own = Resolve(schedule, "2027-02-01", "2027-02-28").Where(r => r.Source == HolidaySource.Own).ToList();

        own.Select(r => r.Start).Should().Equal(D("2027-02-06"), D("2027-02-07"), D("2027-02-08"));
        own.Should().AllSatisfy(r =>
        {
            r.Name.Should().Be("Chinese New Year");
            r.Id.Should().Be("spring-festival");
            r.HoursMode.Should().Be(HolidayHoursMode.Closed);
            r.Rank.Should().Be(0);
        });
    }

    [Fact]
    public void OwnRegionHoliday_IgnoresTheTypeDefaultAndTheValuesOverrides()
    {
        // mother-s-day is an observance (off by default for the value's own region), and the value
        // switches it off; picked explicitly from AU's list it still applies.
        var schedule = new HolidaySchedule
        {
            Region = "AU",
            RegionHolidays = [new RegionHolidayOverride { Id = "mother-s-day", Enabled = false }],
            Holidays =
            [
                new Holiday { Name = "Mother's Day", RegionHoliday = new RegionHolidayReference { Region = "AU", Id = "mother-s-day" } },
            ],
        };

        Resolve(schedule, "2027-05-01", "2027-05-31").Should().ContainSingle(r => r.Id == "mother-s-day")
            .Which.Source.Should().Be(HolidaySource.Own);
    }

    [Fact]
    public void OwnRegionHoliday_MissingIdOrRegion_NoDates_KeepsOthers()
    {
        var schedule = new HolidaySchedule
        {
            Holidays =
            [
                new Holiday { Name = "Gone", RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "gone" } },
                new Holiday { Name = "Nowhere", RegionHoliday = new RegionHolidayReference { Region = "XX", Id = "a" } },
                new Holiday { Name = "Stocktake", Start = D("2027-02-03"), End = D("2027-02-05") },
            ],
        };

        Resolve(schedule, "2027-01-01", "2027-12-31").Select(r => r.Name).Should().Equal("Stocktake");
    }

    [Fact]
    public void Ordering_ByStart_OwnBeforeRegion_ThenRank()
    {
        var schedule = new HolidaySchedule
        {
            Region = "AU/VIC",
            Holidays =
            [
                new Holiday { Name = "Late own", Start = D("2026-12-25"), End = D("2026-12-25") },
                new Holiday { Name = "Early own", Start = D("2026-12-25"), End = D("2026-12-25") },
            ],
        };

        Resolve(schedule, "2026-12-25", "2026-12-26").Select(r => r.Name)
            .Should().Equal("Late own", "Early own", "Christmas Day", "Boxing Day");
    }

    [Fact]
    public void WideningAcrossYearEnd_IsFoundFromJanuary()
    {
        var schedule = Victoria(new RegionHolidayOverride { Id = "christmas-day", DaysAfter = 10 });

        var christmas = Resolve(schedule, "2027-01-03", "2027-01-03").Should().ContainSingle().Subject;

        christmas.Id.Should().Be("christmas-day");
        (christmas.Start, christmas.End).Should().Be((D("2026-12-25"), D("2027-01-04")));
    }

    [Fact]
    public void WideningBeforeNewYear_IsFoundFromDecember()
    {
        var schedule = Victoria(new RegionHolidayOverride { Id = "new-year-s-day", DaysBefore = 3 });

        Resolve(schedule, "2026-12-30", "2026-12-30").Should().ContainSingle(r => r.Id == "new-year-s-day")
            .Which.Start.Should().Be(D("2026-12-29"));
    }

    [Fact]
    public void Names_FollowTheLanguageList_ThenCountryLanguage()
    {
        var china = new HolidaySchedule { Region = "CN" };

        Resolve(china, "2027-02-06", "2027-02-06", ["en"]).Single(r => r.Id == "spring-festival").Name.Should().Be("Spring Festival");
        Resolve(china, "2027-02-06", "2027-02-06", []).Single(r => r.Id == "spring-festival").Name
            .Should().NotBe("Spring Festival").And.NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Resolve_RecordsValueAndReferencedRegions()
    {
        var calendar = fixture.NewCalendar();
        var schedule = new HolidaySchedule
        {
            Region = "au/vic",
            Holidays = [new Holiday { Name = "CNY", RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "spring-festival" } }],
        };

        calendar.Calendar.Resolve(schedule, D("2027-01-01"), D("2027-01-31"), English);

        calendar.Tracker.Regions.Should().BeEquivalentTo(["AU/VIC", "CN"]);
    }

    [Fact]
    public void Cache_SecondCallDoesNotReEvaluate()
    {
        var calendar = fixture.NewCalendar();

        calendar.Calendar.RegionHolidays("CN", D("2027-02-01"), D("2027-02-28"), English);
        var calls = calendar.Source.EngineCalls;
        calls.Should().BeGreaterThan(0);

        calendar.Calendar.RegionHolidays("CN", D("2027-02-01"), D("2027-02-28"), English);
        calendar.Source.EngineCalls.Should().Be(calls);
    }

    [Fact]
    public void RegionHolidays_AllTypes_Unwidened_WithLowerCaseType()
    {
        var list = Calendar.RegionHolidays("AU/VIC", D("2026-12-18"), D("2026-12-31"), English);

        list.Should().Contain(new RegionHolidayOccurrence("term-4-holidays", "Term 4 holidays", D("2026-12-19"), D("2026-12-30"), "school", false));
        list.Should().Contain(new RegionHolidayOccurrence("boxing-day-substitute", "Boxing Day", D("2026-12-28"), D("2026-12-28"), "public", true));
        Calendar.RegionHolidays("XX", D("2026-01-01"), D("2026-12-31"), English).Should().BeEmpty();
    }

    [Fact]
    public void Regions_IsATree()
    {
        var australia = Calendar.Regions(English).Single(r => r.Path == "AU");

        australia.Name.Should().Be("Australia");
        var victoria = australia.Children.Single(r => r.Path == "AU/VIC");
        victoria.Code.Should().Be("VIC");
        victoria.Name.Should().Be("Victoria");
        victoria.Children.Should().BeEmpty();
        Calendar.HasRegion("au/vic").Should().BeTrue();
        Calendar.HasRegion("XX").Should().BeFalse();
    }
}
