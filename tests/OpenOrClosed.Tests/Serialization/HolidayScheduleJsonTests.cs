using System.Text.Json;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.Serialization;

namespace OpenOrClosed.Tests.Serialization;

public class HolidayScheduleJsonTests
{
    private const string StoredValue = """
        {
          "defaultHours": [
            { "start": "10:00", "end": "14:00", "label": null, "byAppointmentOnly": false }
          ],
          "holidays": [
            { "name": "Christmas Shutdown", "start": "2026-12-27", "end": "2027-01-02",
              "repeatYearly": true, "hoursMode": "default", "hours": [] },
            { "name": "Stocktake", "start": "2027-02-03", "end": "2027-02-05",
              "repeatYearly": false, "hoursMode": "custom",
              "hours": [ { "start": "09:00", "end": "12:00", "label": null, "byAppointmentOnly": false } ] }
          ]
        }
        """;

    private static HolidaySchedule Read(string json) =>
        StoredValueJson.Deserialize<HolidaySchedule>(json)!;

    [Fact]
    public void Deserialize_ReadsDefaultHoursAndHolidays()
    {
        var schedule = Read(StoredValue);

        schedule.DefaultHours.Should().HaveCount(1);
        schedule.DefaultHours[0].Start.Should().Be(TimeSpan.FromHours(10));
        schedule.DefaultHours[0].End.Should().Be(TimeSpan.FromHours(14));

        schedule.Holidays.Should().HaveCount(2);
        schedule.Holidays[0].Name.Should().Be("Christmas Shutdown");
        schedule.Holidays[0].Start.Should().Be(new DateOnly(2026, 12, 27));
        schedule.Holidays[0].End.Should().Be(new DateOnly(2027, 1, 2));
        schedule.Holidays[0].RepeatYearly.Should().BeTrue();
        schedule.Holidays[0].HoursMode.Should().Be(HolidayHoursMode.Default);
        schedule.Holidays[0].Hours.Should().BeEmpty();
    }

    [Fact]
    public void Deserialize_ReadsCustomHoursIncludingEndOfDay()
    {
        var holiday = Read(StoredValue).Holidays[1];

        holiday.HoursMode.Should().Be(HolidayHoursMode.Custom);
        holiday.Hours.Should().HaveCount(1);
        holiday.Hours[0].End.Should().Be(TimeSpan.FromHours(12));
    }

    [Fact]
    public void Deserialize_ReadsAnEndOfDayRange()
    {
        const string tillMidnight = """
            { "defaultHours": [ { "start": "18:00", "end": "24:00" } ], "holidays": [] }
            """;

        Read(tillMidnight).DefaultHours[0].End.Should().Be(TimeSpan.FromHours(24));
    }

