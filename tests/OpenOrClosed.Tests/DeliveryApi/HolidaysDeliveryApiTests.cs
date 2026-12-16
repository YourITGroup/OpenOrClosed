using System.Text.Json;
using NSubstitute;
using OpenOrClosed.Core.Extensions;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.TimeZones;
using OpenOrClosed.Tests.Holidays;
using OpenOrClosed.Tests.TestDoubles;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.PropertyEditors;

using PreValues = OpenOrClosed.Core.Constants.PropertyEditors.PreValues;

namespace OpenOrClosed.Tests.DeliveryApi;

public class HolidaysDeliveryApiTests
{
    private const string StoredValue = """
        {
          "defaultHours": [
            { "start": "10:00", "end": "14:00", "label": null, "byAppointmentOnly": false }
          ],
          "holidays": [
            { "name": "Stocktake 2020", "start": "2020-02-03", "end": "2020-02-05",
              "repeatYearly": false, "hoursMode": "closed", "hours": [] },
            { "name": "Christmas Shutdown", "start": "2020-12-27", "end": "2021-01-02",
              "repeatYearly": true, "hoursMode": "default", "hours": [] },
            { "name": "Stocktake", "start": "2027-02-03", "end": "2027-02-05",
              "repeatYearly": false, "hoursMode": "custom",
              "hours": [ { "start": "09:00", "end": "12:00", "label": null, "byAppointmentOnly": false } ] }
          ]
        }
        """;

    private static readonly HolidaysConverter Converter = new();
    private static readonly DateOnly Today = new(2026, 8, 20);

    private static IPublishedPropertyType PropertyType =>
        PropertyTypeStub.For(HolidaysPropertyEditor.EditorAlias);

    private static object? Intermediate(string? source) =>
        Converter.ConvertSourceToIntermediate(null!, PropertyType, source, false);

    private static HolidaySchedule Project(string? source, bool removeExpired) =>
        HolidaysConverter.Project(
            StoredValueJson.Deserialize<HolidaySchedule>(source ?? string.Empty), removeExpired, Today);

    [Fact]
    public void IsConverter_MatchesOnlyItsOwnEditorAlias()
    {
        Converter.IsConverter(PropertyTypeStub.For(HolidaysPropertyEditor.EditorAlias)).Should().BeTrue();
        Converter.IsConverter(PropertyTypeStub.For(WeeklyHoursPropertyEditor.EditorAlias)).Should().BeFalse();
    }

    [Fact]
    public void ValueTypes_MatchAcrossRazorAndDeliveryApi()
    {
        Converter.GetDeliveryApiPropertyValueType(PropertyType)
            .Should().Be(typeof(HolidaySchedule))
            .And.Be(Converter.GetPropertyValueType(PropertyType));
    }

