using System.Text.Json;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using OpenOrClosed.Core.TimeZones;
using OpenOrClosed.Core.ViewModels;
using OpenOrClosed.Tests.TestDoubles;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;

namespace OpenOrClosed.Tests.DeliveryApi;

public class SpecialHoursDeliveryApiTests
{
    private const string RemoveOldDates = Core.Constants.PropertyEditors.PreValues.RemoveOldDates;

    private const string StoredValue = """
        [
          {"date":"2020-01-02","isOpen":false,"openComment":"","closedComment":"New Year",
           "hoursOfBusiness":[]},
          {"date":"2099-12-25","isOpen":true,"openComment":"Short day","closedComment":"",
           "hoursOfBusiness":[{"opensAt":"08:30:00","closesAt":"12:00:00","comment":"","byAppointmentOnly":true}]}
        ]
        """;

    private static readonly SpecialHoursConverter Converter = new();

    private static IPublishedPropertyType PropertyType(object? removeOldDates = null) =>
        PropertyTypeStub.For(
            SpecialHoursPropertyEditor.EditorAlias,
            removeOldDates is null ? null : new Dictionary<string, object> { [RemoveOldDates] = removeOldDates });

    private static object? Intermediate(string? source, IPublishedPropertyType propertyType) =>
        Converter.ConvertSourceToIntermediate(null!, propertyType, source, false);

    private static List<SpecialDaysViewModel> DeliveryApiValue(string? source, object? removeOldDates = null)
    {
        var propertyType = PropertyType(removeOldDates);
        return ((IEnumerable<SpecialDaysViewModel>)Converter.ConvertIntermediateToDeliveryApiObject(
            null!, propertyType, PropertyCacheLevel.Element, Intermediate(source, propertyType), false, false)!).ToList();
    }

    [Fact]
    public void IsConverter_MatchesOnlyItsOwnEditorAlias()
    {
        Converter.IsConverter(PropertyTypeStub.For(SpecialHoursPropertyEditor.EditorAlias)).Should().BeTrue();
        Converter.IsConverter(PropertyTypeStub.For(StandardHoursPropertyEditor.EditorAlias)).Should().BeFalse();
    }

    [Fact]
    public void GetDeliveryApiPropertyValueType_MatchesTheRazorValueType()
    {
        Converter.GetDeliveryApiPropertyValueType(PropertyType())
            .Should().Be(typeof(IEnumerable<SpecialDaysViewModel>))
            .And.Be(Converter.GetPropertyValueType(PropertyType()));
    }

    [Fact]
    public void GetDeliveryApiPropertyCacheLevel_IsNone()
    {
        // "Remove old dates" is relative to today, so a cached value goes stale overnight.
        Converter.GetDeliveryApiPropertyCacheLevel(PropertyType()).Should().Be(PropertyCacheLevel.None);
        Converter.GetPropertyCacheLevel(PropertyType()).Should().Be(PropertyCacheLevel.None);
    }

    [Fact]
    public void ConvertIntermediateToDeliveryApiObject_ReturnsEveryStoredDateWhenNotRemovingOldOnes()
    {
        var days = DeliveryApiValue(StoredValue, removeOldDates: false);

        days.Should().HaveCount(2);
        days[0].Date.Should().Be(new DateTime(2020, 1, 2));
        days[0].ClosedComment.Should().Be("New Year");
        days[1].OpenComment.Should().Be("Short day");
    }

