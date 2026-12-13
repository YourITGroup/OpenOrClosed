using System.Text.Json;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.ViewModels;

namespace OpenOrClosed.Tests.Serialization;

public class StoredValueJsonTests
{
    [Fact]
    public void Deserialize_ReadsTheLowercaseKeyTheEditorActuallyWrites()
    {
        // The editor has written "dayoftheweek" since the AngularJS version. Newtonsoft matched it
        // case-insensitively; STJ has to be told to.
        const string stored = """[{"dayoftheweek":"Monday","day":1,"isOpen":true,"hoursOfBusiness":[]}]""";

        var days = StoredValueJson.Deserialize<List<DaysViewModel>>(stored)!;

        days.Should().ContainSingle();
        days[0].DayOfTheWeek.Should().Be("Monday");
        days[0].Day.Should().Be(DayOfWeek.Monday);
        days[0].IsOpen.Should().BeTrue();
    }

    [Theory]
    [InlineData("09:00:00", 9, 0)]
    [InlineData("09:00", 9, 0)]
    [InlineData("17:30:00", 17, 30)]
    public void Deserialize_ReadsABareTimeAsATimeOfDay(string stored, int hour, int minute)
    {
        // STJ rejects a bare time outright, and Newtonsoft used to attach today's date to it -
        // which is what made the old staleness bug so easy to write. Anchor to no date at all.
        var json = $$"""[{"opensAt":"{{stored}}","closesAt":null}]""";

        var hours = StoredValueJson.Deserialize<List<HoursViewModel>>(json)!;

        hours[0].OpensAt!.Value.TimeOfDay.Should().Be(new TimeSpan(hour, minute, 0));
        hours[0].OpensAt!.Value.Date.Should().Be(default(DateTime));
        hours[0].ClosesAt.Should().BeNull();
    }

    [Fact]
    public void Deserialize_StillReadsARealDate()
    {
        const string stored = """[{"date":"2026-12-25","isOpen":false,"hoursOfBusiness":[]}]""";

        var days = StoredValueJson.Deserialize<List<SpecialDaysViewModel>>(stored)!;

        days[0].Date.Should().Be(new DateTime(2026, 12, 25));
    }

    [Fact]
    public void Deserialize_ReturnsNullForRubbishRatherThanThrowing()
    {
        StoredValueJson.Deserialize<List<DaysViewModel>>("not json").Should().BeNull();
    }

    [Fact]
    public void Deserialize_DoesNotLoseEveryEntryOverOneWithANullDate()
    {
        // SpecialDaysViewModel.Date is not nullable. Rejecting the null failed the whole list, so a
        // single unsaved-looking entry made every special date on the page disappear.
        const string stored = """
            [{"date":"2099-12-25","isOpen":false,"hoursOfBusiness":[]},
             {"date":null,"isOpen":false,"hoursOfBusiness":[]}]
            """;

        var days = StoredValueJson.Deserialize<List<SpecialDaysViewModel>>(stored)!;

        days.Should().HaveCount(2);
        days[0].Date.Should().Be(new DateTime(2099, 12, 25));
        days[1].Date.Should().Be(default(DateTime));
    }

    [Fact]
    public void Deserialize_IgnoresNoZoneMembersInOldValues()
    {
        const string stored = """[{"dayoftheweek":"Monday","day":1,"isOpen":true,"hoursOfBusiness":[{"opensAt":"09:00:00","closesAt":"17:00:00"}]}]""";

        var days = StoredValueJson.Deserialize<List<DaysViewModel>>(stored)!;

        days[0].TimeZone.Should().BeNull();
        days[0].HoursOfBusiness.Should().OnlyContain(h => h.OpensAtOffset == null && h.ClosesAtOffset == null);
    }

    [Fact]
    public void Serialize_OmitsTheZoneMembersWhenTheyAreNull()
    {
        // Output without a zone has to stay byte-identical to what consumers get today.
        var days = new DaysViewModel { DayOfTheWeek = "Monday", HoursOfBusiness = [new HoursViewModel()] };
        var special = new SpecialDaysViewModel { HoursOfBusiness = [new HoursViewModel()] };

        foreach (var json in new[] { JsonSerializer.Serialize(days), JsonSerializer.Serialize(special) })
        {
            json.Should().NotContain("timeZone").And.NotContain("opensAtOffset").And.NotContain("closesAtOffset");
        }
    }

    [Fact]
    public void Serialize_WritesTheZoneMembersWhenSet()
    {
        var hours = new HoursViewModel { OpensAtOffset = new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.FromHours(10)) };
        var days = new DaysViewModel { DayOfTheWeek = "Monday", TimeZone = "Australia/Sydney", HoursOfBusiness = [hours] };

        var json = JsonSerializer.Serialize(days);

        json.Should().Contain("\"timeZone\":\"Australia/Sydney\"").And.Contain("\"opensAtOffset\":\"2026-07-01T09:00:00+10:00\"");
    }
}