    [Fact]
    public void CacheLevel_IsNoneBecauseExpiryIsRelativeToToday()
    {
        Converter.GetPropertyCacheLevel(PropertyType).Should().Be(PropertyCacheLevel.None);
        Converter.GetDeliveryApiPropertyCacheLevel(PropertyType).Should().Be(PropertyCacheLevel.None);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ConvertSourceToIntermediate_EmptySourceIsNull(string? source)
    {
        Intermediate(source).Should().BeNull();
    }

    [Fact]
    public void ConvertSourceToIntermediate_DoesNotFilterByDate()
    {
        // The intermediate is cached for the element's lifetime, so anything date-dependent here
        // would freeze at whenever the cache was warmed. This is the bug already fixed once in
        // SpecialHoursConverter.
        var intermediate = (HolidaySchedule)Intermediate(StoredValue)!;

        intermediate.Holidays.Should().HaveCount(3, "expiry belongs in the projection, not here");
    }

    [Fact]
    public void Convert_NeverReturnsNull()
    {
        var value = (HolidaySchedule)Converter.ConvertIntermediateToObject(
            null!, PropertyType, PropertyCacheLevel.None, null, false)!;

        value.Should().NotBeNull();
        value.DefaultHours.Should().BeEmpty();
        value.Holidays.Should().BeEmpty();
    }

    [Fact]
    public void ConvertToDeliveryApi_NeverReturnsNull()
    {
        var value = (HolidaySchedule)Converter.ConvertIntermediateToDeliveryApiObject(
            null!, PropertyType, PropertyCacheLevel.None, null, false, false)!;

        value.DefaultHours.Should().BeEmpty();
        value.Holidays.Should().BeEmpty();
    }

    [Fact]
    public void Project_DropsAPastOneOffHoliday()
    {
        Project(StoredValue, removeExpired: true).Holidays
            .Select(holiday => holiday.Name)
            .Should().NotContain("Stocktake 2020");
    }

    [Fact]
    public void Project_KeepsAPastHolidayThatRepeatsYearly()
    {
        // A repeating holiday never expires - it recurs.
        Project(StoredValue, removeExpired: true).Holidays
            .Select(holiday => holiday.Name)
            .Should().Contain("Christmas Shutdown");
    }

    [Fact]
    public void Project_KeepsAFutureHoliday()
    {
        Project(StoredValue, removeExpired: true).Holidays
            .Select(holiday => holiday.Name)
            .Should().Contain("Stocktake");
    }

    [Fact]
    public void Project_KeepsAHolidayEndingToday()
    {
        const string endsToday = """
            { "defaultHours": [], "holidays": [
                { "name": "Ends today", "start": "2026-08-18", "end": "2026-08-20",
                  "repeatYearly": false, "hoursMode": "closed", "hours": [] } ] }
            """;

        Project(endsToday, removeExpired: true).Holidays.Should().HaveCount(1);
    }

    [Fact]
    public void Project_DropsAHolidayThatEndedYesterday()
    {
        const string endedYesterday = """
            { "defaultHours": [], "holidays": [
                { "name": "Ended yesterday", "start": "2026-08-17", "end": "2026-08-19",
                  "repeatYearly": false, "hoursMode": "closed", "hours": [] } ] }
            """;

        Project(endedYesterday, removeExpired: true).Holidays.Should().BeEmpty();
    }

    [Fact]
    public void Project_KeepsEverythingWhenTheSettingIsOff()
    {
        Project(StoredValue, removeExpired: false).Holidays.Should().HaveCount(3);
    }

    [Fact]
    public void Project_KeepsDefaultHoursRegardlessOfExpiry()
    {
        Project(StoredValue, removeExpired: true).DefaultHours.Should().HaveCount(1);
    }

    [Fact]
    public void Project_PreservesEveryFieldOfAHoliday()
    {
        var holiday = Project(StoredValue, removeExpired: false).Holidays
            .Single(entry => entry.Name == "Stocktake");

        holiday.Start.Should().Be(new DateOnly(2027, 2, 3));
        holiday.End.Should().Be(new DateOnly(2027, 2, 5));
        holiday.RepeatYearly.Should().BeFalse();
        holiday.HoursMode.Should().Be(HolidayHoursMode.Custom);
        holiday.Hours.Should().HaveCount(1);
        holiday.Hours[0].Start.Should().Be(TimeSpan.FromHours(9));
    }

    [Fact]
    public void Project_SortsRangesByStart()
    {
        const string unsorted = """
            { "defaultHours": [
                { "start": "13:00", "end": "17:00" }, { "start": "09:00", "end": "12:00" } ],
              "holidays": [] }
            """;

        Project(unsorted, removeExpired: true).DefaultHours
            .Select(range => range.Start)
            .Should().BeInAscendingOrder();
    }

    [Fact]
    public void Project_DoesNotMutateTheSharedIntermediate()
    {
        // The intermediate is cached for the element's lifetime, so projecting twice from the
        // same instance must give the same answer.
        var stored = StoredValueJson.Deserialize<HolidaySchedule>(StoredValue);

        var first = HolidaysConverter.Project(stored, removeExpired: true, Today).Holidays.Count;
        var second = HolidaysConverter.Project(stored, removeExpired: true, Today).Holidays.Count;

        second.Should().Be(first);
        stored!.Holidays.Should().HaveCount(3, "the stored value itself must be untouched");
    }

    [Fact]
    public void Project_ReturnsFreshInstancesNotTheStoredOnes()
    {
        var stored = StoredValueJson.Deserialize<HolidaySchedule>(StoredValue);

        var projected = HolidaysConverter.Project(stored, removeExpired: false, Today);

        projected.Should().NotBeSameAs(stored);
        projected.Holidays[0].Should().NotBeSameAs(stored!.Holidays[0]);
    }

    [Fact]
    public void Project_MalformedStoredValueBecomesAnEmptySchedule()
    {
        Project("{ not json", removeExpired: true).Holidays.Should().BeEmpty();
    }

    [Fact]
    public void Project_SortsHolidaysByStartThenName()
    {
        // Stored out of order, and with two sharing a start so the name tiebreak is exercised.
        const string unsorted = """
            { "defaultHours": [], "holidays": [
                { "name": "Later", "start": "2027-03-01", "end": "2027-03-01",
                  "repeatYearly": false, "hoursMode": "closed", "hours": [] },
                { "name": "Beta", "start": "2027-01-01", "end": "2027-01-01",
                  "repeatYearly": false, "hoursMode": "closed", "hours": [] },
                { "name": "Alpha", "start": "2027-01-01", "end": "2027-01-01",
                  "repeatYearly": false, "hoursMode": "closed", "hours": [] } ] }
            """;

        Project(unsorted, removeExpired: true).Holidays
            .Select(holiday => holiday.Name)
            .Should().Equal("Alpha", "Beta", "Later");
    }

    [Fact]
    public void Project_SortOrderMatchesWhatTheEditorDisplays()
    {
        // The client's sortHolidays orders by start then name; a consumer reading the converted
        // value should see the same order the editor showed.
        Project(StoredValue, removeExpired: false).Holidays
            .Select(holiday => holiday.Start)
            .Should().BeInAscendingOrder();
    }

    private static IPublishedPropertyType ZonedPropertyType(string zone) =>
        PropertyTypeStub.For(
            HolidaysPropertyEditor.EditorAlias,
            new Dictionary<string, object> { [PreValues.TimeZone] = zone });

    private static HolidaySchedule DeliveryApiValueFor(IPublishedPropertyType propertyType)
    {
        var owner = PublishedElementStub.For();

        return (HolidaySchedule)Converter.ConvertIntermediateToDeliveryApiObject(
            owner, propertyType, PropertyCacheLevel.None,
            Converter.ConvertSourceToIntermediate(owner, propertyType, StoredValue, false), false, false)!;
    }

    [Fact]
    public void WithZone_ScheduleCarriesIt()
    {
        var propertyType = ZonedPropertyType("Australia/Sydney");
        var owner = PublishedElementStub.For();

        var razor = (HolidaySchedule)Converter.ConvertIntermediateToObject(
            owner, propertyType, PropertyCacheLevel.None,
            Converter.ConvertSourceToIntermediate(owner, propertyType, StoredValue, false), false)!;

        razor.TimeZone.Should().Be("Australia/Sydney");
        DeliveryApiValueFor(propertyType).TimeZone.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void WithZone_EmptyValueStillCarriesIt()
    {
        HolidaysConverter.Project(null, removeExpired: true, Today, "Australia/Sydney")
            .TimeZone.Should().Be("Australia/Sydney");
    }

    [Fact]
    public void WithZone_RemoveExpired_UsesZonesToday()
    {
        const string endsOn13th = """
            { "defaultHours": [], "holidays": [
                { "name": "Ends 13th", "start": "2026-12-12", "end": "2026-12-13",
                  "repeatYearly": false, "hoursMode": "closed", "hours": [] } ] }
            """;
        var stored = StoredValueJson.Deserialize<HolidaySchedule>(endsOn13th);
        var utcNow = new DateTimeOffset(2026, 12, 13, 21, 30, 0, TimeSpan.Zero);

        // 21:30 UTC on the 13th is already the 14th in Sydney, but still the 13th in UTC.
        var sydneyToday = DateOnly.FromDateTime(HoursDate.TodayIn(HoursTimeZone.Find("Australia/Sydney"), utcNow));

        sydneyToday.Should().Be(new DateOnly(2026, 12, 14));
        HolidaysConverter.Project(stored, removeExpired: true, sydneyToday, "Australia/Sydney")
            .Holidays.Should().BeEmpty();
        HolidaysConverter.Project(stored, removeExpired: true, new DateOnly(2026, 12, 13))
            .Holidays.Should().HaveCount(1);
    }

    [Fact]
    public void WithoutZone_TimeZoneIsNull()
    {
        DeliveryApiValueFor(PropertyType).TimeZone.Should().BeNull();
    }

    [Fact]
    public void WithoutZone_JsonHasNoTimeZoneKey()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        JsonSerializer.Serialize(DeliveryApiValueFor(PropertyType), options).Should().NotContain("\"timeZone\"");
    }

    [Fact]
    public void WithZone_JsonHasTheTimeZoneKey()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        JsonSerializer.Serialize(DeliveryApiValueFor(ZonedPropertyType("Australia/Sydney")), options)
            .Should().Contain("\"timeZone\":\"Australia/Sydney\"");
    }
}