    [Fact]
    public void ConvertIntermediateToDeliveryApiObject_DropsPastDatesWhenRemovingOldOnes()
    {
        var days = DeliveryApiValue(StoredValue, removeOldDates: true);

        days.Should().ContainSingle();
        days[0].Date.Should().Be(new DateTime(2099, 12, 25));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(1)]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("True")]
    public void ConvertIntermediateToDeliveryApiObject_ReadsRemoveOldDatesHoweverItWasStored(object stored)
    {
        // Toggles have been persisted as booleans, as "1" and as "true" across versions - none of
        // them may throw on the way out.
        DeliveryApiValue(StoredValue, stored).Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData("0")]
    [InlineData("")]
    [InlineData(null)]
    public void ConvertIntermediateToDeliveryApiObject_KeepsPastDatesWhenRemoveOldDatesIsNotSet(object? stored)
    {
        DeliveryApiValue(StoredValue, stored).Should().HaveCount(2);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void ConvertIntermediateToDeliveryApiObject_ReadsRemoveOldDatesFromAnUnconvertedJsonValue(string rawJson, bool expectedToFilter)
    {
        // Umbraco deserializes data type configuration with System.Text.Json, so the boxed value
        // reaching us can still be a JsonElement rather than a bool.
        using var document = JsonDocument.Parse(rawJson);

        var days = DeliveryApiValue(StoredValue, document.RootElement.Clone());

        days.Should().HaveCount(expectedToFilter ? 1 : 2);
    }

    [Fact]
    public void ConvertIntermediateToDeliveryApiObject_SetsHasHoursFromTheHoursItActuallyHas()
    {
        var days = DeliveryApiValue(StoredValue, removeOldDates: false);

        days[0].HasHours.Should().BeFalse();
        days[1].HasHours.Should().BeTrue();
    }

    [Fact]
    public void ConvertIntermediateToDeliveryApiObject_PutsEachSetOfHoursOnItsOwnDate()
    {
        var christmas = DeliveryApiValue(StoredValue, removeOldDates: false)[1];

        var hours = christmas.HoursOfBusiness.Should().ContainSingle().Subject;
        hours.OpensAt.Should().Be(new DateTime(2099, 12, 25, 8, 30, 0));
        hours.ClosesAt.Should().Be(new DateTime(2099, 12, 25, 12, 0, 0));
        hours.ByAppointmentOnly.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ConvertIntermediateToDeliveryApiObject_IsEmptyRatherThanNullForNoValue(string? source)
    {
        DeliveryApiValue(source).Should().BeEmpty();
    }

    [Fact]
    public void ConvertIntermediateToDeliveryApiObject_DoesNotMutateTheIntermediate()
    {
        var propertyType = PropertyType(removeOldDates: false);
        var intermediate = (List<SpecialDaysViewModel>)Intermediate(StoredValue, propertyType)!;
        var before = intermediate[1].HoursOfBusiness[0].OpensAt;

        Converter.ConvertIntermediateToDeliveryApiObject(null!, propertyType, PropertyCacheLevel.Element, intermediate, false, false);
        Converter.ConvertIntermediateToObject(null!, propertyType, PropertyCacheLevel.Element, intermediate, false);

        intermediate.Should().HaveCount(2, "filtering must not remove entries from the shared intermediate");
        intermediate[1].HoursOfBusiness[0].OpensAt.Should().Be(before);
        intermediate[1].HasHours.Should().BeFalse("the stored value has no hasHours flag");
    }

    [Fact]
    public void ConvertIntermediateToDeliveryApiObject_SerializesToCamelCaseJson()
    {
        var christmas = DeliveryApiValue(StoredValue, removeOldDates: false)[1];
        var json = JsonSerializer.Serialize(christmas, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        root.GetProperty("date").GetDateTime().Should().Be(new DateTime(2099, 12, 25));
        root.GetProperty("isOpen").GetBoolean().Should().BeTrue();
        root.GetProperty("hasHours").GetBoolean().Should().BeTrue();
        root.GetProperty("hoursOfBusiness")[0].GetProperty("opensAt").GetDateTime().Should().Be(new DateTime(2099, 12, 25, 8, 30, 0));
    }

    [Fact]
    public void AnchorToDates_ComparesRemoveOldDatesAgainstTodayNotNow()
    {
        // A date is "past" only once the day itself has passed - today's entry has to survive,
        // however late in the day the request arrives.
        var propertyType = PropertyType(removeOldDates: true);
        var intermediate = (List<SpecialDaysViewModel>)Intermediate(
            """[{"date":"2026-08-19","isOpen":true,"hoursOfBusiness":[{"opensAt":"09:00:00"}]}]""", propertyType)!;

        var days = SpecialHoursConverter.AnchorToDates(intermediate, removeOldDates: true, today: new DateTime(2026, 8, 19)).ToList();

        days.Should().ContainSingle();

        SpecialHoursConverter.AnchorToDates(intermediate, removeOldDates: true, today: new DateTime(2026, 8, 20))
            .Should().BeEmpty();
    }

    [Fact]
    public void DeliveryApi_ReturnsEntriesInDateOrderRegardlessOfStoredOrder()
    {
        const string unsorted = """
            [
              {"date":"2099-12-25","isOpen":false,"hoursOfBusiness":[]},
              {"date":"2100-01-01","isOpen":false,"hoursOfBusiness":[]},
              {"date":"2099-12-26","isOpen":false,"hoursOfBusiness":[]}
            ]
            """;

        DeliveryApiValue(unsorted).Select(d => d.Date.ToString("yyyy-MM-dd"))
            .Should().Equal("2099-12-25", "2099-12-26", "2100-01-01");
    }

    [Fact]
    public void AnchorToDates_KeepsSameDayEntriesInStoredOrder()
    {
        var days = new List<SpecialDaysViewModel>
        {
            new() { Date = new DateTime(2099, 12, 25), ClosedComment = "first" },
            new() { Date = new DateTime(2099, 12, 24), ClosedComment = "earlier" },
            new() { Date = new DateTime(2099, 12, 25), ClosedComment = "second" },
        };

        SpecialHoursConverter.AnchorToDates(days, removeOldDates: false, today: new DateTime(2026, 1, 1))
            .Select(d => d.ClosedComment).Should().Equal("earlier", "first", "second");
    }

    [Fact]
    public void DeliveryApi_ReportsAClearedCloseTimeAsNoCloseTime()
    {
        // With "Closed Hours Optional" on, an editor can clear the close time and save.
        const string stored = """
            [{"date":"2099-12-25","isOpen":true,
              "hoursOfBusiness":[{"opensAt":"09:00:00","closesAt":"","comment":""}]}]
            """;

        var hours = DeliveryApiValue(stored).Single().HoursOfBusiness.Single();

        hours.OpensAt.Should().Be(new DateTime(2099, 12, 25, 9, 0, 0));
        hours.ClosesAt.Should().BeNull();
    }

    [Theory]
    [InlineData("null")]   // a new entry the editor never picked a date for
    [InlineData("\"\"")]   // a date that was cleared
    public void DeliveryApi_LeavesOutAnEntryWithNoDateAndKeepsTheRest(string date)
    {
        var stored = $$"""
            [
              {"date":"2099-12-25","isOpen":false,"closedComment":"Christmas","hoursOfBusiness":[]},
              {"date":{{date}},"isOpen":false,"closedComment":"No date","hoursOfBusiness":[]},
              {"date":"2099-12-26","isOpen":false,"closedComment":"Boxing Day","hoursOfBusiness":[]}
            ]
            """;

        // removeOldDates off: with it on, a dateless entry read as 0001-01-01 was dropped as "past"
        // by accident, which hid the problem.
        DeliveryApiValue(stored, removeOldDates: false).Select(d => d.ClosedComment)
            .Should().Equal("Christmas", "Boxing Day");
    }

    [Fact]
    public void AnchorToDates_LeavesOutAnEntryWithNoDate()
    {
        var days = new List<SpecialDaysViewModel>
        {
            new() { Date = default, ClosedComment = "No date" },
            new() { Date = new DateTime(2099, 12, 25), ClosedComment = "Christmas" },
        };

        SpecialHoursConverter.AnchorToDates(days, removeOldDates: false, today: new DateTime(2026, 1, 1))
            .Select(d => d.ClosedComment).Should().Equal("Christmas");
    }

    private static readonly ResolvedTimeZone Sydney = HoursTimeZone.Find("Australia/Sydney")!;

    [Fact]
    public void WithoutZone_OutputIsUnchanged()
    {
        var christmas = DeliveryApiValue(StoredValue, removeOldDates: false)[1];
        var json = JsonSerializer.Serialize(christmas, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("hoursOfBusiness")[0].GetProperty("opensAt").GetString().Should().Be("2099-12-25T08:30:00");
        json.Should().NotContain("timeZone").And.NotContain("opensAtOffset").And.NotContain("closesAtOffset");
    }

    [Fact]
    public void WithZone_OffsetsFollowEachDatesDaylightSaving()
    {
        const string stored = """
            [
              {"date":"2026-07-14","isOpen":true,"hoursOfBusiness":[{"opensAt":"09:00:00","closesAt":"17:00:00"}]},
              {"date":"2026-12-14","isOpen":true,"hoursOfBusiness":[{"opensAt":"09:00:00","closesAt":"17:00:00"}]}
            ]
            """;
        var intermediate = (List<SpecialDaysViewModel>)Intermediate(stored, PropertyType())!;

        var days = SpecialHoursConverter.AnchorToDates(intermediate, removeOldDates: false, today: new DateTime(2026, 1, 1), zone: Sydney).ToList();

        days.Should().OnlyContain(day => day.TimeZone == "Australia/Sydney");
        days[0].HoursOfBusiness[0].OpensAtOffset.Should().Be(new DateTimeOffset(2026, 7, 14, 9, 0, 0, TimeSpan.FromHours(10)));
        days[0].HoursOfBusiness[0].OpensAt.Should().Be(new DateTime(2026, 7, 14, 9, 0, 0));
        days[1].HoursOfBusiness[0].OpensAtOffset.Should().Be(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(11)));
        days[1].HoursOfBusiness[0].ClosesAtOffset.Should().Be(new DateTimeOffset(2026, 12, 14, 17, 0, 0, TimeSpan.FromHours(11)));
    }

    [Fact]
    public void WithZone_RemoveOldDates_UsesZonesToday()
    {
        const string stored = """[{"date":"2026-12-13","isOpen":false,"hoursOfBusiness":[]}]""";
        var intermediate = (List<SpecialDaysViewModel>)Intermediate(stored, PropertyType())!;

        // 21:30 UTC on 13 Dec is already 14 Dec in Sydney, so 13 Dec has passed there.
        var sydneyToday = HoursDate.TodayIn(Sydney, new DateTimeOffset(2026, 12, 13, 21, 30, 0, TimeSpan.Zero));
        sydneyToday.Should().Be(new DateTime(2026, 12, 14));

        SpecialHoursConverter.AnchorToDates(intermediate, removeOldDates: true, today: sydneyToday, zone: Sydney).Should().BeEmpty();
        SpecialHoursConverter.AnchorToDates(intermediate, removeOldDates: true, today: new DateTime(2026, 12, 13), zone: null).Should().ContainSingle();
    }

    [Fact]
    public void Converter_ReadsZoneFromOwnerProperty()
    {
        var propertyType = PropertyTypeStub.For(
            SpecialHoursPropertyEditor.EditorAlias,
            new Dictionary<string, object> { [Core.Constants.PropertyEditors.PreValues.TimeZoneProperty] = "timeZone" });
        var owner = PublishedElementStub.For(("timeZone", "Australia/Sydney", false));

        var intermediate = Converter.ConvertSourceToIntermediate(owner, propertyType, StoredValue, false);
        var days = ((IEnumerable<SpecialDaysViewModel>)Converter.ConvertIntermediateToDeliveryApiObject(
            owner, propertyType, PropertyCacheLevel.Element, intermediate, false, false)!).ToList();

        days.Should().NotBeEmpty().And.OnlyContain(day => day.TimeZone == "Australia/Sydney");
    }

    [Fact]
    public void StoredTimeZoneAndOffsetKeys_AreOverwrittenByTheResolvedZone()
    {
        const string stored = """
            [{"date":"2026-12-14","isOpen":true,"timeZone":"Europe/London",
              "hoursOfBusiness":[{"opensAt":"09:00:00","opensAtOffset":"2026-01-01T09:00:00+00:00"}]}]
            """;
        var intermediate = (List<SpecialDaysViewModel>)Intermediate(stored, PropertyType())!;
        var today = new DateTime(2026, 1, 1);

        var withZone = SpecialHoursConverter.AnchorToDates(intermediate, false, today, Sydney).Single();
        withZone.TimeZone.Should().Be("Australia/Sydney");
        withZone.HoursOfBusiness[0].OpensAtOffset.Should().Be(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(11)));

        var withoutZone = SpecialHoursConverter.AnchorToDates(intermediate, false, today).Single();
        withoutZone.TimeZone.Should().BeNull();
        withoutZone.HoursOfBusiness[0].OpensAtOffset.Should().BeNull();
    }
}
