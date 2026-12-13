using System.Text.Json;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.TimeZones;
using OpenOrClosed.Tests.TestDoubles;
using Umbraco.Cms.Core.Models.PublishedContent;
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