/// <summary>Region and rule holidays resolved by the converter, against the bundled rules (#91).</summary>
public class HolidaysDeliveryApiRegionTests(CalendarFixture fixture) : IClassFixture<CalendarFixture>
{
    private const string Melbourne = "Australia/Melbourne";
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly string[] English = ["en"];

    private static DateOnly D(string value) => DateOnly.Parse(value);

    private HolidaySchedule Project(HolidaySchedule stored, bool removeExpired = true) =>
        HolidaysConverter.Project(stored, removeExpired, Today, Melbourne, fixture.Calendar.Calendar, English);

    private static IReadOnlyList<WeeklyHoursDay> NineToFive =>
    [
        .. Enum.GetValues<DayOfWeek>().Select(day => new WeeklyHoursDay
        {
            Day = day,
            TimeZone = Melbourne,
            Ranges = [new HoursRange { Start = TimeSpan.FromHours(9), End = TimeSpan.FromHours(17) }],
        }),
    ];

    private HolidaySchedule ProjectWithDefault(HolidaySchedule? stored, string? defaultRegion) =>
        HolidaysConverter.Project(stored, true, Today, Melbourne, fixture.Calendar.Calendar, English, defaultRegion: defaultRegion);

    [Fact]
    public void Project_UsesTheDefaultRegion_WhenTheValueHasNone()
    {
        var projected = ProjectWithDefault(new HolidaySchedule(), "AU/VIC");

        projected.Region.Should().Be("AU/VIC");
        projected.Upcoming.Should().Contain(u => u.Id == "christmas-day" && u.Start == D("2026-12-25"));
    }