    [Theory]
    [InlineData("\"default\"", HolidayHoursMode.Default)]
    [InlineData("\"closed\"", HolidayHoursMode.Closed)]
    [InlineData("\"custom\"", HolidayHoursMode.Custom)]
    [InlineData("\"Custom\"", HolidayHoursMode.Custom)]
    [InlineData("\"CLOSED\"", HolidayHoursMode.Closed)]
    public void HoursMode_IsReadCaseInsensitively(string json, HolidayHoursMode expected)
    {
        JsonSerializer.Deserialize<HolidayHoursMode>(json, StoredValueJson.Options)
            .Should().Be(expected);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"nonsense\"")]
    [InlineData("null")]
    [InlineData("3")]
    public void HoursMode_FallsBackToDefaultRatherThanThrowing(string json)
    {
        // Stored values were written by several generations of editor; a bad mode must not
        // take the whole property down.
        JsonSerializer.Deserialize<HolidayHoursMode>(json, StoredValueJson.Options)
            .Should().Be(HolidayHoursMode.Default);
    }

    [Fact]
    public void HoursMode_IsWrittenAsLowercase()
    {
        // The Delivery API emits this, so the wire format must match what the editor stores.
        JsonSerializer.Serialize(HolidayHoursMode.Custom, StoredValueJson.Options)
            .Should().Be("\"custom\"");
    }

    [Fact]
    public void HoursMode_IsWrittenAsLowercaseByTheAttributeAlone()
    {
        // The Delivery API serializes the converted model with Umbraco's options, not ours, so
        // the [JsonConverter] attribute has to carry the wire format on its own.
        var holiday = new Holiday { Name = "Stocktake", HoursMode = HolidayHoursMode.Closed };

        JsonSerializer.Serialize(holiday).Should().Contain("\"hoursMode\":\"closed\"");
    }

    [Fact]
    public void Deserialize_MalformedJsonReturnsNullRatherThanThrowing()
    {
        StoredValueJson.Deserialize<HolidaySchedule>("{ not json").Should().BeNull();
    }

    [Fact]
    public void Deserialize_MissingCollectionsBecomeEmptyNotNull()
    {
        var schedule = Read("{}");

        schedule.DefaultHours.Should().NotBeNull().And.BeEmpty();
        schedule.Holidays.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void WeeklyDayIsStillWrittenAsANumber()
    {
        // Guards the Delivery API contract: registering a mode converter must not turn every
        // enum in the package into a string.
        var day = new WeeklyHoursDay { Day = DayOfWeek.Tuesday, DayName = "Tuesday" };

        JsonSerializer.Serialize(day, StoredValueJson.Options).Should().Contain("\"day\":2");
    }

    // The spec's example of a value with a region, overrides and the editor's own rule and
    // region-reference holidays (#91).
    private const string RegionValue = """
        {
          "region": "AU/VIC",
          "regionHolidays": [
            { "id": "boxing-day", "enabled": false },
            { "id": "christmas", "enabled": true, "daysBefore": 1, "daysAfter": 2,
              "hoursMode": "closed", "hours": [] }
          ],
          "holidays": [
            { "name": "Easter long weekend", "rule": "easter -2 P4D", "daysAfter": 0,
              "hoursMode": "closed", "hours": [] },
            { "name": "Chinese New Year", "regionHoliday": { "region": "CN", "id": "spring-festival" },
              "hoursMode": "default", "hours": [] }
          ],
          "defaultHours": []
        }
        """;

    [Fact]
    public void SpecExample_RoundTripsRegionOverridesAndOwnRuleHolidays()
    {
        var schedule = Read(RegionValue);

        schedule.Region.Should().Be("AU/VIC");
        schedule.RegionHolidays.Should().HaveCount(2);
        schedule.RegionHolidays[0].Id.Should().Be("boxing-day");
        schedule.RegionHolidays[0].Enabled.Should().BeFalse();
        schedule.RegionHolidays[1].Enabled.Should().BeTrue();
        schedule.RegionHolidays[1].DaysBefore.Should().Be(1);
        schedule.RegionHolidays[1].DaysAfter.Should().Be(2);
        schedule.RegionHolidays[1].HoursMode.Should().Be(HolidayHoursMode.Closed);

        schedule.Holidays[0].Rule.Should().Be("easter -2 P4D");
        schedule.Holidays[0].RegionHoliday.Should().BeNull();
        schedule.Holidays[1].RegionHoliday!.Region.Should().Be("CN");
        schedule.Holidays[1].RegionHoliday!.Id.Should().Be("spring-festival");
    }

    [Fact]
    public void Override_WithoutEnabledOrMode_LeavesTheTypeToDecide()
    {
        var schedule = Read("""{ "regionHolidays": [ { "id": "christmas-day" } ] }""");

        schedule.RegionHolidays[0].Enabled.Should().BeNull();
        schedule.RegionHolidays[0].HoursMode.Should().Be(HolidayHoursMode.Default);
        schedule.RegionHolidays[0].Hours.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void ExistingValue_LoadsWithEmptyNewFields()
    {
        var schedule = Read(StoredValue);

        schedule.Region.Should().BeNull();
        schedule.RegionHolidays.Should().NotBeNull().And.BeEmpty();
        schedule.Holidays.Should().AllSatisfy(holiday =>
        {
            holiday.Rule.Should().BeNull();
            holiday.RegionHoliday.Should().BeNull();
            holiday.DaysBefore.Should().Be(0);
            holiday.DaysAfter.Should().Be(0);
        });
    }

    [Fact]
    public void ExistingHoliday_SerialisesWithoutNewKeys()
    {
        var json = JsonSerializer.Serialize(new Holiday
        {
            Name = "Stocktake", Start = new DateOnly(2027, 2, 3), End = new DateOnly(2027, 2, 5),
        });

        json.Should().NotContain("\"rule\"")
            .And.NotContain("\"regionHoliday\"")
            .And.NotContain("\"daysBefore\"")
            .And.NotContain("\"daysAfter\"");
    }

    [Fact]
    public void Schedule_AlwaysWritesUpcoming_AndOmitsNullRegion()
    {
        var json = JsonSerializer.Serialize(new HolidaySchedule());

        json.Should().Contain("\"upcoming\":[]").And.NotContain("\"region\"");
    }

    [Fact]
    public void ResolvedHoliday_WritesSourceInCamelCase_AndHidesInternals()
    {
        var json = JsonSerializer.Serialize(new ResolvedHoliday
        {
            Name = "Good Friday",
            Start = new DateOnly(2027, 3, 26),
            End = new DateOnly(2027, 3, 26),
            Source = HolidaySource.Region,
            Id = "good-friday",
            Rank = 3,
        });

        json.Should().Contain("\"source\":\"region\"")
            .And.Contain("\"id\":\"good-friday\"")
            .And.Contain("\"start\":\"2027-03-26\"")
            .And.NotContainEquivalentOf("rank")
            .And.NotContainEquivalentOf("isFixed");
    }

    [Fact]
    public void ResolvedHoliday_OwnFixed_WritesANullId()
    {
        var json = JsonSerializer.Serialize(new ResolvedHoliday { Name = "Stocktake", Source = HolidaySource.Own });

        json.Should().Contain("\"source\":\"own\"").And.Contain("\"id\":null");
    }
}