    [Fact]
    public void Project_EmptyRegion_MeansNone_EvenWithADefault()
    {
        var projected = ProjectWithDefault(new HolidaySchedule { Region = "" }, "AU/VIC");

        projected.Region.Should().BeEmpty();
        projected.Upcoming.Should().NotContain(u => u.Source == HolidaySource.Region);
    }

    [Fact]
    public void Project_NullValue_WithDefaultRegion_GetsTheRegionsHolidays()
    {
        var projected = ProjectWithDefault(null, "AU/VIC");

        projected.Region.Should().Be("AU/VIC");
        projected.Upcoming.Should().Contain(u => u.Id == "christmas-day");
    }

    [Fact]
    public void Project_BlankDefaultRegion_IsIgnored()
    {
        ProjectWithDefault(new HolidaySchedule(), "  ").Region.Should().BeNull();
    }

    [Fact]
    public void ConvertIntermediate_ReadsDefaultRegionFromTheDataType()
    {
        var converter = new HolidaysConverter(null, fixture.Calendar.Calendar);
        var propertyType = PropertyTypeStub.For(
            HolidaysPropertyEditor.EditorAlias,
            new Dictionary<string, object> { [PreValues.DefaultRegion] = "AU/VIC" });
        var owner = PublishedElementStub.For();

        var value = (HolidaySchedule)converter.ConvertIntermediateToDeliveryApiObject(
            owner, propertyType, PropertyCacheLevel.None,
            converter.ConvertSourceToIntermediate(owner, propertyType, "{\"holidays\":[]}", false), false, false)!;

        value.Region.Should().Be("AU/VIC");
        value.Upcoming.Should().Contain(u => u.Id == "christmas-day");
    }

    [Fact]
    public void Project_ResolvesRegionHolidays_IntoUpcomingAndResolved()
    {
        var projected = Project(new HolidaySchedule { Region = "AU/VIC" });

        projected.Upcoming.Take(3).Select(u => (u.Id, u.Start)).Should().Equal(
            ("christmas-day", D("2026-12-25")),
            ("boxing-day", D("2026-12-26")),
            ("boxing-day-substitute", D("2026-12-28")));
        projected.Upcoming.Should().AllSatisfy(u =>
        {
            u.End.Should().BeOnOrAfter(Today);
            u.Start.Should().BeOnOrBefore(Today.AddDays(365));
        });
        projected.Upcoming.Should().NotContain(u => u.Id == "term-4-holidays");
        projected.Resolved.Should().NotBeEmpty().And.OnlyContain(r => !r.IsFixed);
        projected.Region.Should().Be("AU/VIC");
    }

    [Fact]
    public void IsOpenAt_IsClosedOnTheSubstituteDay_InMelbourne()
    {
        var instant = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.FromHours(11));
        var projected = Project(new HolidaySchedule { Region = "AU/VIC" });

        NineToFive.IsOpenAt(instant, projected).Should().BeFalse();
        var hours = NineToFive.OpeningHoursOn(D("2026-12-28"), projected);
        hours.RegionHolidayId.Should().Be("boxing-day-substitute");
        hours.HolidaySource.Should().Be(HolidaySource.Region);

        var substituteOff = Project(new HolidaySchedule
        {
            Region = "AU/VIC",
            RegionHolidays = [new RegionHolidayOverride { Id = "boxing-day-substitute", Enabled = false }],
        });
        NineToFive.IsOpenAt(instant, substituteOff).Should().BeTrue();
    }

    [Fact]
    public void Project_KeepsRuleAndReferenceHolidays_WhenRemovingExpired()
    {
        var projected = Project(new HolidaySchedule
        {
            Holidays =
            [
                new Holiday { Name = "Easter", Rule = "easter -2 P4D", Start = D("2000-01-01"), End = D("2000-01-01") },
                new Holiday
                {
                    Name = "CNY", Start = D("2000-01-01"), End = D("2000-01-01"),
                    RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "spring-festival" },
                },
                new Holiday { Name = "Gone", Start = D("2000-01-01"), End = D("2000-01-01") },
            ],
        });

        projected.Holidays.Select(h => h.Name).Should().BeEquivalentTo(["Easter", "CNY"]);
        projected.Holidays.Single(h => h.Name == "Easter").Rule.Should().Be("easter -2 P4D");
        projected.Holidays.Single(h => h.Name == "CNY").RegionHoliday!.Id.Should().Be("spring-festival");
        projected.Upcoming.Should().Contain(u => u.Name == "Easter" && u.Start == D("2027-03-26") && u.End == D("2027-03-29"));
        projected.Upcoming.Should().Contain(u => u.Name == "CNY" && u.Start == D("2027-02-06"));
    }

    [Fact]
    public void Project_CopiesTheNewFields()
    {
        var projected = Project(new HolidaySchedule
        {
            Region = "AU/VIC",
            RegionHolidays = [new RegionHolidayOverride { Id = "christmas-day", DaysBefore = 1, Name = "Xmas" }],
            Holidays = [new Holiday { Name = "Shutdown", Start = D("2027-01-04"), End = D("2027-01-04"), DaysBefore = 2, DaysAfter = 3 }],
        });

        projected.RegionHolidays.Should().ContainSingle().Which.Should().Match<RegionHolidayOverride>(o =>
            o.Id == "christmas-day" && o.DaysBefore == 1 && o.Name == "Xmas");
        projected.Holidays.Should().ContainSingle().Which.Should().Match<Holiday>(h => h.DaysBefore == 2 && h.DaysAfter == 3);
        projected.Upcoming.Should().Contain(u => u.Name == "Shutdown" && u.Start == D("2027-01-02") && u.End == D("2027-01-07"));
        projected.Upcoming.Should().Contain(u => u.Name == "Xmas" && u.Start == D("2026-12-24"));
    }

    [Fact]
    public void Project_WithoutCalendar_BehavesAsBefore()
    {
        var stored = new HolidaySchedule
        {
            Region = "AU/VIC",
            Holidays = [new Holiday { Name = "Stocktake", Start = D("2027-02-03"), End = D("2027-02-05") }],
        };

        var projected = HolidaysConverter.Project(stored, removeExpired: true, Today);

        projected.Upcoming.Should().BeEmpty();
        projected.Resolved.Should().BeEmpty();
        projected.Holidays.Should().ContainSingle().Which.Name.Should().Be("Stocktake");
    }

    [Fact]
    public void DeliveryApiJson_HasRegionAndUpcoming_InCamelCase()
    {
        var json = JsonSerializer.Serialize(Project(new HolidaySchedule { Region = "AU/VIC" }));

        json.Should().Contain("\"region\":\"AU/VIC\"")
            .And.Contain("\"upcoming\":[")
            .And.Contain("\"source\":\"region\"")
            .And.Contain("\"id\":\"christmas-day\"");
    }

    [Fact]
    public void ConvertIntermediate_UsesTheRequestCultureThenDefault()
    {
        var variation = Substitute.For<IVariationContextAccessor>();
        variation.VariationContext.Returns(new VariationContext("de-DE"));
        var defaultCulture = Substitute.For<IDefaultCultureAccessor>();
        defaultCulture.DefaultCulture.Returns("en-US");
        var converter = new HolidaysConverter(null, fixture.Calendar.Calendar, variation, defaultCulture);

        var schedule = (HolidaySchedule)converter.ConvertIntermediateToObject(
            PublishedElementStub.For(), PropertyTypeStub.For(HolidaysPropertyEditor.EditorAlias),
            PropertyCacheLevel.None, new HolidaySchedule { Region = "AU/VIC" }, false)!;

        var christmas = fixture.Calendar.Source.Occurrences("AU/VIC", D("2027-12-25"), D("2027-12-25")).Single(o => o.Id == "christmas-day");
        var expected = HolidayNames.Choose(christmas.Names, HolidayNames.Languages("de-DE", "en-US"), christmas.FallbackName);
        schedule.Upcoming.Should().Contain(u => u.Id == "christmas-day")
            .Which.Name.Should().Be(expected);
    }
}
